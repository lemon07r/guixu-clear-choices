using System;
using System.Collections.Generic;
using System.Linq;
using ClearChoices;
using Xgame.Application.Beasts;
using Xgame.Application.Effects;
using Xgame.Application.Samsara;
using Xgame.Application.World;
using Xgame.Domain.Content;
using Xgame.Domain.Decisions;
using Xgame.Domain.World;
using Xgame.GodotPresentation.Navigation;
using Xgame.Infrastructure.Content;

namespace ClearChoicesBench;

// With real rolls on, a preview must name what the game then does. Every claim here is checked against the game's own settlement.
internal static class RealRollVerification
{
    public static void Run(JsonContentCatalog catalog, WorldSnapshot world, Action<bool, string> assert)
    {
        Console.WriteLine("\n=== [21] Real Rolls Match the Game (opt-in) ===");
        assert(!new ModConfig().ShowRealRolls, "Real rolls must be off unless the player turns them on");
        try
        {
            ModConfig.Current.ShowRealRolls = true;
            Story(catalog, world, assert);
            Roads(catalog, world, assert);
            Beasts(catalog, world, assert);
            Lives(catalog, assert);
        }
        finally
        {
            ModConfig.Current.ShowRealRolls = false;
        }
    }

    private static void Story(JsonContentCatalog catalog, WorldSnapshot world, Action<bool, string> assert)
    {
        const string Offer = "qiyu.old_ledger.offer";
        WorldSnapshot shop = PurityVerification.Open(catalog, world, catalog.Mainline.QiyuList.First(q => q.Id == "old_ledger"))!;
        MainlinePrompt prompt = MainlineService.FindPrompt(shop, catalog, Offer)!;
        MainlineOption buy = prompt.Options.First(o => o.Id == "buy");
        var tips = new HashSet<string>();
        for (int i = 1; i <= 60; i++)
        {
            WorldSnapshot seeded = shop with { WorldSeed = i * 7919 };
            string tip = MainlinePreviewer.BuildPreview(seeded, catalog, prompt, buy);
            MainlineActionResult real = MainlineService.Act(seeded, catalog, Offer, "buy");
            var bag = real.World.LootContainerList.FirstOrDefault(c => c.Id == real.LootContainerId);
            foreach (var (label, value) in bag == null ? Array.Empty<(string, string)>() : RealRolls.Contents(bag with { Stones = 0 }, catalog).ToArray())
                assert(tip.Split('\n').Any(l => l.Contains(label) && l.EndsWith(value, StringComparison.Ordinal)), $"Seed {seeded.WorldSeed}: {label} {value} is missing from\n{tip}");
            assert(tip.Contains(RealRolls.Note), $"A rolled result must say it is the real one:\n{tip}");
            tips.Add(tip);
        }
        assert(tips.Count > 1, "The story result should differ between seeds");
        Console.WriteLine($"  PASS: story purchase over 60 seeds, {tips.Count} different real results.");
    }

    private static void Roads(JsonContentCatalog catalog, WorldSnapshot world, Action<bool, string> assert)
    {
        var effects = new EffectSettlementService(catalog);
        world = world with { Characters = world.Characters.Select(c => c.PersonId == world.PlayerPersonId ? c with { SpiritStones = 5000 } : c).ToArray() };
        string someone = world.Characters.First(c => c.PersonId != world.PlayerPersonId && c.IsAlive).PersonId;
        int won = 0, lost = 0, pouches = 0;
        ModConfig.Current.RevealHiddenSituations = true;
        foreach (EventTemplateDefinition original in catalog.Events.All.Where(t => t.OptionList.Count > 0 && t.Kind != "travel_encounter"))
        for (int i = 1; i <= 30; i++)
        {
            string? cast = original.HasCast ? someone : null;
            WorldSnapshot at = world with { WorldSeed = i * 7919, PendingRoadEvent = new PendingRoadEvent(original.Kind, cast) };
            var tips = RoadEventPreviewer.BuildPreviews(catalog, at, new PendingChoiceEvent(original.Title, original.Body, original.OptionList, original.Kind, FigurePersonId: cast));
            EventTemplateDefinition template = RoadEventRules.ForPlayer(original, at.PlayerCharacter, catalog);
            EventSituationDefinition? situation = RoadEventRules.SituationOf(at, template, cast, catalog);
            foreach (EventOptionDefinition shown in template.OptionList)
            {
                EventOptionDefinition option = situation == null ? shown : shown.At(situation.Id);
                if (!RoadEventRules.OptionOpen(template, option, at, catalog, cast)) continue;
                option = RoadEventRules.ForYou(template, option, shown.HasOutcomes ? situation?.Id : null, at, catalog, cast);
                string tip = tips.GetValueOrDefault(shown.Id, "");
                RoadAnswer? answer = RoadEventPending.Answer(at, catalog, effects, shown.Id);
                if (answer?.Kind != RoadAnswerKind.Settled) continue;
                if (option.Contest is { } contest)
                {
                    bool fails = ReferenceEquals(answer.Option.EffectList, contest.FailEffects) || (contest.FailEffects == null && answer.Option.EffectList.Count == 0 && option.EffectList.Count > 0);
                    if (shown.HasOutcomes) fails = answer.Option.Hint == contest.FailHint && contest.FailHint != option.Hint;
                    assert(tip.Contains(fails ? "真实结果：判定失败" : "真实结果：判定成功"), $"{original.Kind}/{shown.Id} seed {at.WorldSeed}: the game {(fails ? "fails" : "passes")} it, but\n{tip}");
                    if (fails) lost++; else won++;
                }
                var known = at.LootContainerList.Select(c => c.Id).ToHashSet();
                foreach (var bag in answer.Settlement!.Outcome.World.LootContainerList.Where(c => !known.Contains(c.Id)))
                {
                    pouches++;
                    foreach (var (label, value) in RealRolls.Contents(bag, catalog))
                        assert(tip.Contains(label) || tip.Contains("更多"), $"{original.Kind}/{shown.Id} seed {at.WorldSeed}: {label} {value} is missing from\n{tip}");
                }
            }
        }
        ModConfig.Current.RevealHiddenSituations = false;
        assert(won > 0 && lost > 0 && pouches > 0, $"Too little to compare: {won} won, {lost} lost, {pouches} pouches");
        Console.WriteLine($"  PASS: road events, {won} checks passed and {lost} failed as shown, {pouches} pouches listed right.");
    }

    private static void Beasts(JsonContentCatalog catalog, WorldSnapshot world, Action<bool, string> assert)
    {
        EventTemplateDefinition template = catalog.Events.ForKind("travel_encounter")!;
        var service = new EncounterService();
        // A beast pouch is needed before the game offers a contract at all.
        ItemDefinition pouch = catalog.Items.All.Where(i => i.Container?.CapacityUnit == "beasts" && i.Subcategory == "container.beast" && i.Family != "container.beast.incubator").MaxBy(i => i.Tier)!;
        int escaped = 0, caught = 0, tamed = 0, refused = 0;
        foreach (BeastSpecies species in catalog.BeastCatalog.Species)
        for (int i = 1; i <= 30; i++)
        {
            WorldSnapshot at = world with
            {
                WorldSeed = i * 7919,
                Characters = world.Characters.Select(c => c.PersonId == world.PlayerPersonId ? c with { Realm = species.Realm, RealmStage = 1 + i % 3, Possessions = c.Items.Append(new ItemStack(pouch.Id, 5)).ToArray() } : c).ToArray()
            };
            var encounter = new TravelEncounter(species, 1);
            var tips = RoadEventPreviewer.BuildPreviews(catalog, at, new PendingChoiceEvent(template.Title, "", template.OptionList, template.Kind, Identity: encounter));
            bool away = service.ResolveTravelAvoid(at.PlayerCharacter, encounter, catalog, at.CurrentDate, at.WorldSeed, Array.Empty<BeastCompanion>(), BeastFightAllies.None).Avoided;
            assert(tips["avoid"].Contains(away ? "成功脱身" : "被追上"), $"{species.Id} seed {at.WorldSeed}: escaped {away}, but\n{tips["avoid"]}");
            if (away) escaped++; else caught++;
            int stage = EncounterService.PreviewTravelOpponent(at.PlayerCharacter, encounter, catalog, at.CurrentDate, at.WorldSeed).RealmStage;
            assert(stage >= species.MinStage && stage <= species.MaxStage && tips["fight"].Contains($"{species.Realm}{stage}层"), $"{species.Id} is at stage {stage}:\n{tips["fight"]}");
            bool joins = new BeastTamingService().TryTame(at, species, catalog, at.CurrentDate).Succeeded;
            assert(tips["tame"].Contains(joins ? "收服成功" : "收服失败"), $"{species.Id} seed {at.WorldSeed}: tamed {joins}, but\n{tips["tame"]}");
            if (joins) tamed++; else refused++;
        }
        assert(escaped > 0 && caught > 0 && tamed > 0 && refused > 0, $"Too little to compare: {escaped} escaped, {caught} caught, {tamed} tamed, {refused} refused");
        Console.WriteLine($"  PASS: beasts, {escaped} escapes and {caught} catches, {tamed} tamed and {refused} refused, stages right.");
    }

    private static void Lives(JsonContentCatalog catalog, Action<bool, string> assert)
    {
        var seen = new Dictionary<string, int>();
        int deaths = 0, swaps = 0;
        foreach (SamsaraBirth birth in catalog.SamsaraLife.Births)
        for (int i = 0; i < 25; i++)
        {
            var life = new SamsaraLife(catalog.SamsaraLife, catalog.SamsaraModel, "real" + i, birth);
            for (int pick = i; !life.Over; pick++)
            {
                life.Step();
                if (life.Now is not { } ask) continue;
                int index = pick % ask.Options.Count;
                var changes = new List<SamsaraChange>();
                string tip = SamsaraPreview.BuildSamsaraOptionTooltip(life, ask.Options[index], catalog.SamsaraModel, index, c => { changes.Add(c); return null; });
                // Changes still waiting from the years before are listed first and aren't part of this choice.
                int waiting = ((System.Collections.ICollection)HarmonyLib.AccessTools.Field(typeof(SamsaraLife), "_late").GetValue(life)!).Count;
                SamsaraRow row = life.Choose(index);
                assert(row.Changes.Skip(waiting).SequenceEqual(changes), $"{ask.Event.Id}#{index}: changed {string.Join(", ", row.Changes.Skip(waiting))}, shown {string.Join(", ", changes)}");
                swaps += changes.Count(c => c.IsTag && changes.Any(d => d.IsTag && d != c));
                string word = row.How switch { "wild" => "触发意外结局", "win" => "成功", _ => "失败" };
                string want = word + $"，+{row.Wisdom} 阅历" + (row.Back ? "，此世就此结束" : "");
                assert(tip.Split('\n').Any(l => l.EndsWith(want, StringComparison.Ordinal)), $"{ask.Event.Id}#{index}: the life got '{want}', but\n{tip}");
                seen[row.How] = seen.GetValueOrDefault(row.How) + 1;
                if (row.Back) deaths++;
            }
        }
        assert(seen.Count == 3 && deaths > 0, "Too little to compare: " + string.Join(", ", seen));
        Console.WriteLine($"  PASS: Samsara, {string.Join(", ", seen.Select(s => s.Value + " " + s.Key))}, {deaths} deaths, {swaps} paired tag changes, all as shown.");
    }
}

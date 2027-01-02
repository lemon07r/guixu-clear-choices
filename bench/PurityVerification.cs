using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using ClearChoices;
using Xgame.Application.Combat;
using Xgame.Application.Contracts;
using Xgame.Application.Crafting;
using Xgame.Application.Cultivation;
using Xgame.Application.Effects;
using Xgame.Application.Society;
using Xgame.Application.World;
using Xgame.Application.World.Rootless;
using Xgame.Domain.Content;
using Xgame.Domain.Society;
using Xgame.Domain.World;
using Xgame.GodotPresentation.Navigation;
using Xgame.GodotPresentation.Ui;
using Xgame.Infrastructure.Content;

namespace ClearChoicesBench;

// Plays the same seed twice in two separate processes, hovering every option in only one of them. Every world, roll,
// battle and follow-up event is written to a log, so any difference between the two logs was caused by a preview.
internal static class PurityVerification
{
    private const int IdleLimit = 24;

    public static int RunPairs()
    {
        string[] walks = { "story:0", "story:1", "rootless:0", "side:0", "side:1", "road:0", "build:0" };
        var total = new Dictionary<string, int>(StringComparer.Ordinal);
        bool ok = true;
        // Up to three pairs at a time: each process holds the whole game content. DOTNET_PROCESSOR_COUNT=2 runs one pair.
        foreach (string[] batch in walks.Chunk(Math.Clamp(Environment.ProcessorCount / 2, 1, 3)))
        foreach (var (walk, logs) in batch.Zip(Task.WhenAll(batch.Select(w => Task.WhenAll(Play(w + ":plain"), Play(w + ":hover")))).GetAwaiter().GetResult()))
        {
            string[] plain = Lines(logs[0], "LOG "), hover = Lines(logs[1], "LOG ");
            int diff = Enumerable.Range(0, Math.Max(plain.Length, hover.Length)).FirstOrDefault(i => plain.ElementAtOrDefault(i) != hover.ElementAtOrDefault(i), -1);
            bool same = plain.Length > 0 && diff < 0 && Lines(logs[0], "DONE").Length == 1 && Lines(logs[1], "DONE").Length == 1;
            string[] leaks = Lines(logs[1], "LEAK ").Distinct().ToArray(), wide = Lines(logs[1], "WIDE ").Distinct().ToArray();
            ok &= same && leaks.Length == 0 && wide.Length == 0;
            foreach (string row in wide) Console.WriteLine("FAIL: wider than the tooltip: " + row);
            foreach (string leak in leaks) Console.WriteLine("FAIL: preview depends on the coming roll: " + leak);
            foreach (string stat in Lines(logs[1], "STAT "))
            {
                string[] parts = stat.Split(' ');
                total[parts[1]] = parts[1] == "slowest_ms" ? Math.Max(total.GetValueOrDefault(parts[1]), int.Parse(parts[2])) : total.GetValueOrDefault(parts[1]) + int.Parse(parts[2]);
            }
            Console.WriteLine($"{(same ? "PASS" : "FAIL")}: {walk}, {plain.Length} checkpoints identical with and without previews"
                + (same ? "" : $"; first difference at {diff}:\n  plain {plain.ElementAtOrDefault(diff)}\n  hover {hover.ElementAtOrDefault(diff)}\n{string.Join("\n", logs.Select(l => l[^Math.Min(l.Length, 800)..]))}"));
        }
        Console.WriteLine("Preview coverage: " + string.Join(", ", total.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => $"{p.Key}={p.Value}")));
        return ok ? 0 : 1;
    }

    internal static string[] Lines(string log, string prefix) => log.Split('\n').Where(l => l.StartsWith(prefix, StringComparison.Ordinal)).ToArray();

    internal static async Task<string> Play(string walk)
    {
        var start = new ProcessStartInfo(Environment.ProcessPath!) { RedirectStandardOutput = true };
        foreach (string arg in new[] { "--roll-forward", "Major", Environment.GetCommandLineArgs()[0], "--purity-walk=" + walk }) start.ArgumentList.Add(arg);
        using Process process = Process.Start(start)!;
        string log = await process.StandardOutput.ReadToEndAsync();
        await process.WaitForExitAsync();
        return log;
    }

    private static readonly Dictionary<string, int> Stats = new(StringComparer.Ordinal);
    private static readonly HashSet<string> Kinds = new(StringComparer.Ordinal);
    private static readonly List<long> Times = new();
    private static readonly SortedDictionary<string, int> Heard = new(StringComparer.Ordinal);
    private static bool _hover;
    private static bool _vary;

    private static void Count(string stat) => Stats[stat] = Stats.GetValueOrDefault(stat) + 1;

    public static void Walk(JsonContentCatalog content, string spec)
    {
        string[] parts = spec.Split(':');
        int variant = int.Parse(parts[1]);
        _hover = parts[2] == "hover";
        _vary = parts[2] == "vary";
        if (_vary) VarianceReport.Hook();
        if (parts[0] == "events")
        {
            VarianceReport.Events(content, Program.CreateTestWorld(content, mainLineOff: false));
            return;
        }
        void Hear(string observer) => Heard[observer] = Heard.GetValueOrDefault(observer) + 1;
        CashLedger.Sink = (_, _) => Hear("cash");
        BalanceProbe.Sink = (_, _, _, _) => Hear("balance");
        MainlineService.FacadeObserved = (_, _, _) => Hear("facade");
        MainlineService.MissingSceneObserved = _ => Hear("scene");
        MainlineService.MissingTextObserved = _ => Hear("text");
        MainlineService.QiyuHookFaulted = (_, _) => Hear("fault");
        CombatService.MinorCombatantObserved = _ => Hear("minor");
        WorldSnapshot world = Pinned(Program.CreateTestWorld(content, parts[0] == "rootless", seed: 424242 + variant));
        if (parts[0] == "road") Road(content, world);
        else if (parts[0] == "build") Build(content, world);
        else if (parts[0] == "side") Side(content, world, variant);
        else Story(content, world, variant, IdleLimit);

        Stats["kinds"] = Kinds.Count;
        Stats["observer_calls"] = Heard.Values.Sum();
        if (Times.Count > 0)
        {
            Stats["slowest_ms"] = (int)Times.Max();
        }
        foreach (var (stat, value) in Stats) Console.WriteLine($"STAT {stat} {value}");
        Console.WriteLine("DONE");
    }

    // A new world gets a random id, also copied into story entry ids, and a wall-clock stamp. The rest comes from the seed.
    private static WorldSnapshot Pinned(WorldSnapshot world)
    {
        string json = JsonSerializer.Serialize(world with { CreatedAtUtc = DateTimeOffset.UnixEpoch })
            .Replace(world.WorldId.ToString(), Guid.Empty.ToString(), StringComparison.Ordinal);
        WorldSnapshot pinned = JsonSerializer.Deserialize<WorldSnapshot>(json)!;
        return JsonSerializer.Serialize(pinned) == json ? pinned : throw new InvalidOperationException("The world changed on a JSON round trip.");
    }

    private static void Log(string what, WorldSnapshot world, object? extra = null)
    {
        // The next draws the game would make from this world, and everything its observers heard so far.
        int[] next = Enumerable.Range(0, 3).Select(i => DeterministicRng.CreateStream(world.WorldSeed, "purity", what, "next", i).Next()).ToArray();
        string json = JsonSerializer.Serialize(world) + JsonSerializer.Serialize(extra) + JsonSerializer.Serialize(new { next, Heard });
        Console.WriteLine($"LOG {what} {Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(json)))[..16]}");
    }

    private static void Hover(WorldSnapshot world, JsonContentCatalog content, MainlinePrompt prompt)
    {
        if (_vary)
        {
            VarianceReport.Story(world, content, prompt);
            return;
        }
        if (!_hover) return;
        Kinds.Add(prompt.Id);
        Hovering(() =>
        {
            var sw = Stopwatch.StartNew();
            var tips = ChoiceTooltipPatches.MainlineTips(world, content, prompt);
            Times.Add(sw.ElapsedMilliseconds);
            return tips;
        });
        foreach (MainlineOption option in prompt.Options)
        {
            bool picks = option.Enabled && !option.Exit && MainlineService.ItemPick(world, content, prompt.Id, option.Id) != null;
            string tip = MainlinePreviewer.BuildPreview(world, content, prompt, option);
            if (picks) Count("item_pick_named_only");
            else Tally(tip, !option.Enabled);
            PreviewText.ForceEnglish = true;
            MainlinePreviewer.BuildPreview(world, content, prompt, option);
            PreviewText.ForceEnglish = false;
            // Worlds that differ only in their seed look the same to the player, so their previews should match.
            string? leak = Enumerable.Range(1, 12).Select(i => MainlinePreviewer.BuildPreview(world with { WorldSeed = i * 7919 }, content, prompt, option)).FirstOrDefault(t => t != tip);
            if (option.Enabled && !option.Exit && !picks && !tip.Contains("看运气", StringComparison.Ordinal) && Settled(world, content, prompt.Id, option.Id) is { } real && tip != LedgerFit.Wrap(real.Text))
            {
                Count("differs_from_result");
                Console.WriteLine($"LEAK claims another result than {prompt.Id}/{option.Id}: {(tip + "\n--- result ---\n" + real.Text).Replace("\n", " / ")}");
            }
            if (leak != null) Console.WriteLine($"LEAK {prompt.Id}/{option.Id}: {(tip + "\n--- other seed ---\n" + leak).Replace("\n", " / ")}");
        }
    }

    private static Luck.Outcome? Settled(WorldSnapshot world, JsonContentCatalog content, string promptId, string optionId)
    {
        using var quiet = new QuietScope();
        return MainlinePreviewer.Raw(world, content, promptId, optionId);
    }

    // Opens, cancels and reopens the same choice, with the settings players start with and with everything switched on.
    private static IReadOnlyDictionary<string, string> Hovering(Func<IReadOnlyDictionary<string, string>> open)
    {
        ModConfig config = ModConfig.Current;
        (bool hidden, bool reveal) = (config.ShowHiddenDetails, config.RevealHiddenSituations);
        var defaults = new ModConfig();
        IReadOnlyDictionary<string, string> Twice()
        {
            var tips = open();
            var again = open();
            if (tips.Count != again.Count || tips.Any(t => again.GetValueOrDefault(t.Key) != t.Value)) Console.WriteLine("LEAK reopening the same choice changed its preview: " + string.Join(" || ", tips.Where(t => again.GetValueOrDefault(t.Key) != t.Value).Select(t => t.Key + ": " + (t.Value + "\n--- then ---\n" + again.GetValueOrDefault(t.Key)).Replace("\n", " / "))));
            return tips;
        }
        (config.ShowHiddenDetails, config.RevealHiddenSituations, config.ShowRealRolls) = (true, true, true);
        Twice();
        (config.ShowHiddenDetails, config.RevealHiddenSituations, config.ShowRealRolls) = (defaults.ShowHiddenDetails, defaults.RevealHiddenSituations, defaults.ShowRealRolls);
        var shown = Twice();
        (config.ShowHiddenDetails, config.RevealHiddenSituations) = (hidden, reveal);
        return shown;
    }

    private static void Tally(string? tip, bool disabled)
    {
        Count("options");
        if (disabled) Count("skipped_disabled");
        else if (string.IsNullOrEmpty(tip)) Count("skipped_empty");
        else if (tip.Contains("未预览", StringComparison.Ordinal)) Count("said_not_previewed");
        else Count(tip.Contains("看运气", StringComparison.Ordinal) ? "previewed_chance_hidden" : "previewed");
    }

    private static WorldSnapshot Story(JsonContentCatalog content, WorldSnapshot world, int variant, int idleLimit, string? chain = null)
    {
        var tries = new Dictionary<string, int>(StringComparer.Ordinal);
        string? next = null;
        int idle = 0;
        while (idle < idleLimit && world.PlayerCharacter.IsAlive)
        {
            bool rootless = RootlessMainlineService.Enabled(world, content);
            string[] done = tries.Where(t => t.Value >= 3).Select(t => t.Key).ToArray();
            MainlinePrompt? prompt = next == null ? null : Find(world, content, next);
            if (chain != null)
            {
                prompt ??= Scenes(chain).Where(id => tries.GetValueOrDefault(id) < 3).Select(id => Find(world, content, id)).FirstOrDefault(p => p != null);
            }
            prompt ??= rootless ? RootlessMainlineService.GetPrompt(world, content, false, done) : MainlineService.GetPrompt(world, content, false, done);
            next = null;
            if (prompt == null || tries.GetValueOrDefault(prompt.Id) >= 8)
            {
                world = Onward(content, world, idle++);
                continue;
            }

            Hover(world, content, prompt);
            int tried = tries[prompt.Id] = tries.GetValueOrDefault(prompt.Id) + 1;
            MainlineOption[] open = prompt.Options.Where(o => o.Enabled && !o.Exit).ToArray();
            if (open.Length == 0) open = prompt.Options.Where(o => o.Enabled).ToArray();
            if (open.Length == 0) { tries[prompt.Id] = 8; continue; }
            MainlineOption pick = open[(tried - 1 + variant) % open.Length];
            if (MainlineService.ItemPick(world, content, prompt.Id, pick.Id) != null) { Count("item_pick_not_played"); tries[prompt.Id] = 8; continue; }

            MainlineActionResult result = rootless && !MainlineService.IsSharedScene(prompt.Id)
                ? RootlessMainlineService.Act(world, content, prompt.Id, pick.Id)
                : MainlineService.Act(world, content, prompt.Id, pick.Id);
            result = TaskGuidanceService.AfterAct(world, result, content, prompt.Id);
            Log($"{prompt.Id}/{pick.Id}", result.World, new { result.Ok, result.Line, result.Battle, result.Events, result.SpendDays });
            if (!result.Ok) continue;
            world = result.World;
            if (result.SpendDays > 0) world = Advance(content, world, result.SpendDays);
            if (result.Battle is { } battle)
            {
                MainlineBattleOutcome fight = rootless && !MainlineService.IsSharedScene(prompt.Id)
                    ? RootlessMainlineService.ResolveBattle(world, content, battle)
                    : MainlineService.ResolveBattle(world, content, battle);
                Count("battles");
                world = fight.World;
                Log("battle " + battle.OpponentId, world, new { fight.Lines, fight.Events });
            }
            next = result.ContinuePromptId;
        }
        return world;
    }

    // Opens every side story from the same fresh world and plays each one on its own.
    private static void Side(JsonContentCatalog content, WorldSnapshot start, int variant)
    {
        int index = 0;
        foreach (QiyuDefinition story in content.Mainline.QiyuList)
        {
            if (index++ % 2 != variant) continue;
            WorldSnapshot? world = Open(content, start, story);
            if (world == null) { Count("stories_not_startable"); continue; }
            Count("stories");
            Story(content, world, index / 2, idleLimit: 8, story.ChainId);
        }
    }

    private static IReadOnlyList<string> Scenes(string chain) =>
        MainlineService.RegisteredScenes().TryGetValue(chain, out var scenes) ? scenes : Array.Empty<string>();

    private static MainlinePrompt? Find(WorldSnapshot world, JsonContentCatalog content, string id) =>
        RootlessMainlineService.Enabled(world, content) && !MainlineService.IsSharedScene(id)
            ? RootlessMainlineService.FindPrompt(world, content, id)
            : MainlineService.FindPrompt(world, content, id);

    // Goes where a task points, or lets a month pass once every task place has been visited.
    private static WorldSnapshot Onward(JsonContentCatalog content, WorldSnapshot world, int idle)
    {
        string[] places = TaskGuidanceService.Query(world, content).Tasks.Select(t => t.LocationId).OfType<string>()
            .Where(id => id.Length > 0).Distinct().ToArray();
        int at = idle % (places.Length + 1);
        if (at < places.Length)
        {
            return WithPlayer(world, world.PlayerCharacter with { LocationId = places[at] });
        }
        return Advance(content, world, 30);
    }

    private static WorldSnapshot Advance(JsonContentCatalog content, WorldSnapshot world, int days)
    {
        WorldAdvanceResult result = new WorldAdvanceService().Advance(world, world.CurrentDate.AdvanceDays(days), content);
        Count("advances");
        Log($"advance {days}", result.World, result.Events);
        return result.World;
    }

    internal static WorldSnapshot? Open(JsonContentCatalog content, WorldSnapshot start, QiyuDefinition story)
    {
        // Nothing else opens before the prologue begins, and side stories stay shut for the first months.
        start = MainlineService.Act(start, content, "ch0.begin", "continue").World;
        start = start with { CurrentDate = start.CurrentDate.AdvanceDays(360) };
        WorldCharacter me = start.PlayerCharacter with { SpiritStones = 100000, Realm = story.Realm.Length > 0 ? story.Realm : "炼气", RealmStage = 1 };
        return content.LocationInteriors.Select(i => i.LocationId).Prepend(story.SiteId).Prepend(me.LocationId).Where(id => id.Length > 0).Distinct()
            .SelectMany(id => story.EntryList, (id, e) => Begin(content, WithPlayer(start, me with { LocationId = id }), story, e))
            .FirstOrDefault(w => w != null);
    }

    private static WorldSnapshot? Begin(JsonContentCatalog content, WorldSnapshot world, QiyuDefinition story, QiyuEntryDefinition entry)
    {
        if (!MainlineService.QiyuMayStart(world, content, story.Id, entry.Kind)) return null;
        if (entry.Kind != "daily") return MainlineService.StartQiyu(world, content, story.Id, entry.Kind);
        var slots = content.LocationInteriors.FirstOrDefault(i => i.LocationId == world.PlayerLocationId)?.Slots;
        string shop = slots?.FirstOrDefault(s => s.ActionList?.Contains("trade.buy") == true)?.Id ?? "";
        WorldSnapshot hit = MainlineService.ForceQiyuDailyForDiagnostics(world, content, story.Id,
            new QiyuDailyHit(entry.Hook, world.PlayerLocationId, slots?.Select(s => s.Id).ToArray(), 200, "", shop));
        return ReferenceEquals(hit, world) ? null : hit;
    }

    private static void Road(JsonContentCatalog content, WorldSnapshot start)
    {
        var effects = new EffectSettlementService(content);
        int index = 0;
        start = WithPlayer(start, start.PlayerCharacter with { SpiritStones = 1000 });
        string cast = start.Characters.First(c => c.PersonId != start.PlayerPersonId && c.IsAlive).PersonId;
        foreach (EventTemplateDefinition template in content.Events.All.Where(t => t.OptionList.Count > 0))
        {
            string? figure = template.HasCast ? cast : null;
            WorldSnapshot world = start with { PendingRoadEvent = new PendingRoadEvent(template.Kind, figure) };
            if (_hover)
            {
                Kinds.Add(template.Kind);
                var choice = new PendingChoiceEvent(template.Title, template.Body, template.OptionList, template.Kind, FigurePersonId: figure);
                var tips = Hovering(() =>
                {
                    var sw = Stopwatch.StartNew();
                    var shown = RoadEventPreviewer.BuildPreviews(content, world, choice);
                    Times.Add(sw.ElapsedMilliseconds);
                    return shown;
                });
                PreviewText.ForceEnglish = true;
                RoadEventPreviewer.BuildPreviews(content, world, choice);
                PreviewText.ForceEnglish = false;
                foreach (EventOptionDefinition option in template.OptionList) Tally(tips.GetValueOrDefault(option.Id), disabled: false);
            }
            EventOptionDefinition pick = template.OptionList[index % template.OptionList.Count];
            if (RoadEventPending.Answer(world, content, effects, pick.Id) is { } answer)
            {
                WorldSnapshot after = answer.Settlement?.Outcome.World ?? world;
                Log($"{template.Kind}/{pick.Id} {answer.Kind}", after, answer.Settlement?.Outcome.Lines);
                start = after with { PendingRoadEvent = null };
            }
            if (++index % 12 == 0) start = Advance(content, start, 10);
            if (!start.PlayerCharacter.IsAlive) break;
            if (start.PersonById(cast)?.IsAlive != true) cast = start.Characters.First(c => c.PersonId != start.PlayerPersonId && c.IsAlive).PersonId;
        }
    }

    // Character, gear, Fortune, gift and workshop tooltips between real actions: refining, taking a Fortune, giving a gift, passing time.
    private static void Build(JsonContentCatalog content, WorldSnapshot world)
    {
        ItemStack[] goods = content.Items.All.Where(i => i.ReserveReason.Length == 0).GroupBy(i => (i.Category, i.Tier)).Select(g => g.First())
            .Select((i, n) => new ItemStack(i.Id, 1, EntryId: "build." + n, Quality: i.Equipment != null ? 2 : 0,
                Affix: i.Equipment != null ? new GearAffix("affix.thorns", 1000) : null,
                Provenance: n % 2 == 0 ? new[] { new ItemProvenanceStep("crafted", "", world.CurrentDate, world.PlayerPersonId) } : null)).ToArray();
        ItemStack worn = goods.First(s => s.Affix != null);
        world = WithPlayer(world, world.PlayerCharacter with { Realm = "炼气", RealmStage = 1, SpiritStones = 100000, Possessions = goods, Gear = new[] { new EquippedItem(new[] { "slot.test" }, worn with { EntryId = "build.worn" }) } });
        GearRefineDefinition rules = content.CraftModel.Refine!;
        for (int turn = 0; turn < 5 && world.PlayerCharacter.IsAlive; turn++)
        {
            WorldSnapshot now = world;
            if (_hover)
            {
                foreach (bool english in new[] { false, true })
                {
                    PreviewText.ForceEnglish = english;
                    Hovering(() => BuildTips(content, now, rules));
                }
                PreviewText.ForceEnglish = false;
            }
            WorldCharacter me = world.PlayerCharacter;
            // The next roll after each hover has to be the one the game would have made anyway.
            Random stream = DeterministicRng.CreateStream(world.WorldSeed, "build", "refine", turn.ToString(), turn);
            ItemStack piece = me.Items.First(s => s.Affix != null && GearRefineRules.TierOf(s, content.Items.Find(s.ItemId)) < 5);
            var refined = GearRefineRules.TierUpRoll(piece, content.Items.Find(piece.ItemId), 2, false, rules, stream);
            IReadOnlyList<string> offer = RealmFormService.Draw(content.Affixes, me, 3, stream, content.CharacterFortunePool);
            me = RealmFormService.Offer(me with { Possessions = me.Items.Select(s => s.EntryId == piece.EntryId ? refined.Stack : s).ToArray() }, offer);
            var chosen = RealmFormService.Choose(content.Affixes, content.CharacterFortunePool, me, offer[turn % offer.Count], content.CultivationModel);
            world = WithPlayer(world, chosen.Person);
            Log("refine and Fortune", world, new { refined.Succeeded, offer, chosen.Reason });

            RelationLedger relations = RelationLedger.FromSnapshot(world.Relations, world.Favours);
            MessageLedger messages = MessageLedger.FromSnapshot(world.Messages, new MessagePropagationService());
            WorldCharacter receiver = world.Characters.First(c => c.PersonId != me.PersonId && c.IsAlive);
            ItemStack gift = world.PlayerCharacter.Items.First(s => content.Items.Find(s.ItemId)!.Category == "pill");
            InteractionOutcome given = new InteractionOutcomeService(content).GiftByLetter(world, receiver, relations, messages, GiftBundle.Key(new[] { GiftBundle.Pick.Of(gift, 1) }));
            world = given.World with { Relations = relations.ToSnapshot() };
            Log("gift", world, new { given.Lines, relations.State(receiver.PersonId, me.PersonId).AffinityValue });
            world = Advance(content, world, 30);
        }
    }

    private static IReadOnlyDictionary<string, string> BuildTips(JsonContentCatalog content, WorldSnapshot world, GearRefineDefinition rules)
    {
        var tips = new Dictionary<string, string>(StringComparer.Ordinal);
        WorldCharacter me = world.PlayerCharacter;
        void Show(string id, string tip)
        {
            tips.Add(id, tip);
            Count(tip.Length > 0 ? "build_tips" : "build_tips_empty");
        }
        foreach (ItemStack stack in me.Items)
        {
            ItemDefinition item = content.Items.Find(stack.ItemId)!;
            foreach (bool shop in new[] { false, true }) Show($"{stack.EntryId}/{shop}", BuildAndGearPreviewer.BuildItemDeepDetails(content, world, item, stack, shop) + BuildAndGearPreviewer.BuildItemPrefixWarning(content, world, item, stack, shop));
            if (item.Equipment == null) continue;
            int tier = GearRefineRules.TierOf(stack, item);
            Show("refine/" + stack.EntryId, WorldSystemPreviewer.BuildRefineTooltip(new GearRefinePreview(true, "", tier, tier + 1, 6, false, true, 100, 3, 2, 0, rules.TierUpBasePct(Math.Min(5, tier + 1)), 0, 50),
                new GearRefineRequest(GearRefineKind.TierUp, "", stack.EntryId, Array.Empty<(string, int)>()), rules, content, me));
            Show("forge/" + stack.EntryId, WorldSystemPreviewer.BuildForgeTooltip(content, new ForgePreview(true, "", "", 6, tier, tier, new[] { item }, null, true, new ForgeScore(content.CraftModel.ForgeRules.QualityBands[2], 0, 0, 0, 0), null, new Dictionary<string, int>(), 1),
                Array.Empty<(string, int)>(), content.CraftModel.ForgeRules, "炼器", me));
        }
        foreach (AffixEntry entry in content.Affixes.TakeableBy("acquired")) Show(entry.Id, BuildAndGearPreviewer.BuildAcquiredAffixNotes(entry, content.Affixes, me, content.Items));
        foreach (FortuneTraitDefinition trait in content.CharacterFortunePool.Traits) Show(trait.Id, string.Join("\n", BuildAndGearPreviewer.BuildInnateNotes(trait, content.CultivationModel)));
        foreach (SpiritualRootDefinition root in content.CharacterFortunePool.SpiritualRoots) Show(root.Id, BuildAndGearPreviewer.BuildRootChipTooltip(root, me, known: true));
        Show("gift", WorldSystemPreviewer.BuildGiftFormulaNote(content));
        Show("mind", BuildAndGearPreviewer.BuildMindPowerExtra(me, content));
        var view = RealmCoreService.View(world, me, content);
        foreach (string pick in new[] { "clan", "heir", "refine" }) Show("soul/" + pick, ProgressionPreviewer.BuildSpiritStrokeTooltip(view, new RealmStrokeCard(pick, pick, "", true), content, me, world));
        return tips;
    }

    private static WorldSnapshot WithPlayer(WorldSnapshot world, WorldCharacter player) =>
        world with { Characters = world.Characters.Select(c => c.PersonId == player.PersonId ? player : c).ToArray() };
}

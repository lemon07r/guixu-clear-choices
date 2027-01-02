using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Guixu.Stage.Combat;
using Guixu.Stage.Contracts;
using Xgame.Application.Beasts;
using Xgame.Application.Combat;
using Xgame.Application.Contracts;
using Xgame.Application.Cultivation;
using Xgame.Application.Items;
using Xgame.Application.Society;
using Xgame.Application.World;
using Xgame.Domain.Characters;
using Xgame.Domain.Combat;
using Xgame.Domain.Content;
using Xgame.Domain.Decisions;
using Xgame.Domain.World;
using Xgame.GodotPresentation.Navigation;
using Xgame.GodotPresentation.Ui;

namespace ClearChoices;

public static class RoadEventPreviewer
{
    public static IReadOnlyDictionary<string, string> BuildPreviews(
        IContentCatalog content,
        WorldSnapshot? world,
        PendingChoiceEvent choice)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        if (world == null)
        {
            return result;
        }

        using var quiet = new QuietScope();
        foreach (EventOptionDefinition option in choice.Options)
        {
            // The game already says why a disabled option can't be picked.
            if (choice.Disabled?.ContainsKey(option.Id) == true) continue;
            try
            {
                foreach (var (id, preview) in BuildPreview(content, world, choice with { Options = new[] { option } })) result[id] = preview;
                result.TryAdd(option.Id, MainlinePreviewer.NotPreviewed());
            }
            catch (Exception ex)
            {
                Console.WriteLine($"GUIXU_CLEAR_CHOICES_EVENT_ERR ({choice.Kind}/{option.Id}): {ex.Message}");
                result[option.Id] = MainlinePreviewer.NotPreviewed();
            }
        }
        return result;
    }

    private static Dictionary<string, string> BuildPreview(IContentCatalog content, WorldSnapshot world, PendingChoiceEvent choice)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        if (choice.Kind == "travel_encounter")
        {
            BuildTravelEncounterPreviews(content, world, choice, result);
            return result;
        }

        if (choice.Kind == "realm_form")
        {
            BuildRealmFormPreviews(content, choice, result);
            return result;
        }

        EventTemplateDefinition? original = content.Events.ForKind(choice.Kind);
        if (original != null)
        {
            EventTemplateDefinition template = RoadEventRules.ForPlayer(original, world.PlayerCharacter, content);
            string? castId = template.HasCast ? choice.FigurePersonId : null;
            // Door templates declare no cast; whoever is at the door comes only as the figure.
            string? whoId = castId ?? (choice.IsDoorChoice ? choice.FigurePersonId : null);
            WorldCharacter? cast = !string.IsNullOrEmpty(whoId) ? world.PersonById(whoId) : null;
            bool isRoad = choice.Kind.StartsWith("road.", StringComparison.Ordinal);

            foreach (EventOptionDefinition uiOpt in choice.Options)
            {
                if (uiOpt.Id == RoadEventRules.RecognizedPassOption)
                {
                    var lb = new PreviewText.LedgerBuilder();
                    lb.Group(PreviewText.L("结果预览", "Outcome Preview"));
                    lb.Row(TooltipLedger.Tone.Muted, PreviewText.L("放行", "Safe passage"), PreviewText.L("无数值变化", "No mechanical effect"));
                    result[uiOpt.Id] = lb.Build();
                    continue;
                }

                EventOptionDefinition opt = template.OptionList.FirstOrDefault(o => o.Id == uiOpt.Id) ?? uiOpt;
                string preview = BuildTemplateOptionPreview(world, content, template, opt, castId, cast, isRoad, choice.Identity);
                if (!string.IsNullOrEmpty(preview))
                {
                    result[uiOpt.Id] = preview;
                }
            }
            return result;
        }

        // Generic fallback for programmatic PendingChoiceEvents (seclusion, door talks, etc.)
        WorldCharacter? figCast = !string.IsNullOrEmpty(choice.FigurePersonId) ? world.PersonById(choice.FigurePersonId) : null;
        foreach (EventOptionDefinition opt in choice.Options)
        {
            if (opt.EffectList.Count == 0 && opt.LootContainer == null && string.IsNullOrEmpty(opt.SettlementOwner))
            {
                continue;
            }
            var lb = new PreviewText.LedgerBuilder();
            lb.Group(PreviewText.L("结果预览", "Outcome Preview"));
            AppendResolvedOption(lb, world, content, null, opt, figCast, roadRewardScaling: false, choice.Identity);
            if (lb.HasRows)
            {
                result[opt.Id] = lb.Build();
            }
        }
        return result;
    }

    private static string BuildTemplateOptionPreview(
        WorldSnapshot world,
        IContentCatalog content,
        EventTemplateDefinition template,
        EventOptionDefinition opt,
        string? castId,
        WorldCharacter? cast,
        bool isRoad,
        object? identity)
    {
        var lb = new PreviewText.LedgerBuilder();
        bool showHidden = ModConfig.Current.ShowHiddenDetails;

        if (!opt.HasOutcomes || template.SituationList.Count == 0)
        {
            EventOptionDefinition resolved = RoadEventRules.ForYou(template, opt, null, world, content, castId);
            lb.Group(PreviewText.L("结果预览", "Outcome Preview"));
            AppendResolvedOption(lb, world, content, template, resolved, cast, isRoad, identity);
            return lb.Build();
        }

        List<EventSituationDefinition> eligible = GetEligibleSituations(world, content, template, castId, cast, out bool usedLeans);
        bool known = ModConfig.Current.RevealHiddenSituations
            || RoadEventRules.SeesThrough(world, content, castId)
            || eligible.Count <= 1;

        if (known)
        {
            EventSituationDefinition? activeSit = RoadEventRules.SituationOf(world, template, castId, content);
            if (activeSit != null)
            {
                EventOptionDefinition resolved = RoadEventRules.ForYou(template, opt.At(activeSit.Id), activeSit.Id, world, content, castId);
                string header = RoadEventRules.SeesThrough(world, content, castId)
                    ? PreviewText.L("结果预览 (灵识识破)", "Outcome Preview (Spirit Sense)")
                    : PreviewText.L("结果预览", "Outcome Preview");
                lb.Group(header);
                AppendResolvedOption(lb, world, content, template, resolved, cast, isRoad, identity);
                if (opt.HasOutcomes)
                {
                    AppendHiddenCostWarning(lb, resolved, world.PlayerCharacter, content);
                }
                return lb.Build();
            }
        }

        // Unknown situation: compute exact normalized probabilities and merge identical mechanical branches
        var branches = new List<(double Prob, EventOptionDefinition Resolved)>();
        if (usedLeans)
        {
            double p = 1.0 / eligible.Count;
            foreach (EventSituationDefinition s in eligible)
            {
                branches.Add((p, RoadEventRules.ForYou(template, opt.At(s.Id), s.Id, world, content, castId)));
            }
        }
        else
        {
            int totalWeight = Math.Max(1, eligible.Sum(s => Math.Max(0, s.Weight)));
            foreach (EventSituationDefinition s in eligible)
            {
                double p = Math.Max(0, s.Weight) / (double)totalWeight;
                if (p > 0)
                {
                    branches.Add((p, RoadEventRules.ForYou(template, opt.At(s.Id), s.Id, world, content, castId)));
                }
            }
        }

        var merged = new List<(double Prob, EventOptionDefinition Resolved, string Sig)>();
        foreach (var b in branches)
        {
            string sig = SignatureOf(b.Resolved, showHidden);
            int idx = merged.FindIndex(m => m.Sig == sig);
            if (idx >= 0)
            {
                merged[idx] = (merged[idx].Prob + b.Prob, merged[idx].Resolved, sig);
            }
            else
            {
                merged.Add((b.Prob, b.Resolved, sig));
            }
        }

        if (merged.Count == 1)
        {
            lb.Group(PreviewText.L("结果预览", "Outcome Preview"));
            AppendResolvedOption(lb, world, content, template, merged[0].Resolved, cast, isRoad, identity);
            AppendHiddenCostWarning(lb, merged[0].Resolved, world.PlayerCharacter, content);
        }
        else
        {
            for (int i = 0; i < merged.Count; i++)
            {
                string pct = Math.Round(merged[i].Prob * 100.0).ToString("0", CultureInfo.InvariantCulture);
                lb.Group(PreviewText.L($"可能局势 {i + 1} ({pct}%)", $"Possible Outcome {i + 1} ({pct}%)"));
                AppendResolvedOption(lb, world, content, template, merged[i].Resolved, cast, isRoad, identity);
            }
        }

        return lb.Build();
    }

    private static List<EventSituationDefinition> GetEligibleSituations(
        WorldSnapshot world,
        IContentCatalog content,
        EventTemplateDefinition template,
        string? castId,
        WorldCharacter? cast,
        out bool usedLeans)
    {
        usedLeans = false;
        IReadOnlyList<EventSituationDefinition> pool = template.SituationList;
        if (pool.Any(s => s.WhenList.Count > 0))
        {
            var filtered = pool.Where(s =>
                EventConditions.Hold(s.When, EventConditionScope.OfSituation(world, content, template.Kind, s.Id, castId))).ToList();
            if (filtered.Count > 0)
            {
                pool = filtered;
            }
        }

        if (cast != null && pool.Any(s => s.Leans != null && s.Leans.Count > 0))
        {
            usedLeans = true;
            PersonalityProfile traits = cast.Traits;
            int Score(EventSituationDefinition s) =>
                (s.Leans ?? new Dictionary<string, int>()).Sum(pair => pair.Value * PersonalityBias.AxisValue(traits, pair.Key));
            int best = pool.Max(Score);
            return pool.Where(s => Score(s) == best).ToList();
        }

        return pool.ToList();
    }

    private static void AppendPouch(
        PreviewText.LedgerBuilder lb, WorldSnapshot world, IContentCatalog content, EventTemplateDefinition? template, EventOptionDefinition opt, WorldCharacter? cast)
    {
        if (!RealRolls.On || template == null || opt.LootContainer == null || RealRolls.Pouch(world, content, template, opt, cast) is not { } bag) return;
        foreach (var (label, value) in RealRolls.Contents(bag, content))
        {
            lb.Row(TooltipLedger.Tone.Gain, PreviewText.L($"袋中 · {label}", $"Inside · {label}"), value);
        }
        lb.Tail(RealRolls.Note);
    }

    private static void AppendResolvedOption(
        PreviewText.LedgerBuilder lb,
        WorldSnapshot world,
        IContentCatalog content,
        EventTemplateDefinition? template,
        EventOptionDefinition opt,
        WorldCharacter? cast,
        bool roadRewardScaling,
        object? identity)
    {
        bool showHidden = ModConfig.Current.ShowHiddenDetails;

        if (opt.Contest != null)
        {
            int pct = RoadEventRules.ContestChance(opt.Contest.Kind, world, content, cast);
            bool? won = RealRolls.On && template != null ? RealRolls.WinsContest(world, content, template, opt, cast) : null;
            if (won is { } real)
            {
                lb.Group(real ? PreviewText.L($"真实结果：判定成功（原本 {pct}%）", $"Real Result: Succeeds ({pct}% success chance)")
                    : PreviewText.L($"真实结果：判定失败（原本成功率 {pct}%）", $"Real Result: Fails ({pct}% success chance)"));
                lb.Tail(RealRolls.Note);
            }
            if (won != false)
            {
                if (won == null) lb.Group(PreviewText.L($"判定成功 ({pct}%)", $"If Succeeds ({pct}%)"));
                var winEntries = EffectDescriber.DescribeEffects(
                    world, content, opt.EffectList, cast, template, opt.LootContainer, opt.SettlementOwner, showHidden, roadRewardScaling, identity);
                AppendEntries(lb, winEntries);
                if (won == true && winEntries.Count == 0) lb.Row(TooltipLedger.Tone.Muted, PreviewText.L("后果", "Effect"), PreviewText.L("无数值变化", "No mechanical effect"));
                AppendPouch(lb, world, content, template, opt, cast);
                if (won == true) return;
            }

            if (won == null) lb.Group(PreviewText.L($"判定失败 ({100 - pct}%)", $"If Fails ({100 - pct}%)"));
            var failEffects = opt.Contest.FailEffects ?? new List<EffectInstruction>();
            if (failEffects.Count == 0)
            {
                lb.Row(TooltipLedger.Tone.Muted, PreviewText.L("失败后果", "On Failure"), PreviewText.L("无额外惩罚", "No extra penalty"));
            }
            else
            {
                AppendEntries(lb, EffectDescriber.DescribeEffects(
                    world, content, failEffects, cast, template, null, null, showHidden, roadRewardScaling));
            }
            return;
        }

        var entries = EffectDescriber.DescribeEffects(
            world, content, opt.EffectList, cast, template, opt.LootContainer, opt.SettlementOwner, showHidden, roadRewardScaling, identity);
        if (entries.Count == 0)
        {
            if (!string.IsNullOrEmpty(opt.SettlementOwner))
            {
                if (!string.IsNullOrWhiteSpace(opt.Hint))
                {
                    lb.Row(TooltipLedger.Tone.Plain, PreviewText.L("说明", "Effect"), PreviewText.T(opt.Hint));
                }
            }
            else
            {
                lb.Row(TooltipLedger.Tone.Muted, PreviewText.L("后果", "Effect"), PreviewText.L("无数值变化", "No mechanical effect"));
            }
        }
        else
        {
            AppendEntries(lb, entries);
        }
        AppendPouch(lb, world, content, template, opt, cast);

        if (showHidden && template != null && RoadEventRules.IsGoodDeed(template, opt, cast?.PersonId))
        {
            lb.Row(TooltipLedger.Tone.Gain, PreviewText.L("隐藏声望", "Hidden Repute"), PreviewText.L("记作善行 (提升名望)", "Counts as good deed"));
        }
    }

    private static void AppendEntries(PreviewText.LedgerBuilder lb, List<EffectDescriber.PreviewEntry> entries)
    {
        foreach (var e in entries)
        {
            lb.Row(e.Tone, e.Label, e.Value);
        }
    }

    private static void AppendHiddenCostWarning(
        PreviewText.LedgerBuilder lb,
        EventOptionDefinition opt,
        WorldCharacter player,
        IContentCatalog content)
    {
        RoadEventRules.BearHiddenCosts(opt, player, content, out IReadOnlyList<string> leftBehind);
        if (leftBehind.Count > 0)
        {
            string names = string.Join(", ", leftBehind.Select(PreviewText.T));
            lb.Tail(PreviewText.L($"行囊满时将遗落：{names}", $"Pack full — left behind: {names}"));
        }
    }

    private static string SignatureOf(EventOptionDefinition opt, bool showHidden)
    {
        string effs = string.Join(";", opt.EffectList
            .Where(e => showHidden || (e.Type != EffectType.VarSet && e.Type != EffectType.VarAdd && e.Type != EffectType.EventChain && e.Type != EffectType.NewsLine))
            .Select(e => $"{e.Type}:{e.Amount}:{e.ItemId}:{e.Scope}:{e.Source}:{e.EventKind}:{e.Key}"));
        string contest = opt.Contest == null
            ? ""
            : $"|C:{opt.Contest.Kind}:{string.Join(";", (opt.Contest.FailEffects ?? new List<EffectInstruction>()).Select(e => $"{e.Type}:{e.Amount}:{e.ItemId}"))}";
        string loot = opt.LootContainer == null ? "" : $"|L:{opt.LootContainer.BodyItemId}";
        string owner = string.IsNullOrEmpty(opt.SettlementOwner) ? "" : $"|O:{opt.SettlementOwner}";
        return effs + contest + loot + owner;
    }

    private static void BuildTravelEncounterPreviews(
        IContentCatalog content,
        WorldSnapshot world,
        PendingChoiceEvent choice,
        Dictionary<string, string> result)
    {
        if (choice.Identity is not TravelEncounter encounter)
        {
            return;
        }
        WorldCharacter player = world.PlayerCharacter;

        foreach (EventOptionDefinition opt in choice.Options)
        {
            var lb = new PreviewText.LedgerBuilder();
            if (opt.Id == "avoid")
            {
                var ctx = new CombatContext(
                    content.Items, content.Effects, null, null,
                    content.CultivationMethods, content.CombatModel, null,
                    content.Engravings, null, null, content.ArrayModel,
                    null, null, null, content.CombatFxCatalog)
                {
                    Beasts = content.BeastCatalog
                };
                Combatant left = CombatService.ToCombatant(player, content.CultivationModel, ctx);
                // Its exact stage is rolled and may be hidden, so a sure escape is claimed only if every stage allows it.
                BeastSpecies beast = encounter.FightingSpecies;
                bool[] outmatches = Enumerable.Range(beast.MinStage, beast.MaxStage - beast.MinStage + 1)
                    .Select(stage => EngagementRules.Advantage(left, BeastVariants.Scaled(
                        BeastCombatRules.ToCombatant(beast, stage, content.CultivationModel), BeastVariants.VitalityScaleOf(encounter.Variant))) > 0).ToArray();
                bool outmatch = outmatches.All(o => o);
                double baseChance = content.BeastCatalog.EncounterModel.AvoidanceChanceWhenOutmatched
                    * (encounter.Species.Disposition == "灵兽" ? 1.5 : 1.0);
                int pct = outmatch ? 100 : (int)Math.Round(Math.Min(0.95, baseChance) * 100.0);

                lb.Group(PreviewText.L("避走概率", "Escape Preview"));
                if (RealRolls.On)
                {
                    bool away = RealRolls.Escapes(world, encounter, content, left, Math.Min(0.95, baseChance));
                    lb.Row(away ? TooltipLedger.Tone.Gain : TooltipLedger.Tone.Loss, RealRolls.Title,
                        away ? PreviewText.L("成功脱身", "You get away") : PreviewText.L("被追上", "It catches you"));
                    lb.Tail(RealRolls.Note);
                }
                lb.Row(outmatch ? TooltipLedger.Tone.Gain : TooltipLedger.Tone.Plain,
                    PreviewText.L("脱身成算", "Escape Chance"),
                    outmatch ? PreviewText.L("100% (实力碾压)", "100% (Outmatch)")
                    : outmatches.Any(o => o) ? PreviewText.L($"{pct}%（若妖兽修为较低则 100%）", $"{pct}% (100% if the beast is at a lower stage)")
                    : $"{pct}%");
                if (!outmatch)
                {
                    lb.Row(TooltipLedger.Tone.Loss,
                        PreviewText.L("失手后果", "On Failure"),
                        PreviewText.L("遭妖兽突袭开战 (不可撤退)", "Ambushed combat (no retreat)"));
                }
            }
            else if (opt.Id == "fight")
            {
                lb.Group(PreviewText.L("交战详情", "Combat Preview"));
                if (RealRolls.On)
                {
                    BeastSpecies foe = encounter.FightingSpecies;
                    int stage = RealRolls.BeastStage(world, encounter, content);
                    lb.Row(TooltipLedger.Tone.Plain, PreviewText.L("妖兽真实修为", "Beast's Real Stage"),
                        PreviewText.L($"{foe.Realm}{stage}层", $"{PreviewText.T(foe.Realm)}, stage {stage}"));
                }
                lb.Row(TooltipLedger.Tone.Loss,
                    PreviewText.L("战斗风险", "Risk"),
                    PreviewText.L("生死相搏 (可尝试撤退)", "Lethal combat (retreat allowed)"));
                var spoils = BeastSpoilsRules.Most(encounter.Species, player.TierOf("御兽"), content.Items);
                foreach (var (itemId, qty) in spoils.Take(5))
                {
                    lb.Row(TooltipLedger.Tone.Gain, PreviewText.ItemName(content, itemId), $"+≤{qty}");
                }
            }
            else if (opt.Id == "tame")
            {
                lb.Group(PreviewText.L("收服后果", "Taming Preview"));
                if (RealRolls.On)
                {
                    bool tamed = RealRolls.Tames(world, encounter, content);
                    lb.Row(tamed ? TooltipLedger.Tone.Gain : TooltipLedger.Tone.Loss, RealRolls.Title,
                        tamed ? PreviewText.L("收服成功", "Tamed") : PreviewText.L("收服失败", "Refuses you"));
                    lb.Tail(RealRolls.Note);
                }
                lb.Row(TooltipLedger.Tone.Loss,
                    PreviewText.L("失手后果", "On Failure"),
                    PreviewText.L("当场开战，妖兽先手 (不可撤退)", "Ambushed combat, beast acts first"));
            }

            if (lb.HasRows)
            {
                result[opt.Id] = lb.Build();
            }
        }
    }

    private static void BuildRealmFormPreviews(
        IContentCatalog content,
        PendingChoiceEvent choice,
        Dictionary<string, string> result)
    {
        foreach (EventOptionDefinition opt in choice.Options)
        {
            AffixEntry? affix = content.Affixes.EntryById(opt.Id);
            if (affix == null) continue;
            var lb = new PreviewText.LedgerBuilder();
            lb.Group(PreviewText.L("气运详情", "Fortune Preview"));
            lb.Row(TooltipLedger.Tone.Gain, PreviewText.T(affix.Name), PreviewText.T(affix.Description));
            result[opt.Id] = lb.Build();
        }
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Xgame.Application.Contracts;
using Xgame.Application.Cultivation;
using Xgame.Application.World;
using Xgame.Domain.Characters;
using Xgame.Domain.Cognition;
using Xgame.Domain.Content;
using Xgame.Domain.Cultivation;
using Xgame.Domain.World;
using Xgame.GodotPresentation.Ui;

namespace ClearChoices;

public static class ProgressionPreviewer
{
    public sealed record FoundationReachability(
        PlatformKind Platform,
        bool IsCurrentProjected,
        bool ReachableIn10,
        bool ReachableIn14,
        int MinNeedQi,
        int MinNeedBody,
        int MinNeedSpirit,
        int MinExtraMarks);

    public sealed record PlatformComparisonRow(
        PlatformKind Platform,
        string UnlockCondition,
        string SplitSummary,
        string StatGainsSummary,
        string TraitSummary,
        string GoldenLeanSummary,
        FoundationReachability? Reachability);

    public sealed record FoundationStatsDelta(
        int VitalityHp,
        int Might,
        int Dao,
        int MindPower,
        double Mana,
        double SwiftnessPct);

    private static readonly WorldCharacter ComparisonSubject = new("clear.choices.preview",
        new CharacterProfile("", "", null!, new[] { "fire" }, Array.Empty<string>(),
            new Dictionary<string, int>(), new Dictionary<string, double>(), ""),
        0, "", "", "", 1, 0, "", "", "");

    public static FoundationStatsDelta ComputeFoundationPeak10Stats(
        PlatformKind platform,
        BreakthroughFormTier tier,
        CultivationModelDefinition model)
    {
        int rank = model.RealmRankOf("筑基");
        RealmDefinition foundation = model.Realms[rank];
        WorldCharacter peak = ComparisonSubject with
        {
            Realm = foundation.Id,
            RealmStage = foundation.EffectiveThreshold,
            CultivationPoints = int.MaxValue,
            RealmCore = new RealmCoreRecord
            {
                Platform = platform.Id,
                Forms = new Dictionary<string, string> { [foundation.Id] = tier.Name }
            }
        };
        // Zero only the Foundation packet in a private model copy, so prior realms and tracks cancel.
        var baselineRealms = model.Realms.ToList();
        baselineRealms[rank] = foundation with { Share = 0 };
        RealmPoints total = RealmShareRules.Of(peak, model);
        RealmPoints baseline = RealmShareRules.Of(peak, model with { Realms = baselineRealms });
        return new FoundationStatsDelta(total.Vitality - baseline.Vitality, total.Attack - baseline.Attack,
            total.Spell - baseline.Spell, total.Spirit - baseline.Spirit, total.Focus - baseline.Focus,
            total.Swiftness - baseline.Swiftness);
    }

    internal static string FoundationDeltaLabel(CultivationModelDefinition model) => PreviewText.L(
        $"筑基境界份额：入境 {model.StatShares.EntryShares:0.##} 份及满层进度，不含炼体/炼神",
        $"Foundation realm shares only: {model.StatShares.EntryShares:0.##} entry shares plus peak-stage progress (excludes Body/Spirit tracks)");

    public static IReadOnlyList<FoundationReachability> AnalyzeFoundationReachability(
        IReadOnlyList<string> strokesAfterPick,
        CultivationModelDefinition model,
        bool isRootless)
    {
        List<string> baseStrokes = strokesAfterPick
            .Where(s => !string.IsNullOrEmpty(s))
            .Take(14)
            .ToList();

        PlatformKind currentProjected = isRootless
            ? RealmCoreRules.Platform("jingang")!
            : RealmCoreRules.ResolvePlatform(baseStrokes);

        var results = new List<FoundationReachability>(RealmCoreRules.Platforms.Count);
        foreach (PlatformKind target in RealmCoreRules.Platforms)
        {
            if (isRootless)
            {
                bool isVajra = target.Id == "jingang";
                results.Add(new FoundationReachability(
                    target,
                    currentProjected.Id == target.Id,
                    isVajra,
                    isVajra,
                    0, 0, 0, isVajra ? 0 : int.MaxValue));
                continue;
            }

            if (currentProjected.Id == target.Id)
            {
                results.Add(new FoundationReachability(target, true, true, true, 0, 0, 0, 0));
                continue;
            }

            var best10 = FindMinAdditions(baseStrokes, target.Id, 10);
            var best14 = FindMinAdditions(baseStrokes, target.Id, 14);
            var best = best10.Found ? best10 : best14;
            results.Add(new FoundationReachability(
                target,
                false,
                best10.Found,
                best14.Found,
                best.Found ? best.Q : 0,
                best.Found ? best.B : 0,
                best.Found ? best.S : 0,
                best.Found ? (best.Q + best.B + best.S) : int.MaxValue));
        }
        return results;
    }

    private static (bool Found, int Q, int B, int S) FindMinAdditions(
        List<string> baseStrokes,
        string targetId,
        int maxTotalSlots)
    {
        int rem = Math.Max(0, maxTotalSlots - baseStrokes.Count);
        string[] order = targetId switch
        {
            "jingang" => new[] { "qi", "spirit", "body" },
            "mingshen" => new[] { "qi", "body", "spirit" },
            _ => new[] { "body", "spirit", "qi" }
        };

        for (int extra = 1; extra <= rem; extra++)
        {
            for (int q = 0; q <= extra; q++)
            {
                for (int b = 0; b <= extra - q; b++)
                {
                    int s = extra - q - b;
                    var trial = new List<string>(baseStrokes.Count + extra);
                    trial.AddRange(baseStrokes);
                    foreach (string kind in order)
                    {
                        int count = kind == "qi" ? q : (kind == "body" ? b : s);
                        for (int k = 0; k < count; k++) trial.Add(kind);
                    }
                    if (RealmCoreRules.ResolvePlatform(trial).Id == targetId)
                    {
                        return (true, q, b, s);
                    }
                }
            }
        }
        return (false, 0, 0, 0);
    }

    public static IReadOnlyList<PlatformComparisonRow> BuildPlatformComparisonRows(
        CultivationModelDefinition model,
        BreakthroughFormTier tier,
        IReadOnlyList<string>? currentStrokes = null,
        bool isRootless = false)
    {
        IReadOnlyList<FoundationReachability>? reach = currentStrokes != null
            ? AnalyzeFoundationReachability(currentStrokes, model, isRootless)
            : null;
        var reachMap = reach?.ToDictionary(r => r.Platform.Id, StringComparer.Ordinal);

        var rows = new List<PlatformComparisonRow>(RealmCoreRules.Platforms.Count);
        foreach (PlatformKind p in RealmCoreRules.Platforms)
        {
            FoundationStatsDelta delta = ComputeFoundationPeak10Stats(p, tier, model);
            RealmTrait? trait = RealmTraitRules.PlatformTraitFor(p, tier, model);
            string traitText = trait != null ? PreviewText.T(trait.Text) : "-";
            string split = FormatSplit(p);
            string stats = PreviewText.L(
                $"气血+{delta.VitalityHp} 杀伐+{delta.Might} 道法+{delta.Dao} 念力+{delta.MindPower} 灵力+{delta.Mana:0.##} 遁速+{delta.SwiftnessPct:0.##}%",
                $"HP+{delta.VitalityHp} Might+{delta.Might} Dao+{delta.Dao} Mind+{delta.MindPower} Mana+{delta.Mana:0.##} Swift+{delta.SwiftnessPct:0.##}%");
            string lean = string.Join("→", RealmCoreRules.GoldenLeanOf(p).Select(s => PreviewText.T(RealmCoreRules.GoldenName(s))));
            rows.Add(new PlatformComparisonRow(
                p,
                PlatformUnlockText(p.Id),
                split,
                stats,
                traitText,
                lean,
                reachMap != null && reachMap.TryGetValue(p.Id, out var r) ? r : null));
        }
        return rows;
    }

    public static string BuildQiStrokeTooltip(
        RealmCoreView view,
        int slot,
        RealmStrokeCard card,
        IContentCatalog content,
        WorldCharacter? player)
    {
        CultivationModelDefinition model = content.CultivationModel;
        var lb = new PreviewText.LedgerBuilder(24);
        bool isSword = player != null && TrackBarRules.OneBar(player);
        bool isBodyRealm = player != null && TrackBarRules.BodyIsRealm(player) && !isSword;
        List<string> beforeStrokes = view.Strokes
            .Where(st => !string.IsNullOrEmpty(st))
            .ToList();
        PlatformKind beforeProjected = isBodyRealm
            ? RealmCoreRules.Platform("jingang")!
            : RealmCoreRules.ResolvePlatform(beforeStrokes);

        List<string> afterStrokes = BuildAfterStrokes(view.Strokes, slot, card.Value);
        PlatformKind projected = isBodyRealm
            ? RealmCoreRules.Platform("jingang")!
            : RealmCoreRules.ResolvePlatform(afterStrokes);

        int q = afterStrokes.Count(s => s == "qi");
        int b = afterStrokes.Count(s => s == "body");
        int s = afterStrokes.Count(s => s == "spirit");
        int rem10 = Math.Max(0, 10 - afterStrokes.Count);
        int rem14 = Math.Max(0, 14 - afterStrokes.Count);

        lb.Group(PreviewText.L("选择此项后", "After This Pick"));
        string projLabel = beforeProjected.Id != projected.Id
            ? $"{PreviewText.T(beforeProjected.Name)} → {PreviewText.T(projected.Name)} ({FormatSplit(projected)})"
            : $"{PreviewText.T(projected.Name)} ({FormatSplit(projected)})";
        lb.Row(beforeProjected.Id != projected.Id ? TooltipLedger.Tone.Gain : TooltipLedger.Tone.Plain,
            PreviewText.L("预计道台", "Projected"),
            projLabel);
        lb.Row(TooltipLedger.Tone.Plain,
            PreviewText.L("印记分布", "Marks (Q/B/S)"),
            $"{q}/{b}/{s}  ({PreviewText.L($"余 {rem10} 到十层 / {rem14} 到十四层", $"{rem10} left to 10 / {rem14} to 14")})");

        BreakthroughFormTier lowTier = model.BreakthroughForm.Tiers.OrderBy(t => t.MinScore).First();
        BreakthroughFormTier peakTier = model.BreakthroughForm.Tiers.OrderByDescending(t => t.MinScore).First();
        FoundationStatsDelta lowStats = ComputeFoundationPeak10Stats(projected, lowTier, model);
        FoundationStatsDelta peakStats = ComputeFoundationPeak10Stats(projected, peakTier, model);

        lb.Group(FoundationDeltaLabel(model));
        lb.Row(TooltipLedger.Tone.Plain,
            PreviewText.L("下～顶", "Low–Peak"),
            PreviewText.L(
                $"气血 +{lowStats.VitalityHp}～+{peakStats.VitalityHp} · 杀伐 +{lowStats.Might}～+{peakStats.Might} · 道法 +{lowStats.Dao}～+{peakStats.Dao}",
                $"HP +{lowStats.VitalityHp}–+{peakStats.VitalityHp} · Might +{lowStats.Might}–+{peakStats.Might} · Dao +{lowStats.Dao}–+{peakStats.Dao}"));
        lb.Row(TooltipLedger.Tone.Plain,
            PreviewText.L("念力/灵力/遁速", "Mind/Mana/Swift"),
            PreviewText.L(
                $"念力 +{lowStats.MindPower}～+{peakStats.MindPower} · 灵力 +{lowStats.Mana:0.##}～+{peakStats.Mana:0.##} · 遁速 +{lowStats.SwiftnessPct:0.##}～+{peakStats.SwiftnessPct:0.##}%",
                $"Mind +{lowStats.MindPower}–+{peakStats.MindPower} · Mana +{lowStats.Mana:0.##}–+{peakStats.Mana:0.##} · Swift +{lowStats.SwiftnessPct:0.##}–+{peakStats.SwiftnessPct:0.##}%"));

        lb.Group(PreviewText.L("道台特性（四档成色）", "Platform Trait (4 Tiers)"));
        foreach (BreakthroughFormTier tier in model.BreakthroughForm.Tiers.OrderBy(t => t.MinScore))
        {
            RealmTrait? t = RealmTraitRules.PlatformTraitFor(projected, tier, model);
            if (t != null)
            {
                lb.Row(TooltipLedger.Tone.Gain, PreviewText.T(tier.Name), PreviewText.T(t.Text));
            }
        }

        int gate2 = CombatLoadoutRules.SpiritGateOf(model, "筑基");
        int gate3 = CombatLoadoutRules.SpiritGateOf(model, "金丹");
        int curMind = player != null ? SpiritSenseRules.ControlCapacityOf(player, model,
            content.CultivationMethods, content.Items, content.Effects, content.Engravings, content.CombatMethods) : 0;
        string gateText = player != null
            ? PreviewText.L($"当前可控念力 {curMind}（第2格 >{gate2} · 第3格 >{gate3}）",
                $"Control Capacity {curMind} (Slot 2 >{gate2} · Slot 3 >{gate3})")
            : PreviewText.L($"第2格 >{gate2} · 第3格 >{gate3}", $"Slot 2 >{gate2} · Slot 3 >{gate3}");
        lb.Row(TooltipLedger.Tone.Muted,
            PreviewText.L("法宝念力门槛", "Artifact Mind Gates"),
            gateText);

        var reach = isSword
            ? Array.Empty<FoundationReachability>()
            : AnalyzeFoundationReachability(afterStrokes, model, isBodyRealm);
        var reachable = reach.Where(r => !r.IsCurrentProjected && r.ReachableIn14).ToList();
        if (reachable.Count > 0)
        {
            lb.Group(PreviewText.L("仍可达其他道台", "Other Reachable Platforms"));
            foreach (var r in reachable)
            {
                string need = FormatNeed(r.MinNeedQi, r.MinNeedBody, r.MinNeedSpirit);
                string cap = r.ReachableIn10
                    ? PreviewText.L("10层内", "≤10")
                    : PreviewText.L("需11~14层", "11–14");
                lb.Row(TooltipLedger.Tone.Plain, PreviewText.T(r.Platform.Name), $"{need} ({cap})");
            }
        }

        string lean = string.Join("→", RealmCoreRules.GoldenLeanOf(projected).Select(x => PreviewText.T(RealmCoreRules.GoldenName(x))));
        string ruleNote = isBodyRealm
            ? PreviewText.L("无根者固定成金刚道台。", "Rootless always forms Vajra.")
            : isSword
                ? PreviewText.L("剑脉单条按剑道印记凝聚对应剑台。", "Sword path resolves into a Sword Platform from sword marks.")
                : PreviewText.L("有灵根者体/神无需前置层数即可选。", "Rooted chars can pick Body/Spirit at 0 layers.");
        lb.Tail(PreviewText.L(
            $"规则：非复合平票取最后所选；结丹顺位：{lean}。",
            $"Rule: non-hybrid ties break by most recent mark; Golden lean: {lean}. ") + ruleNote);

        return lb.Build();
    }

    public static string BuildFoundationStrokeTooltip(
        RealmCoreView view,
        RealmStrokeCard card,
        MethodBookCatalogDefinition books,
        CultivationModelDefinition model)
    {
        var lb = new PreviewText.LedgerBuilder(20);
        DanKind? dan = RealmCoreRules.Dans.FirstOrDefault(d => d.Name == card.Leads);
        if (dan == null)
        {
            SwordHeartKind? heart = SwordRootRules.Hearts.FirstOrDefault(h => h.Name == card.Leads);
            if (heart != null)
            {
                lb.Group(PreviewText.L("结丹推演（剑心）", "Golden Core Projection (Sword Heart)"));
                lb.Row(TooltipLedger.Tone.Gain, PreviewText.L("将成剑心", "Projected Sword Heart"), PreviewText.T(heart.Name));
                foreach (BreakthroughFormTier tier in model.BreakthroughForm.Tiers.OrderBy(t => t.MinScore))
                {
                    RealmTrait? trait = RealmTraitRules.SwordHeartTraitFor(heart, tier.Name);
                    if (trait != null)
                    {
                        lb.Row(TooltipLedger.Tone.Plain, PreviewText.T(tier.Name), PreviewText.T(trait.Text));
                    }
                }
                return lb.Build();
            }
            return string.Empty;
        }

        lb.Group(PreviewText.L("结丹推演（十台灵液）", "Golden Core Projection"));
        lb.Row(TooltipLedger.Tone.Gain, PreviewText.L("将成金丹", "Projected Core"),
            PreviewText.T(dan.Name) + (dan.Halved ? PreviewText.L("（混元特性减半）", " (Traits halved)") : ""));

        foreach (BreakthroughFormTier tier in model.BreakthroughForm.Tiers.OrderBy(t => t.MinScore))
        {
            double mult = dan.Halved ? 0.5 : 1.0;
            double dmg = tier.CoreClassPct * mult;
            RealmTrait? trait = RealmTraitRules.DanTraitFor(dan, tier, model, 1.0);
            string traitStr = trait != null ? PreviewText.T(trait.Text) : "-";
            lb.Row(TooltipLedger.Tone.Plain, PreviewText.T(tier.Name),
                PreviewText.L($"本系伤害 +{dmg:0.#}% · {traitStr}", $"Class Dmg +{dmg:0.#}% · {traitStr}"));
        }

        WorldCharacter core = ComparisonSubject with { Realm = "金丹" };
        double entry = RealmCoreRules.DanGrowth(core, model) * 100;
        double step = RealmCoreRules.DanGrowth(core with { RealmStage = 2 }, model) * 100 - entry;
        double peak = RealmCoreRules.DanGrowth(core with { RealmStage = model.Realm("金丹")!.EffectiveThreshold }, model) * 100;
        int offerSize = RealmCoreRules.FoundationOfferSize;
        int keptSize = RealmCoreRules.FoundationKeptSize;
        lb.Tail(PreviewText.L(
            $"规则：筑基每台最多提供 {offerSize} 类功法，先保留至多 {keptSize} 个已选领先流派（不足则按修习层数补足），其余每台随机抽取。结丹时生效 {entry:0.##}%，每转约增 {step:0.##} 个百分点，至 {peak:0.##}%。",
            $"Rule: Each Foundation stage offers up to {offerSize} classes, keeping up to {keptSize} leaders from prior marks (backfilling by learned layer if fewer) with the remaining slots drawn per stage. Core traits start at {entry:0.##}% and gain about {step:0.##} percentage points per stage up to {peak:0.##}%."));
        return lb.Build();
    }

    public static string BuildGoldenStrokeTooltip(
        RealmCoreView view,
        RealmStrokeCard card,
        CultivationModelDefinition model)
    {
        var lb = new PreviewText.LedgerBuilder(20);
        List<string> after = BuildAfterStrokes(view.Strokes, view.Strokes.Count(s => !string.IsNullOrEmpty(s)), card.Value);
        InfantKind? infant = RealmCoreRules.ResolveInfant(after);
        if (infant == null)
        {
            return string.Empty;
        }

        lb.Group(PreviewText.L("元婴推演（十转灵胎）", "Nascent Soul Projection"));
        lb.Row(TooltipLedger.Tone.Gain, PreviewText.L("将成元婴", "Projected Infant"),
            PreviewText.T(infant.Name) + (infant.TraitsHalved ? PreviewText.L("（多特性各减半）", " (Traits halved)") : ""));

        foreach (BreakthroughFormTier tier in model.BreakthroughForm.Tiers.OrderBy(t => t.MinScore))
        {
            RealmTrait? trait = RealmTraitRules.InfantTraitFor(infant, tier, model, 1.0);
            if (trait != null)
            {
                lb.Row(TooltipLedger.Tone.Plain, PreviewText.T(tier.Name), PreviewText.T(trait.Text));
            }
        }

        lb.Tail(PreviewText.L(
            "规则：已修正原版未减半提示；结婴立即生效50%，元婴十变逐变增至100%。",
            "Rule: Multi-trait values shown above are accurately halved; 50% active at Nascent Soul, scaling to 100% at stage 10."));
        return lb.Build();
    }

    public static string BuildSpiritStrokeTooltip(
        RealmCoreView view,
        RealmStrokeCard card,
        IContentCatalog? content,
        WorldCharacter? player,
        WorldSnapshot? world)
    {
        var lb = new PreviewText.LedgerBuilder(22);
        string? insightId = RealmCoreRules.InsightOf(card.Value);

        lb.Group(PreviewText.L("化神十重权衡", "Spirit Severing Allocation"));
        if (card.Value == "clan")
        {
            int afterClan = view.Strokes.Count(s => s == "clan") + 1;
            double growthPct = (0.5 + 0.5 * Math.Clamp(afterClan / 10.0, 0.0, 1.0)) * 100.0;
            lb.Row(TooltipLedger.Tone.Gain, PreviewText.L("散给族人", "Clan Shelter"),
                PreviewText.L($"荫庇强度 {growthPct:0.#}%（每笔 +5%，非随小境界增长）", $"Shelter power {growthPct:0.#}% (+5%/pick; does NOT auto-scale by stage)"));
            lb.Row(TooltipLedger.Tone.Plain, PreviewText.L("覆盖范围", "Scope"),
                PreviewText.L("荫庇同郡族人及同门；绵延仅限同族（同名取最高，不叠加）",
                    "Shelter covers clan and sectmates in the same county; Lineage is clan-only (highest wins, no stacking)."));
        }
        else if (card.Value == "heir")
        {
            int afterHeir = view.Strokes.Count(s => s == "heir") + 1;
            lb.Row(TooltipLedger.Tone.Gain, PreviewText.L("留给后人", "Heir Legacy"),
                PreviewText.L($"选后累计 {afterHeir} 笔（2/4/6 笔各解锁一档）", $"{afterHeir} picks after choice (breakpoints at 2 / 4 / 6)"));
            lb.Row(TooltipLedger.Tone.Plain, PreviewText.L("2 / 4 / 6 笔", "Tiers 2 / 4 / 6"),
                PreviewText.L("2：死亡或飞升时继承人获1条气运 · 4：子女更易有灵根且先天气运+1条 · 6：继承人修炼+20%，免死1次",
                    "2: heir gains one fortune on death or ascension · 4: children are more likely to have roots and gain one innate fortune · 6: heir gets +20% cultivation and one death save"));
        }
        else if (insightId != null)
        {
            lb.Row(TooltipLedger.Tone.Gain,
                PreviewText.T(RealmCoreRules.InsightName(insightId)),
                InsightEffectText(insightId));
        }

        if (ModConfig.Current.ShowHiddenDetails && content != null && world != null && player != null)
        {
            lb.Group(PreviewText.L("七大悟道解锁条件", "7 Spirit Insights"));
            var qualified = SoulInsightService.Qualified(world, player, content)
                .Select(i => i.Id).ToHashSet(StringComparer.Ordinal);
            foreach (string id in RealmCoreRules.Insights)
            {
                bool has = RealmCoreRules.HasInsight(player, id);
                bool can = qualified.Contains(id);
                string status = has ? PreviewText.L("已悟", "Owned") : (can ? PreviewText.L("已达标", "Ready") : PreviewText.L("未达标", "Locked"));
                lb.Row(has || can ? TooltipLedger.Tone.Gain : TooltipLedger.Tone.Muted,
                    PreviewText.T(RealmCoreRules.InsightName(id)),
                    $"{status} · {InsightConditionText(id)}");
            }
        }

        lb.Tail(PreviewText.L(
            "注意：原版提示称「化神十重逐重长满」有误，实际元神荫庇仅由「散给族人」笔数决定（50%+5%×笔数）。",
            "Note: Vanilla text says Spirit Shelter grows per stage, but actual SoulGrowth scales strictly by 'Clan' picks (50% + 5% × picks)."));
        return lb.Build();
    }

    public static string BuildInfantStrokeTooltip(
        RealmCoreView view,
        RealmStrokeCard card,
        CultivationModelDefinition model,
        WorldCharacter? player,
        WorldSnapshot? world)
    {
        var lb = new PreviewText.LedgerBuilder(18);
        List<string> after = BuildAfterStrokes(view.Strokes, view.Strokes.Count(s => !string.IsNullOrEmpty(s)), card.Value);
        SoulKind? soul = RealmCoreRules.ResolveSoul(after);
        if (soul == null)
        {
            return string.Empty;
        }

        lb.Group(PreviewText.L("化神元神推演", "Primordial Spirit Projection"));
        lb.Row(TooltipLedger.Tone.Gain, PreviewText.L("将成元神", "Projected Soul"),
            PreviewText.T(soul.Name) + (soul.Halved ? PreviewText.L("（双相各减半）", " (Dual aspects halved)") : ""));

        foreach (BreakthroughFormTier tier in model.BreakthroughForm.Tiers.OrderBy(t => t.MinScore))
        {
            RealmTrait? trait = RealmCoreRules.SwordAspects.Contains(soul.Main)
                ? RealmTraitRules.SwordSoulTraitFor(soul, tier.Name)
                : RealmTraitRules.SoulTraitFor(soul, tier, model, 1.0);
            if (trait != null)
            {
                lb.Row(TooltipLedger.Tone.Plain, PreviewText.T(tier.Name), PreviewText.T(trait.Text));
            }
        }

        lb.Tail(PreviewText.L(
            "规则：元神荫庇初始50%，化神期每选1次「散给族人」+5%（10次满100%），不随化神小境界自动增长。",
            "Rule: Spirit Shelter starts at 50% and gains +5% per 'Clan' pick in Spirit Severing (100% at 10), not per sub-stage."));
        return lb.Build();
    }

    public static string BuildBreakthroughPrepNotes(
        WorldSnapshot world,
        WorldCharacter player,
        BreakthroughFormPlan plan,
        RealmDefinition? reached,
        IContentCatalog content)
    {
        var lb = new PreviewText.LedgerBuilder(16);
        CultivationModelDefinition model = content.CultivationModel;
        string reachedId = reached?.Id ?? "";

        lb.Group(PreviewText.L("明示细节 · 突破与成色", "Clear Choices · Prep & Quality"));

        int shift = BreakthroughFormRules.TierShiftOf(player);
        if (shift > 0)
        {
            lb.Row(TooltipLedger.Tone.Gain, PreviewText.L("成色跳档", "Tier Shift"),
                PreviewText.L($"当前 +{shift} 档（根基分 {plan.Score} 实成「{PreviewText.T(plan.Tier.Name)}」）",
                    $"+{shift} tier shift active (score {plan.Score} yields '{PreviewText.T(plan.Tier.Name)}')"));
        }

        if (reachedId == "金丹")
        {
            DanKind? dan = RealmCoreRules.DanOf(player, model, content.MethodBooks);
            if (dan != null && dan.Halved)
            {
                double pct = plan.Tier.CoreClassPct * 0.5;
                lb.Row(TooltipLedger.Tone.Plain, PreviewText.L("混元修正", "Hunyuan Fix"),
                    PreviewText.L($"混元金丹本系招伤实际减半：当前「{PreviewText.T(plan.Tier.Name)}」为 +{pct:0.#}%",
                        $"Hunyuan class damage is halved: '{PreviewText.T(plan.Tier.Name)}' gives +{pct:0.#}%"));
            }
        }
        else if (reachedId == "化神")
        {
            lb.Row(TooltipLedger.Tone.Plain, PreviewText.L("元神成长修正", "Soul Growth Fix"),
                PreviewText.L("实际为化神期每次「散给族人」+5%（50%→100%），非逐重自动涨满",
                    "Actual growth is +5% per 'Clan' pick (50%→100%), not automatic per sub-stage"));
        }

        // Treasure breakpoint check
        var rootDef = model.BreakthroughForm.Root;
        if (rootDef.TreasureSteps.Count > 0 && plan.Treasures > 0)
        {
            int ptsNow = rootDef.TreasurePoints(plan.Treasures);
            int minForSamePts = rootDef.TreasureSteps
                .Where(s => s.Points == ptsNow)
                .Select(s => s.Items)
                .DefaultIfEmpty(0)
                .Min();
            if (plan.Treasures > minForSamePts)
            {
                lb.Row(TooltipLedger.Tone.Loss, PreviewText.L("多余天材地宝", "Wasted Treasures"),
                    PreviewText.L($"摆了 {plan.Treasures} 件与 {minForSamePts} 件同为 +{ptsNow} 分（会多消耗 {plan.Treasures - minForSamePts} 件）",
                        $"{plan.Treasures} items give same +{ptsNow} pts as {minForSamePts} ({plan.Treasures - minForSamePts} wasted!)"));
            }
        }

        // Cross-realm carryover
        int prevForm = rootDef.PreviousForm.GetValueOrDefault(plan.Tier.Name);
        int nextChance = rootDef.NextChance.GetValueOrDefault(plan.Tier.Name);
        if (prevForm != 0 || nextChance != 0)
        {
            lb.Row(nextChance >= 0 ? TooltipLedger.Tone.Gain : TooltipLedger.Tone.Loss,
                PreviewText.L("下境继承", "Next Realm Carryover"),
                PreviewText.L($"下一境根基分 {PreviewText.Signed(prevForm)} · 突破成算 {PreviewText.Signed(nextChance)}%",
                    $"Next realm score {PreviewText.Signed(prevForm)} · chance {PreviewText.Signed(nextChance)}%"));
        }

        // Golden Core -> Nascent Soul failure trap
        if (player.Realm == "金丹")
        {
            lb.Row(TooltipLedger.Tone.Loss, PreviewText.L("结婴失败惩罚", "Core→Soul Trap"),
                PreviewText.L("金丹冲元婴失败最低为重伤（2档），无法靠护阵/护身物降至轻伤",
                    "Failure severity floors at 2 (Severe) here; mitigations cannot lower it to 1"));
        }

        // Exact Karma tribulation lightning aggravation (permille scaling in v1.1.0)
        int karmaPermille = CultivationService.KarmaWeightAheadPermille(player, model);
        if (karmaPermille > 0)
        {
            string pctText = TribulationModelDefinition.FormatPermillePct(karmaPermille);
            bool demon = DemonCultivators.Is(player);
            lb.Row(TooltipLedger.Tone.Loss, PreviewText.L("业力引劫", "Karma Tribulation"),
                PreviewText.L($"当前业力 {player.Karma} → 下次渡劫每道雷 +{pctText}% 伤害" + (demon ? "（魔修业力折减已计入）" : ""),
                    $"Current Karma {player.Karma} -> +{pctText}% lightning damage per bolt" + (demon ? " (demonic reduction applied)" : "")));
        }

        return lb.Build();
    }

    public static BreakthroughPreview AppendMissingChanceLines(
        WorldSnapshot world,
        IContentCatalog content,
        bool forced,
        string? personId,
        BreakthroughPreview preview)
    {
        CultivationModelDefinition model = content.CultivationModel;
        WorldCharacter? player = personId == null ? world.PlayerCharacter : world.PersonById(personId);
        if (player == null)
        {
            return preview;
        }

        var lines = preview.Lines.ToList();
        var existingLabels = new HashSet<string>(lines.Select(l => l.Label), StringComparer.Ordinal);

        int coreForm = BreakthroughAdapter.CoreFormModifierOf(player, model);
        if (coreForm != 0 && !existingLabels.Contains("前境成色"))
        {
            lines.Add(new BreakthroughLine("前境成色", coreForm, PreviewText.L("上境突破成色影响", "Previous realm form tier"), Met: true));
        }

        int fortune = BreakthroughAdapter.FortuneModifierOf(player, content.Items);
        if (fortune != 0 && !existingLabels.Contains("气运与法宝"))
        {
            lines.Add(new BreakthroughLine("气运与法宝", fortune, PreviewText.L("气运及护道法宝加成", "Fortunes & protective artifacts"), Met: true));
        }

        int diff = PlayerDifficulty.For(player.PersonId).BreakthroughBonus;
        if (diff != 0 && !existingLabels.Contains("难度"))
        {
            lines.Add(new BreakthroughLine("难度", diff, PreviewText.L("当前世界难度修正", "World difficulty modifier"), Met: true));
        }

        int soul = SoulModifierOf(world, player, model);
        if (soul != 0 && !existingLabels.Contains("元神荫庇"))
        {
            lines.Add(new BreakthroughLine("元神荫庇", soul, PreviewText.L("同郡元神荫庇加成", "Local Spirit Shelter bonus"), Met: true));
        }

        if (lines.Count == preview.Lines.Count)
        {
            return preview;
        }
        return preview with { Lines = lines };
    }

    private static int SoulModifierOf(WorldSnapshot world, WorldCharacter player, CultivationModelDefinition model)
    {
        return SoulBoons.ShelterChance(player);
    }

    private static List<string> BuildAfterStrokes(IReadOnlyList<string> current, int slot, string pickValue)
    {
        var list = current.ToList();
        while (list.Count <= slot) list.Add(string.Empty);
        list[slot] = pickValue;
        return list.Where(s => !string.IsNullOrEmpty(s)).ToList();
    }

    private static string FormatSplit(PlatformKind p)
    {
        var parts = p.Split.Select(s =>
        {
            int pct = (int)Math.Round(s.Weight * 100.0);
            string grp = s.Group switch
            {
                ShareGroup.Body => PreviewText.L("体", "Body"),
                ShareGroup.Spirit => PreviewText.L("神", "Spirit"),
                ShareGroup.Vitality => PreviewText.L("气血", "Vitality"),
                ShareGroup.Attack => PreviewText.L("杀伐", "Attack"),
                ShareGroup.Swiftness => PreviewText.L("遁速", "Swiftness"),
                _ => PreviewText.L("全", "All")
            };
            return $"{pct}%{grp}";
        });
        return string.Join("+", parts);
    }

    private static string PlatformUnlockText(string id) => id switch
    {
        "sanyuan" => PreviewText.L("气/体/神各≥30% 或 各≥4笔", "Each ≥30% OR each ≥4 marks"),
        "longhu" => PreviewText.L("气≥40% 且 体≥40%", "Qi ≥40% & Body ≥40%"),
        "zifu" => PreviewText.L("气≥40% 且 神≥40%", "Qi ≥40% & Spirit ≥40%"),
        "xingshen" => PreviewText.L("体≥40% 且 神≥40%", "Body ≥40% & Spirit ≥40%"),
        "jingang" => PreviewText.L("体最多（无根固定）", "Body plurality (or Rootless)"),
        "mingshen" => PreviewText.L("神最多", "Spirit plurality"),
        _ => PreviewText.L("气最多 / 默认", "Qi plurality / Default")
    };

    private static string FormatNeed(int q, int b, int s)
    {
        var parts = new List<string>(3);
        if (q > 0) parts.Add($"+{q}{PreviewText.L("气", "Q")}");
        if (b > 0) parts.Add($"+{b}{PreviewText.L("体", "B")}");
        if (s > 0) parts.Add($"+{s}{PreviewText.L("神", "S")}");
        return parts.Count > 0 ? string.Join(" ", parts) : PreviewText.L("已达", "Met");
    }

    private static string InsightEffectText(string id) => id switch
    {
        "death" => PreviewText.L("气血归零时不倒下，3息内不会被击倒，每场1次", "Survive 0 HP for 3s once per battle"),
        "kin" => PreviewText.L("同队每有1名道侣、子女或徒弟，伤害+10%", "+10% damage per spouse/child/disciple in party"),
        "karma" => PreviewText.L("受到攻击时，攻击者受到30%反击", "Reflect 30% damage to attackers"),
        "wither" => PreviewText.L("寿元越少修炼越快，寿元剩10%时+100%", "Faster cultivation as lifespan drops (up to +100% at 10%)"),
        "craft" => PreviewText.L("技艺达最高品时，亲手制作的物品品质+1档", "+1 quality tier when crafting at max art tier"),
        "bond" => PreviewText.L("结契满100年的灵兽，伤害+30%", "+30% damage for beasts bonded ≥100 years"),
        "foes" => PreviewText.L("敌方超过1人时，每多1人伤害+10%", "+10% damage per enemy beyond the first"),
        _ => id
    };

    private static string InsightConditionText(string id) => id switch
    {
        "death" => PreviewText.L("≥3名至亲故去", "≥3 close kin deceased"),
        "kin" => PreviewText.L("在世至亲关系网 ≥10人", "≥10 living close circle"),
        "karma" => PreviewText.L("既曾报恩又曾复仇", "Both repaid grave favor & took revenge"),
        "wither" => PreviewText.L("年岁达寿元一半以上", "Age ≥ 50% of lifespan"),
        "craft" => PreviewText.L("炼器或阵法达最高品", "Forge or Array mastered"),
        "bond" => PreviewText.L("结契灵兽满100年", "Bonded beast ≥100 years"),
        "foes" => PreviewText.L("在世仇敌 ≥10人", "≥10 living foes"),
        _ => id
    };
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Xgame.Application.Cognition;
using Xgame.Application.Combat;
using Xgame.Application.Contracts;
using Xgame.Application.Cultivation;
using Xgame.Application.Items;
using Xgame.Domain.Cognition;
using Xgame.Domain.Content;
using Xgame.Domain.Cultivation;
using Xgame.Domain.World;
using Xgame.GodotPresentation.Ui;

namespace ClearChoices;

public static class BuildAndGearPreviewer
{
    public static IReadOnlyList<string> BuildInnateNotes(FortuneTraitDefinition trait)
    {
        var notes = new List<string>();
        if (trait.TribulationTierShift > 0)
        {
            notes.Add(PreviewText.L(
                $"· 明示机制：突破成色判定直接 +{trait.TribulationTierShift} 档（例如 9 分即可达「顶」档）。",
                $"· Mechanics: Breakthrough form tier +{trait.TribulationTierShift} (e.g. score 9 reaches Peak)."));
        }

        foreach (FortuneEffectDefinition eff in trait.Effects)
        {
            if (eff.Target.Contains("lifespan", StringComparison.OrdinalIgnoreCase) && eff.Amount > 0)
            {
                notes.Add(PreviewText.L(
                    $"· 明示机制：直接加固定寿元 +{eff.Amount:0.#} 年（不随大境界成色百分比放大）。",
                    $"· Mechanics: Flat +{eff.Amount:0.#}y lifespan (does not scale with realm form %)."));
            }
            else if (eff.Target.StartsWith("aptitude:", StringComparison.OrdinalIgnoreCase) && eff.Amount > 0)
            {
                notes.Add(PreviewText.L(
                    "· 明示机制：各项技艺资质上限为 100，溢出部分不再生效。",
                    "· Mechanics: Craft aptitudes cap at 100; excess above 100 has no effect."));
            }
            else if (eff.Target == "body_cultivation_pct" || eff.Target == "mind_cultivation_pct")
            {
                string track = eff.Target == "body_cultivation_pct"
                    ? PreviewText.L("炼体", "Body")
                    : PreviewText.L("炼神", "Spirit");
                notes.Add(PreviewText.L(
                    $"· 明示机制：{track}效率加成按加法汇总后乘算至闭关/研读收益。",
                    $"· Mechanics: {track} speed % sums additively and multiplies training yield."));
            }
        }

        return notes.Distinct(StringComparer.Ordinal).ToList();
    }

    public static string BuildAcquiredAffixNotes(
        AffixEntry entry,
        AffixTableDefinition table,
        WorldCharacter? player,
        ItemCatalogDefinition? items,
        bool previewFortunePick = true)
    {
        var lines = new List<string>();
        double gearScale = AffixStackRules.GearScaleOf(entry, table);
        bool minNonStack = entry.LowerIsBetter && !string.Equals(entry.Stacking, "count", StringComparison.Ordinal);

        if (minNonStack)
        {
            lines.Add(PreviewText.L(
                "· 叠加规则：取最小值（Min），多件同名词条/气运不叠加，只生效最高阶那一条。",
                "· Stacking: Min() rule — duplicate copies do NOT stack; only the best copy applies."));
        }
        else if (string.Equals(entry.Stacking, "count", StringComparison.Ordinal))
        {
            lines.Add(PreviewText.L(
                "· 叠加规则：计数叠层（count），同类多条会同时累加触发次数与强度。",
                "· Stacking: Counted — multiple copies increase both trigger count and total strength."));
        }
        else
        {
            lines.Add(PreviewText.L(
                $"· 叠加规则：数值直接相加（sum）；穿戴装备上按 {gearScale:0.##}× 缩放，后天气运为 1.0×。",
                $"· Stacking: Additive sum; equipment scales by {gearScale:0.##}× vs 1.0× on acquired fortunes."));
        }

        if (player != null)
        {
            var held = AffixStackRules.Of(player, table, items)
                .FirstOrDefault(h => string.Equals(h.Entry.Id, entry.Id, StringComparison.Ordinal));
            if (held != null)
            {
                double cur = held.Factor;
                if (previewFortunePick)
                {
                    double next = AffixStackRules.CombinedFactor(entry, held.Sources.Select(s => s.Factor).Append(1.0));
                    lines.Add(PreviewText.L(
                        $"· 当前持有：{held.Copies} 条（合计倍率 {cur:0.##}×）→ 选此项后：{held.Copies + 1} 条（{next:0.##}×）",
                        $"· Currently held: {held.Copies} copy/copies ({cur:0.##}×) → after pick: {held.Copies + 1} ({next:0.##}×)"));
                }
                else
                {
                    lines.Add(PreviewText.L($"· 当前生效：{held.Copies} 条（合计倍率 {cur:0.##}×）",
                        $"· Currently active: {held.Copies} ({cur:0.##}× combined)"));
                }
            }
        }

        return string.Join("\n", lines);
    }

    public static string BuildRootChipTooltip(
        SpiritualRootDefinition? root,
        WorldCharacter person,
        bool known)
    {
        if (!known || root == null)
        {
            return string.Empty;
        }
        int count = CultivationDemand.RootCountOf(person);
        double mult = CultivationDemand.MultiplierFor(count);
        var lb = new PreviewText.LedgerBuilder(10);
        lb.Group(PreviewText.T(root.Name));
        lb.Row(TooltipLedger.Tone.Plain,
            PreviewText.L("当前灵根数", "Current Roots"),
            PreviewText.L($"{count} 条（修炼所需修为 {mult:0.#}×）", $"{count} roots ({mult:0.#}× Qi demand)"));
        lb.Row(TooltipLedger.Tone.Muted,
            PreviewText.L("增根代价", "Per Extra Root"),
            PreviewText.L("每多 1 条灵根，各阶修炼需求永久 +0.5×（金丹以上须五灵根齐备）。",
                "Each extra root permanently adds +0.5× Qi demand (5 roots required above Golden Core)."));
        return lb.Build();
    }

    public static string BuildSpiritRootGrantWarning(ItemDefinition def, IContentCatalog content, WorldCharacter? player)
    {
        if (def.Use?.EffectIds == null || def.Use.EffectIds.Count == 0)
        {
            return string.Empty;
        }
        bool grantsRoot = def.Use.EffectIds
            .Select(content.Effects.Find)
            .Any(e => e != null && string.Equals(e.Kind, "spirit_root_grant", StringComparison.OrdinalIgnoreCase));
        if (!grantsRoot)
        {
            return string.Empty;
        }

        if (player != null)
        {
            int cur = CultivationDemand.RootCountOf(player);
            double curMult = CultivationDemand.MultiplierFor(cur);
            double nextMult = CultivationDemand.MultiplierFor(cur + 1);
            return PreviewText.L(
                $"[不可逆提示] 增加灵根会永久提高修炼所需修为：当前 {cur} 根（{curMult:0.#}×）→ {cur + 1} 根（{nextMult:0.#}×）。",
                $"[Irreversible] Adding a root permanently raises Qi demand: {cur} roots ({curMult:0.#}×) → {cur + 1} ({nextMult:0.#}×).");
        }

        return PreviewText.L(
            "[不可逆提示] 每增加 1 条灵根，所有小境界修炼所需修为永久 +0.5×。",
            "[Irreversible] Each added spiritual root permanently adds +0.5× Qi demand per stage.");
    }

    public static string BuildMindPowerExtra(WorldCharacter person, IContentCatalog content)
    {
        int g2 = CombatLoadoutRules.SpiritGateOf(content.CultivationModel, "筑基");
        int g3 = CombatLoadoutRules.SpiritGateOf(content.CultivationModel, "金丹");
        int sp = SpiritSenseRules.ControlCapacityOf(
            person,
            content.CultivationModel,
            content.CultivationMethods,
            content.Items,
            content.Effects,
            content.Engravings,
            content.CombatMethods);
        string s2 = sp > g2 ? PreviewText.L("已开", "Open") : PreviewText.L($"差 {g2 - sp + 1}", $"need +{g2 - sp + 1}");
        string s3 = sp > g3 ? PreviewText.L("已开", "Open") : PreviewText.L($"差 {g3 - sp + 1}", $"need +{g3 - sp + 1}");
        return PreviewText.L(
            $"法宝可控念力门槛：第2格 >{g2}（{s2}）｜第3格 >{g3}（{s3}）\n领域相争：念力高者压制。",
            $"Artifact Control Capacity: Slot 2 >{g2} ({s2}) | Slot 3 >{g3} ({s3})\nDomain clash: higher Mind Power wins.") + TalismanRecastExtra(content.CombatModel);
    }

    internal static string TalismanRecastExtra(CombatModelDefinition combat)
    {
        if (combat.TalismanRecast is not { MindByTier: { Count: > 0 } tiers } recast) return "";
        string costs = string.Join(" / ", tiers);
        return PreviewText.L($"\n符箓连催念力消耗（按品阶）：{costs}（间隔 {recast.GapSeconds:0.##} 秒）",
            $"\nTalisman recast Mind cost by tier: {costs} ({recast.GapSeconds:0.##}s gap)");
    }

    public static string BuildStatusResistExtra(double resistValue)
    {
        double durPct = 100.0 / (100.0 + Math.Max(0.0, resistValue)) * 100.0;
        return PreviewText.L(
            $"实际受控时长比例：{durPct:0.#}%（100/(100+抗性)）；仅作用于定身/迟缓/目盲/减速等控制。",
            $"Control duration multiplier: {durPct:0.#}% (100/(100+R)); applies to Stun/Sluggish/Blind/slow Pace only.");
    }

    public static string BuildSwiftnessExtra(CombatModelDefinition combat)
    {
        return CombatPreviewer.BeastEvasionText(combat) + PreviewText.L(
            "；遁速亦提升战中撤离速度。", "; Swiftness also speeds fleeing.");
    }

    public static string BuildItemDeepDetails(
        IContentCatalog content,
        WorldSnapshot? world,
        ItemDefinition def,
        ItemStack stack,
        bool shopGood)
    {
        var lines = new List<string>();
        WorldCharacter? player = world?.PlayerCharacter;

        foreach (string id in stack.Affixes.Select(a => a.Id).Distinct(StringComparer.Ordinal))
        {
            AffixEntry? entry = content.Affixes.EntryById(id);
            if (entry != null)
            {
                lines.Add(PreviewText.T(entry.Name) + "\n" + BuildAcquiredAffixNotes(entry, content.Affixes, player, content.Items, previewFortunePick: false));
            }
        }

        if (def.Equipment != null && content.CombatModel.Gear is { UntieredStats: { Count: > 0 } stats } gear)
        {
            string names = string.Join(PreviewText.L("、", ", "), stats.Select(stat => stat switch
            {
                "crit" => PreviewText.L("暴击", "Crit"),
                "lifesteal" => PreviewText.L("吸血", "Lifesteal"),
                "status_resist" => PreviewText.L("状态抗性", "Status Resist"),
                _ => PreviewText.T(stat)
            }));
            lines.Add(PreviewText.L($"· {names}词条自1品起不随品阶增长；基础倍率 ×{gear.UntieredScale:0.##}。",
                $"· {names} lines do not scale with tier from Tier 1 onward (base multiplier ×{gear.UntieredScale:0.##})."));
        }

        if (ArtifactRules.IsArtifact(def))
        {
            if (ArtifactRules.InSea(stack, content.Items))
            {
                lines.Add(PreviewText.L(
                    "· 温养法宝特性：放于行囊中即可持续生效，无需占用穿戴栏位。",
                    "· Origin Treasure: remains active passively from your bag without occupying an equip slot."));
            }
            if (player != null)
            {
                int ceil = NatalArtifactRules.TierCeilingFor(player, content.CultivationModel);
                if (NatalArtifactRules.IsNatal(stack))
                {
                    lines.Add(PreviewText.L(
                        $"· 本命法宝：当前境界温养上限 {ceil} 品；不投奇物而升品成功时，最低档品质不变，更高品质降一档。",
                        $"· Natal Artifact: nurture ceiling Tier {ceil}. On a successful tier-up without a Wonder, quality 1 stays unchanged; higher quality drops one step."));
                }
            }
        }

        if (!shopGood && ItemInstanceAppraisal.IsVeiled(stack))
        {
            lines.Add(PreviewText.L(
                "· 未鉴定物品：直接售往商肆价格折半（-50%）。",
                "· Unappraised: sells to shops for -50% value until appraised."));
        }

        if (player != null && PillPoolRules.Pools(def, content.Effects, content.CultivationModel))
        {
            var model = content.CultivationModel;
            int cap = PillToxinRules.ThresholdOf(player, model);
            int room = PillPoolRules.RoomOf(player, model);
            int severe = PillToxinRules.StageFloor(player, model, ToxinStage.Grave);
            int dissolve = model.InjuryModel.ToxinDissolvePerDay;
            int cultivating = CultivatingDissolve(model.InjuryModel);
            lines.Add(PreviewText.L(
                $"· 药力池余量：{room} / {cap}（重度减益线 {severe}；常日化 {dissolve}/日，修炼时 {cultivating}/日）",
                $"· Pill Pool room: {room} / {cap} (severe threshold {severe}; dissolves {dissolve}/day normally, {cultivating}/day while cultivating)"));
        }

        return string.Join("\n", lines.Where(l => !string.IsNullOrEmpty(l)));
    }

    public static string BuildItemPrefixWarning(
        IContentCatalog content,
        WorldSnapshot? world,
        ItemDefinition def,
        ItemStack stack,
        bool shopGood)
    {
        var warns = new List<string>();
        string rootWarn = BuildSpiritRootGrantWarning(def, content, world?.PlayerCharacter);
        if (!string.IsNullOrEmpty(rootWarn))
        {
            warns.Add(rootWarn);
        }
        if (!shopGood && ItemInstanceAppraisal.IsVeiled(stack))
        {
            warns.Add(PreviewText.L("[未鉴定] 售往商肆仅得半价（-50%）。", "[Unappraised] Sells for -50% at shops."));
        }
        return string.Join("\n", warns);
    }

    public static (string ToxinTip, string PendingTip, string RoomTip) BuildPillPoolTooltips(
        WorldCharacter player,
        CultivationModelDefinition model)
    {
        int cap = PillToxinRules.ThresholdOf(player, model);
        int severe = PillToxinRules.StageFloor(player, model, ToxinStage.Grave);
        int fatal = PillToxinRules.StageFloor(player, model, ToxinStage.Fatal);
        int decay = PillToxinRules.BodyDecayOf(player, model);
        InjuryModelDefinition injury = model.InjuryModel;
        int dissolve = injury.ToxinDissolvePerDay;
        int pending = PillPoolRules.PendingOf(player);
        int room = PillPoolRules.RoomOf(player, model);

        string toxinTip = PreviewText.L(
            $"当前丹毒上限 {cap}；≥{severe} 重度减益，≥{fatal} 毒发危伤。每月自然消退 {decay}。\n",
            $"Current toxin cap {cap}; severe at ≥{severe}, critical injury at ≥{fatal}. Natural monthly decay: {decay}.\n") + ToxinRuleText(injury);

        string pendingTip = PreviewText.L(
            $"待化药力：{pending} 点\n常日化药：{dissolve}/日｜修炼化药：{CultivatingDissolve(injury)}/日",
            $"Pending pill pool: {pending} pts\nDissolve rate: {dissolve}/day normally | {CultivatingDissolve(injury)}/day while cultivating");

        string roomTip = PreviewText.L(
            $"已占用（丹毒＋待化）：{PillPoolRules.UsedOf(player)} / {cap}\n剩余可服上限：{room} 点",
            $"Used (Toxin + Pending): {PillPoolRules.UsedOf(player)} / {cap}\nRemaining safe capacity: {room} pts");

        return (toxinTip, pendingTip, roomTip);
    }

    private static int CultivatingDissolve(InjuryModelDefinition injury) =>
        injury.ToxinDissolvePerDay * Math.Max(100, injury.ToxinDissolveCultivatingPct) / 100;

    internal static string ToxinRuleText(InjuryModelDefinition injury)
    {
        int severe = injury.ToxinStageSpec(ToxinStage.Grave).AtThresholdPct;
        int critical = injury.ToxinStageSpec(ToxinStage.Fatal).AtThresholdPct;
        return PreviewText.L(
            $"上限 {injury.ToxinThresholdBase}+{injury.ToxinThresholdPerBodyLayer}×炼体已修层；达上限 {severe}% 重度减益，{critical}% 毒发危伤；每月自然消退 {injury.ToxinBodyDecayOf(0)}+{injury.ToxinDecayPerSpiritRealm}×炼神圆满境。",
            $"Cap: {injury.ToxinThresholdBase}+{injury.ToxinThresholdPerBodyLayer}×Body layers; severe penalty at {severe}% of cap, critical injury at {critical}%; natural monthly decay: {injury.ToxinBodyDecayOf(0)}+{injury.ToxinDecayPerSpiritRealm}×completed Spirit realms.");
    }
}

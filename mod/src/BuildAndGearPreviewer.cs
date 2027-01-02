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
    public static IReadOnlyList<string> BuildInnateNotes(FortuneTraitDefinition trait, CultivationModelDefinition model)
    {
        var notes = new List<string>();
        int shift = (int)Math.Round(trait.Effects.Where(e => e.Target == CharacterFortunePoolValidator.BreakthroughFormTierShift).Sum(e => e.Amount));
        BreakthroughFormTier? sample = model.BreakthroughForm.Tiers.OrderBy(t => t.MinScore).FirstOrDefault(t => t.MinScore > 0);
        if (shift > 0 && sample != null)
        {
            string reached = PreviewText.T(BreakthroughFormRules.Shifted(model.BreakthroughForm, sample, shift).Name);
            notes.Add(PreviewText.L(
                $"· 明示机制：突破成色 +{shift} 档（例如根基分 {sample.MinScore} 分即为「{reached}」）。",
                $"· Mechanics: breakthrough quality +{shift} tier (e.g. score {sample.MinScore} counts as '{reached}')."));
        }

        if (trait.Effects.Any(e => e.Target.StartsWith("aptitude:", StringComparison.OrdinalIgnoreCase) && e.Amount > 0))
        {
            notes.Add(PreviewText.L(
                "· 明示机制：各项技艺资质上限为 100，溢出部分不再生效。",
                "· Mechanics: Craft aptitudes cap at 100; excess above 100 has no effect."));
        }

        return notes;
    }

    // Factors are percentages of the affix's standard value: gear usually gives about half, a Fortune its own set value.
    public static string BuildAcquiredAffixNotes(
        AffixEntry entry,
        AffixTableDefinition table,
        WorldCharacter? player,
        ItemCatalogDefinition? items,
        bool previewFortunePick = true)
    {
        // Fortunes without a combat effect never appear on gear, so nothing can stack with them.
        if (!entry.CombatIds.Any())
        {
            return "";
        }
        var held = player == null ? null : AffixStackRules.Of(player, table, items)
            .FirstOrDefault(h => string.Equals(h.Entry.Id, entry.Id, StringComparison.Ordinal));
        string Value(double factor) => PreviewText.T(AffixTableDefinition.ValueText(entry, factor));

        if (!previewFortunePick)
        {
            return held == null ? "" : PreviewText.L(
                $"· 身上现有：{held.Copies} 条，合计 {Value(held.Factor)}",
                $"· On you now: {held.Copies}, {Value(held.Factor)} combined");
        }

        string rule = entry.LowerIsBetter && entry.Stacking != "count"
            ? PreviewText.L("· 与装备同名词条：只取最好的一份", "· With the same affix on gear: only the best copy counts")
            : entry.Stacking == "count"
                ? PreviewText.L("· 与装备同名词条：次数各算", "· With the same affix on gear: each copy has its own uses")
                : PreviewText.L("· 与装备同名词条：数值相加", "· With the same affix on gear: values add up");
        if (held == null)
        {
            return rule;
        }
        double next = AffixStackRules.CombinedFactor(entry, held.Sources.Select(s => s.Factor).Append(entry.AcquiredFactor));
        return rule + "\n" + PreviewText.L(
            $"· 身上已有 {held.Copies} 条，选后合计：{Value(held.Factor)} → {Value(next)}",
            $"· You have {held.Copies} now. Combined after this pick: {Value(held.Factor)} → {Value(next)}");
    }

    // Says nothing when the piece can simply be worn, except that your own work skips a rule it would otherwise break.
    internal static (TooltipLedger.Tone Tone, string Text)? OvertierNote(WorldCharacter player, ItemStack stack, IContentCatalog content)
    {
        int gap = OvertierGearRules.GapOf(player, stack, content.Items, content.CultivationModel);
        if (gap <= 0)
        {
            return null;
        }
        OvertierVerdict Verdict(ItemStack piece) => OvertierGearRules.VerdictOf(player, piece, content.Items, content.CultivationModel);
        switch (Verdict(stack))
        {
            case OvertierVerdict.Free:
                return stack.MadeBy(player.PersonId) && Verdict(stack with { Provenance = null, RefinedById = "" }) != OvertierVerdict.Free
                    ? (TooltipLedger.Tone.Gain, PreviewText.L($"高出你 {gap} 个境界，但亲手所制，可直接穿戴", $"{gap} {(gap == 1 ? "realm" : "realms")} above you, but your own work can be worn at once"))
                    : null;
            case OvertierVerdict.NeedsRefining:
                return (TooltipLedger.Tone.Plain, PreviewText.L($"高出你 {gap} 个境界，须先炼化禁制 {OvertierGearRules.RefineDays} 日", $"{gap} realm above you: refine its seal for {OvertierGearRules.RefineDays} days first"));
            case OvertierVerdict.ArraysShort:
                int need = NatalArtifactRules.EffectiveTier(stack, content.Items.Find(stack.ItemId));
                return (TooltipLedger.Tone.Loss, PreviewText.L($"高出你 {gap} 个境界，阵法须达 {need} 品方可炼化禁制（现 {player.TierOf("阵法")} 品）", $"{gap} realm above you: refining its seal needs Arrays tier {need} (yours is {player.TierOf("阵法")})"));
            default:
                return (TooltipLedger.Tone.Loss, PreviewText.L($"高出你 {gap} 个境界，现在炼化不开，穿不上", $"{gap} realms above you: its seal can't be refined yet, so you can't wear it"));
        }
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
            PreviewText.L("每多 1 条灵根，各阶修炼需求永久 +0.5×",
                "Each extra root permanently adds +0.5× Qi demand"));
        if (!CultivationGain.OnlyBySword(person))
        {
            lb.Row(TooltipLedger.Tone.Muted,
                PreviewText.L("五行齐备", "All Five"),
                PreviewText.L("化神突破炼虚时才须五灵根齐备", "Needed only to break through from Soul Formation to Void Refining"));
        }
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
            string held = entry == null ? "" : BuildAcquiredAffixNotes(entry, content.Affixes, player, content.Items, previewFortunePick: false);
            if (held.Length > 0)
            {
                lines.Add(PreviewText.T(entry!.Name) + "\n" + held);
            }
        }

        if (def.Equipment != null && player != null && !ItemInstanceAppraisal.IsVeiled(stack)
            && !(stack.EntryId.Length > 0 && player.Worn.Any(w => w.Item.EntryId == stack.EntryId))
            && OvertierNote(player, stack, content) is { } wear)
        {
            lines.Add(PreviewText.L("· 穿戴：", "· Wearing: ") + wear.Text);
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
            if (GameCompat.UntieredTierScale(gear) is { Count: > 0 } tierScale)
            {
                string steps = string.Join(" / ", tierScale.Select(scale => scale.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)));
                lines.Add(PreviewText.L($"· {names}词条随品阶小幅增长：1–{tierScale.Count} 品基础倍率 ×{steps}。",
                    $"· {names} lines grow slightly with tier: base multiplier ×{steps} at Tiers 1–{tierScale.Count}."));
            }
            else
            {
                lines.Add(PreviewText.L($"· {names}词条自1品起不随品阶增长；基础倍率 ×{gear.UntieredScale:0.##}。",
                    $"· {names} lines do not scale with tier from Tier 1 onward (base multiplier ×{gear.UntieredScale:0.##})."));
            }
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

        if (PuppetCombatRules.IsCore(def.Id, content.CombatModel))
        {
            var combat = content.CombatModel;
            string kitNote = player != null
                ? PreviewText.L($"；当前可携战傀上限 {PuppetCombatRules.KitLimit(player)} 具", $"; current kit cap {PuppetCombatRules.KitLimit(player)}")
                : "";
            lines.Add(PreviewText.L(
                $"· 战傀核折算：入战杀伐/道法 ×{combat.PuppetDamageScale:0.##}、气血 ×{combat.PuppetVitalityScale:0.##}、击退 ×{combat.PuppetPushScale:0.##}；境界受傀儡核品阶与自身境界双重封顶{kitNote}。",
                $"· Puppet Core Scaling: combat Attack/Dao ×{combat.PuppetDamageScale:0.##}, HP ×{combat.PuppetVitalityScale:0.##}, Knockback ×{combat.PuppetPushScale:0.##}; realm capped by both core tier and owner realm{kitNote}."));
        }

        if (def.Deployable is { DeploymentKind: "array" } deployable)
        {
            ArrayModeDefinition? mode = content.ArrayModel.ModeOf(deployable.FacilityTags.FirstOrDefault() ?? "");
            if (mode != null && mode.BattleAllyEffects.Concat(mode.BattleFoeEffects)
                .Select(content.Effects.Find)
                .Any(e => e != null && string.Equals(e.Kind, "combat_leech", StringComparison.Ordinal)))
            {
                lines.Add(PreviewText.L(
                    "· 阵法特例：打中回血（吸血）效果不吃阵盘品质与布阵者品阶倍率，仅按境界与阵盘品阶系数结算。",
                    "· Array Exception: on-hit leech ignores plate quality and deployer tier factor, scaling only by realm/tier factor."));
            }
            if (mode != null && mode.WardAllyEffects.Count > 0)
            {
                string buffs = string.Join("，", mode.WardAllyEffects
                    .Select(content.Effects.Find)
                    .OfType<EffectDefinition>()
                    .Select(e => PreviewText.T(EffectTexts.Describe(e, content.Effects, Guixu.Stage.Contracts.EffectMight.One))));
                if (!string.IsNullOrEmpty(buffs))
                {
                    int falloff = content.ArrayModel.Battle?.RealmFalloffPct ?? 30;
                    lines.Add(PreviewText.L(
                        $"· 护山阵守方加成（仅攻防战生效，不用于洞府日常）：{buffs}（随阵盘品质、余存灵石及超出阵品的境界每境 -{falloff}% 折算）。",
                        $"· Mountain Siege Defender Buffs (sieges only, not cave duels): {buffs} (scaled by plate quality, remaining stones, and -{falloff}% per realm above ward grade)."));
                }
            }
        }

        if (world != null && def.Knowledge?.CombatMethodId is { Length: > 0 } moveId
            && content.CombatMethods.FirstOrDefault(m => m.Id == moveId) is { } move)
        {
            lines.AddRange(MoveBookNotes(world, content, move, shopGood));
        }

        if (def.Knowledge?.MethodId is { Length: > 0 } methodId
            && content.CultivationMethods.Find(methodId) is { Trade: { } trade } method)
        {
            // The tooltip already lists yield, field and toll; only the player's running count is missing there.
            int practised = player != null ? PracticeTradeRules.DaysOf(player, method.Id) : 0;
            lines.Add(PreviewText.L(
                $"· 功法取舍：已累计正修 {practised} 日。仅主动闭关正修计入，旁带与双修不触发代价，出关不重置。",
                $"· Method Trade-off: {practised} seclusion days so far. Only active seclusion counts; incidental and dual practice cost nothing, and leaving doesn't reset it."));
        }

        // effects.json rawBeastCorePct(ByTier) is baked into the core's cultivation_progress amount at authoring
        // time (1.1.1: tier 5 50%→100% doubled 化神妖丹 3000→6000), so the shown amount already includes it.
        if (string.Equals(def.Subcategory, EffectCatalogDefinition.RawBeastCoreSubcategory, StringComparison.Ordinal)
            && (def.Use?.EffectIds ?? Array.Empty<string>()).Select(content.Effects.Find)
                .Any(e => e != null && string.Equals(e.Kind, "cultivation_progress", StringComparison.Ordinal)))
        {
            int pct = content.Effects.RawBeastCorePctFor(def.Tier);
            lines.Add(PreviewText.L(
                $"· 妖丹生吞折算：直接服用的修为按同价丹药的 {pct}% 计（已计入上方修为数值）。",
                $"· Raw Beast Core Rate: Consuming raw yields {pct}% of an equal-value pill's cultivation (already reflected in the amount above)."));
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
            int deep = PillToxinRules.StageFloor(player, model, ToxinStage.Deep);
            int dissolve = model.InjuryModel.ToxinDissolvePerDay;
            int cultivating = CultivatingDissolve(model.InjuryModel);
            lines.Add(PreviewText.L(
                $"· 药力池余量：{room} / {cap}（渐深线 {deep}；常日化 {dissolve}/日，修炼时 {cultivating}/日）",
                $"· Pill Pool room: {room} / {cap} (deep threshold {deep}; dissolves {dissolve}/day normally, {cultivating}/day while cultivating)"));
        }

        return string.Join("\n", lines.Where(l => !string.IsNullOrEmpty(l)));
    }

    // The tooltip itself covers whether the move is known, its realm gate and what it does.
    private static IEnumerable<string> MoveBookNotes(WorldSnapshot world, IContentCatalog content, CombatMethodDefinition move, bool shopGood)
    {
        WorldCharacter player = world.PlayerCharacter;
        if (ArtLearning.CanUse(player, move.Id))
        {
            yield break;
        }
        int read = player.MethodsOrEmpty.BookReadingDays?.GetValueOrDefault(move.Id + "|0") ?? 0;
        if (read > 0)
        {
            // Counted in units of study, not days: insight and libraries speed it up.
            int total = BookRetreatService.StudyReadingDays(ArtLearning.StudyDays(move));
            int pct = Math.Clamp(read * 100 / Math.Max(1, total), 1, 99);
            yield return PreviewText.L(
                $"· 参悟进度：约 {pct}%，再读从此处续上。",
                $"· Study progress: about {pct}%; studying resumes from there.");
        }
        if (shopGood)
        {
            bool Same(ItemStack s) => s.Quantity > 0 && content.Items.Find(s.ItemId)?.Knowledge?.CombatMethodId == move.Id;
            bool bag = player.Items.Any(Same);
            if (bag || world.HomeWarehouseList.Any(w => w.OwnerPersonId == player.PersonId && w.Items.Any(Same)))
            {
                yield return PreviewText.L(
                    $"· 已有同一本：{(bag ? "行囊" : "家中库房")}里有一本还没读，一招只需一本。",
                    $"· Duplicate: an unread copy is already in your {(bag ? "bag" : "home storage")}; one copy teaches the move.");
            }
        }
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
        CultivationModelDefinition model) =>
        BuildPillPoolTooltips(player, model, null);

    public static (string ToxinTip, string PendingTip, string RoomTip) BuildPillPoolTooltips(
        WorldCharacter player,
        IContentCatalog content) =>
        BuildPillPoolTooltips(player, content.CultivationModel, content);

    private static (string ToxinTip, string PendingTip, string RoomTip) BuildPillPoolTooltips(
        WorldCharacter player,
        CultivationModelDefinition model,
        IContentCatalog? content)
    {
        int cap = PillToxinRules.ThresholdOf(player, model);
        int deep = PillToxinRules.StageFloor(player, model, ToxinStage.Deep);
        int ill = PillToxinRules.StageFloor(player, model, ToxinStage.Ill);
        int bodyBase = PillToxinRules.BodyDecayOf(null, model);
        int decayTotal;
        string decayBreak = "";
        if (content != null)
        {
            var parts = PillToxinRules.MonthlyDecayPartsOf(player, content);
            decayTotal = parts.Total;
            var segs = new List<string>(3) { PreviewText.L($"身体 {parts.Body}", $"Body {parts.Body}") };
            if (parts.Spirit > 0) segs.Add(PreviewText.L($"炼神 {parts.Spirit}", $"Spirit {parts.Spirit}"));
            if (parts.Purge > 0) segs.Add(PreviewText.L($"功法/法器 {parts.Purge}", $"Purge {parts.Purge}"));
            if (segs.Count > 1)
            {
                decayBreak = $" ({string.Join(" + ", segs)})";
            }
        }
        else
        {
            decayTotal = PillToxinRules.BodyDecayOf(player, model);
        }
        InjuryModelDefinition injury = model.InjuryModel;
        int dissolve = injury.ToxinDissolvePerDay;
        int pending = PillPoolRules.PendingOf(player);
        int room = PillPoolRules.RoomOf(player, model);
        int capPenalty = injury.ToxinStageSpec(ToxinStage.Ill).CapPenaltyPct;

        string toxinTip = PreviewText.L(
            $"当前丹毒上限 {cap}；≥{deep} 渐深（入战减益），满 {ill} 成疾（三项上限 {capPenalty}%）。每月自散 {decayTotal}{decayBreak}。\n",
            $"Current toxin cap {cap}; ≥{deep} Deep (combat debuff), at {ill} Ill (caps {capPenalty}%). Monthly decay: {decayTotal}{decayBreak}.\n") + ToxinRuleText(injury);

        string pendingTip = PreviewText.L(
            $"待化药力：{pending} 点\n常日化药：{dissolve}/日｜修炼化药：{CultivatingDissolve(injury)}/日",
            $"Pending pill pool: {pending} pts\nDissolve rate: {dissolve}/day normally | {CultivatingDissolve(injury)}/day while cultivating");

        string roomTip = PreviewText.L(
            $"已占用（丹毒＋待化）：{PillPoolRules.UsedOf(player)} / {cap}\n剩余可装入：{room} 点（稳妥自动停在 <{deep}，满蓄自动可至 {cap}）",
            $"Used (Toxin + Pending): {PillPoolRules.UsedOf(player)} / {cap}\nRemaining capacity: {room} pts (Safe auto stops below {deep}; Full auto fills up to {cap})");

        return (toxinTip, pendingTip, roomTip);
    }

    private static int CultivatingDissolve(InjuryModelDefinition injury) =>
        injury.ToxinDissolvePerDay * Math.Max(100, injury.ToxinDissolveCultivatingPct) / 100;

    internal static string ToxinRuleText(InjuryModelDefinition injury)
    {
        int deep = injury.ToxinStageSpec(ToxinStage.Deep).AtThresholdPct;
        int ill = injury.ToxinStageSpec(ToxinStage.Ill).AtThresholdPct;
        int capPenalty = injury.ToxinStageSpec(ToxinStage.Ill).CapPenaltyPct;
        return PreviewText.L(
            $"上限 {injury.ToxinThresholdBase}+{injury.ToxinThresholdPerBodyLayer}×炼体已修层（药池封顶不超过上限）；≥{deep}% 渐深，{ill}% 成疾（气血/灵力/念力上限 {capPenalty}%）；每月自散 {injury.ToxinBodyDecayOf(0)}+{injury.ToxinDecayPerSpiritRealm}×炼神圆满境+功法/法器化毒。",
            $"Cap: {injury.ToxinThresholdBase}+{injury.ToxinThresholdPerBodyLayer}×Body layers (pool never exceeds cap); ≥{deep}% Deep, {ill}% Ill (HP/Focus/Mind caps {capPenalty}%); monthly decay: {injury.ToxinBodyDecayOf(0)}+{injury.ToxinDecayPerSpiritRealm}×completed Spirit realms + method/gear purge.");
    }
}

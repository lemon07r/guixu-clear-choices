using System;
using System.Collections.Generic;
using System.Linq;
using Xgame.Application.Beasts;
using Xgame.Application.Contracts;
using Xgame.Application.Crafting;
using Xgame.Application.Society;
using Xgame.Application.World;
using Xgame.Domain.Content;
using Xgame.Domain.Cultivation;
using Xgame.Domain.World;
using Xgame.GodotPresentation.Ui;

namespace ClearChoices;

public static class WorldSystemPreviewer
{
    public static string BuildForgeTooltip(
        IContentCatalog content,
        ForgePreview preview,
        IReadOnlyList<(string ItemId, int Quantity)> placed,
        ForgeModelDefinition forge,
        string? discipline = null,
        WorldCharacter? crafter = null,
        bool commissioned = false)
    {
        var lb = new PreviewText.LedgerBuilder(14);
        string discLabel = discipline switch
        {
            "符箓" => PreviewText.L("制符", "Talisman"),
            "阵法" => PreviewText.L("阵法", "Array"),
            _ => PreviewText.L("炼器", "Forge")
        };
        lb.Group(PreviewText.L($"{discLabel}成色分布（未计匠心精通升档）", $"{discLabel} Roll Breakdown (before Craft mastery promotion)"));
        int wondersShort = ForgeRules.WondersShort(forge, preview.ClassId, placed, content.Items);
        if (wondersShort > 0)
        {
            lb.Row(TooltipLedger.Tone.Loss, PreviewText.L("奇物门槛", "Wonder Gate"),
                PreviewText.L($"还差 {wondersShort} 件本品奇物", $"Missing {wondersShort} Wonder(s)"));
        }
        if (!preview.CanStart || preview.Score is not ForgeScore score)
        {
            return wondersShort > 0 ? lb.Build() : "";
        }

        int half = forge.RandomSpan;
        int totalRolls = half * 2 + 1;
        var counts = new Dictionary<int, int>();
        for (int d = -half; d <= half; d++)
        {
            int q = ForgeRules.QualityOf(score.Total + d, forge);
            counts[q] = counts.GetValueOrDefault(q) + 1;
        }

        lb.Row(TooltipLedger.Tone.Plain, PreviewText.L("当前总分", "Forge Score"),
            $"{score.Total} (±{half}: {score.Total - half}～{score.Total + half})");

        foreach (var kv in counts.OrderBy(k => k.Key))
        {
            double pct = kv.Value * 100.0 / totalRolls;
            string name = kv.Key == ForgeRules.Waste
                ? PreviewText.L("废料", "Waste")
                : PreviewText.T(content.ItemQuality.NameOf(kv.Key));
            lb.Row(kv.Key == ForgeRules.Waste ? TooltipLedger.Tone.Loss : TooltipLedger.Tone.Gain,
                name, $"{pct:0.#}%");
        }

        // The piece as it will come out: your own work carries your name, a commissioned one nobody's.
        if (crafter != null && preview.Candidates.FirstOrDefault(c => c.Equipment != null) is { } made)
        {
            var maker = new ItemProvenanceStep("crafted", "", default!, commissioned ? "" : crafter.PersonId);
            if (BuildAndGearPreviewer.OvertierNote(crafter, GameCompat.Create<ItemStack>(made.Id, 1) with { Provenance = new[] { maker } }, content) is { } wear)
            {
                lb.Row(wear.Tone, PreviewText.L("成品穿戴", "Wearing the Result"), wear.Text);
            }
        }

        return lb.Build();
    }

    public static string BuildRefineTooltip(GearRefinePreview preview, GearRefineRequest request, GearRefineDefinition rules,
        IContentCatalog? content = null, WorldCharacter? player = null)
    {
        // The service computes a chance before checking whether the operation is allowed.
        if (!preview.CanStart) return "";

        var lb = new PreviewText.LedgerBuilder(12);
        lb.Group(PreviewText.L("重炼机制明细", "Refine Mechanics"));
        int pity = Math.Clamp(preview.BasePct + Math.Max(0, preview.Failures) * rules.FailureBonusPct, 0, 100) - preview.BasePct;
        string chance = request.Kind is GearRefineKind.QualityUp or GearRefineKind.TierUp
            ? PreviewText.L($"{preview.ChancePct}%（基础 {preview.BasePct}% + 失败保底 {pity}%，封顶 100%）",
                $"{preview.ChancePct}% (base {preview.BasePct}% + pity {pity}%, capped at 100%)")
            : $"{preview.ChancePct}%";
        lb.Row(TooltipLedger.Tone.Plain, PreviewText.L("总成功率", "Success Rate"), chance);

        if (request.Kind == GearRefineKind.TierUp && request.WonderItemId.Length == 0)
        {
            bool drops = preview.Quality > 1;
            lb.Row(drops ? TooltipLedger.Tone.Loss : TooltipLedger.Tone.Plain,
                PreviewText.L("无奇物升品", "Tier-Up Without a Wonder"), drops
                    ? PreviewText.L($"成功后品质降一档（{preview.Quality} → {preview.Quality - 1}）",
                        $"On success, quality drops one step ({preview.Quality} → {preview.Quality - 1})")
                    : PreviewText.L("成功后品质保持不变", "On success, quality stays the same"));
        }

        // The game itself warns about a piece you have on.
        if (request.Kind == GearRefineKind.TierUp && content != null && player?.Items.FirstOrDefault(i => i.EntryId.Length > 0 && i.EntryId == request.EntryId) is { } piece
            && BuildAndGearPreviewer.OvertierNote(player, piece with { NatalTier = preview.Tier + 1, RefinedById = "" }, content) is { } wear)
        {
            lb.Row(wear.Tone, PreviewText.L("升品后穿戴", "Wearing It Afterwards"), wear.Text);
        }

        return lb.Build();
    }

    public static string BuildShopPriceTooltip(
        IContentCatalog content,
        WorldCharacter? buyer,
        LocationSlotDefinition? slot,
        ItemDefinition def,
        IReadOnlyDictionary<string, int>? stocks,
        WorldSnapshot? world = null)
    {
        var lb = new PreviewText.LedgerBuilder(10);
        lb.Group(PreviewText.L("商肆定价机制", "Market Pricing"));

        double reputeFactor = (world != null && buyer != null)
            ? MarketRules.LocalBuyFactor(world, content, buyer.LocationId, buyer.PersonId)
            : 1.0;
        double discount = MarketRules.BuyerDiscount(buyer, reputeFactor);
        int pct = (int)Math.Round((1.0 - discount) * 100.0);
        lb.Row(pct > 0 ? TooltipLedger.Tone.Gain : (pct < 0 ? TooltipLedger.Tone.Loss : TooltipLedger.Tone.Plain),
            PreviewText.L("买家折让（含声望）", "Buyer Discount (incl. Rep)"),
            pct > 0 ? $"-{pct}%" : (pct < 0 ? $"+{-pct}%" : PreviewText.L("无", "None")));

        if (slot != null && stocks != null)
        {
            ShopItemDefinition? entry = MarketRules.PoolEntry(slot, def.Id);
            if (entry != null)
            {
                int price = MarketRules.BuyPriceAt(stocks, slot, def, content.EconomyModel, entry, buyer, reputeFactor);
                if (price > 0)
                {
                    lb.Row(TooltipLedger.Tone.Plain, PreviewText.L("当前挂牌价", "Current Price"),
                        PreviewText.L($"{price} 灵石", $"{price} Stones"));
                }
            }
        }

        int scarcity = Math.Max(0, content.EconomyModel.LocalScarcityMarkupPct);
        if (scarcity > 0)
        {
            lb.Row(TooltipLedger.Tone.Muted, PreviewText.L("库存供需", "Stock Scarcity"),
                PreviewText.L($"适用时，库存可使价格浮动最多 ±{scarcity}%", $"Where applicable, stock can shift prices by up to ±{scarcity}%"));
        }

        lb.Row(TooltipLedger.Tone.Muted, PreviewText.L("未鉴定出售", "Unappraised Sell"),
            PreviewText.L("未鉴定物直接出售仅得 50% 价格", "Unappraised items sell for 50% value"));

        return lb.Build();
    }

    public static string BuildBeastGardenTooltip(IContentCatalog content)
    {
        var g = content.BeastTamingModel?.Garden;
        int petGain = g?.PetGain ?? 1;
        int accompanyGain = g?.AccompanyGain ?? 5;
        int monthlyGain = g?.MonthlyGain ?? 2;
        int starvingLoss = g?.StarvingLoss ?? 10;
        int closeAt = g?.CloseAt ?? 30;
        int fondAt = g?.FondAt ?? 70;
        int basketCap = g?.BasketCap ?? 40;

        var lb = new PreviewText.LedgerBuilder(10);
        lb.Group(PreviewText.L("灵兽园与亲密机制", "Beast Garden & Bond Rules"));
        lb.Row(TooltipLedger.Tone.Gain, PreviewText.L("日常抚摸", "Daily Pet"),
            PreviewText.L($"每日 1 次（0 天 0 消耗），亲密 +{petGain}（上限 100）", $"Once per day (0d, 0 cost), Affinity +{petGain} (cap 100)"));
        lb.Row(TooltipLedger.Tone.Plain, PreviewText.L("陪伴照料", "Accompany"),
            PreviewText.L($"消耗 1 日，亲密 +{accompanyGain}", $"Costs 1 day, Affinity +{accompanyGain}"));
        lb.Row(TooltipLedger.Tone.Plain, PreviewText.L("园中月增与门槛", "Monthly & Thresholds"),
            PreviewText.L($"在园每月 +{monthlyGain} 亲密；{closeAt} 亲密解锁筑巢繁育，{fondAt} 亲密月产翻倍（1→2）且可渡劫", $"Garden +{monthlyGain}/mo; {closeAt} unlocks nesting, {fondAt} doubles monthly yields (1->2) & tribulation"));
        lb.Row(TooltipLedger.Tone.Loss, PreviewText.L("储物篮与扣减", "Basket & Penalties"),
            PreviewText.L($"储物篮上限 {basketCap} 格（满后新产出溢出丢失）；饥饿（-{starvingLoss}）/饥伤/未解毒会扣减亲密并积怨", $"Basket cap {basketCap} (overflow lost); starvation (-{starvingLoss})/hungry-wounded/unresolved toxin reduce affinity"));
        lb.Row(TooltipLedger.Tone.Plain, PreviewText.L("食槽兽丹", "Trough Beast Pills"),
            PreviewText.L("默认每月从食槽自动吃 1 颗兽元丹（可在同行/灵兽园逐只关闭；本月或上月已亲手喂过则跳过；寄养宗门不吃），取品阶最高且 ≤ max(2, 境界序：炼气1/筑基2/金丹3…) 的一颗；丹阶低于灵兽境界时按丹阶对应境界折算修为，且不超过本层所余修为（灵池吸取已填满本层时不耗丹）",
                "By default eats 1 Beast Pill/mo from the trough (toggle per beast in Party/Garden; skipped if hand-fed this or last month or sect-boarded), picking the highest tier <= max(2, realm rank: Qi 1/Foundation 2/Core 3...); pills below the beast's realm yield at the pill tier's rate, capped by the stage's remaining cultivation (no pill used if the spirit-pool draw already fills it)"));
        return lb.Build();
    }

    public static string BuildAuctionPersuasionTooltip(AuctionWeighing weighing, bool isThreat)
    {
        var lb = new PreviewText.LedgerBuilder(14);
        lb.Group(isThreat ? PreviewText.L("威胁判定明细", "Threat Breakdown") : PreviewText.L("相让判定明细", "Persuasion Breakdown"));

        int total = 0;
        foreach (AuctionFactor f in weighing.Factors)
        {
            total += f.Score;
            lb.Row(f.Score > 0 ? TooltipLedger.Tone.Gain : (f.Score < 0 ? TooltipLedger.Tone.Loss : TooltipLedger.Tone.Muted),
                PreviewText.T(f.Name), PreviewText.Signed(f.Score));
        }

        lb.Row(total >= AuctionPersuasion.YieldAt ? TooltipLedger.Tone.Gain : TooltipLedger.Tone.Loss,
            PreviewText.L("总分 / 门槛", "Total / Threshold"),
            $"{total} / {AuctionPersuasion.YieldAt} (" + (weighing.Yields ? PreviewText.L("可让", "Yields") : PreviewText.L("不让", "Refuses")) + ")");

        if (isThreat)
        {
            lb.Tail(PreviewText.L("警告：出言威胁可能激怒对方结仇，并有被逐出拍卖会之虞。",
                "Warning: Threatening risks immediate enmity/feud and expulsion from the auction."));
        }
        return lb.Build();
    }

    public static string BuildStoneWorkshopTooltip(StoneWorkshopDefinition? def)
    {
        var lb = new PreviewText.LedgerBuilder(10);
        lb.Group(PreviewText.L("赌石机制（不透底细）", "Stone Gambling Rules"));
        lb.Row(TooltipLedger.Tone.Plain, PreviewText.L("灵识探石", "Spirit Probe"),
            PreviewText.L("灵识精度与强度均达门槛，则必能探出有无珍稀料，但不知种类或价值",
                "Meeting both Spirit Sense precision and strength thresholds reveals whether rare material is present, not its identity or value"));
        string risk = def != null
            ? PreviewText.L($"非开张石料生成时有 {def.CrackChancePercent}% 概率判裂。", $"Non-opening stones roll a {def.CrackChancePercent}% crack chance at generation. ")
            : PreviewText.L("石料生成时即判定是否有裂。", "Cracks are rolled at stone generation. ");
        lb.Row(TooltipLedger.Tone.Loss, PreviewText.L("粗切风险", "Rough Cut Risk"),
            risk + PreviewText.L("粗切不再掷骰；若预定有受损料，则换成普通料。",
                "Rough cutting downgrades the preselected piece, if any, to common material; it does not roll again."));
        return lb.Build();
    }

    public static string BuildMedicineTrialTooltip(MedicineTrialView view, TrialPillView pill)
    {
        var lb = new PreviewText.LedgerBuilder(10);
        lb.Group(PreviewText.L("试药机制（严守迷雾）", "Medicine Trial Rules"));
        lb.Row(TooltipLedger.Tone.Plain, PreviewText.L("试药状态", "Trial Status"),
            PreviewText.T(pill.Name));
        lb.Row(TooltipLedger.Tone.Gain, PreviewText.L("半剂试药", "Half-Dose Safety"),
            PreviewText.L("半剂药效减半；中毒时基础心境惩罚减半，实际损失可能为零。重毒仍会造成轻伤而非重伤。",
                "Half-dose halves potency and the base mood penalty from poison; actual mood loss can be zero. Heavy poison still causes a light wound instead of a severe one."));
        lb.Row(TooltipLedger.Tone.Plain, PreviewText.L("成丹率递进", "Succession Odds"),
            PreviewText.L("试药失败后，下批成丹率取「上次+10%」与「60%」较高者（上限 90%）。",
                "Failed batches set the next batch's chance to max(prev + 10%, 60%), capped at 90%."));
        lb.Tail(PreviewText.L("未检视前不剧透药丸真实结果。", "Uninspected pill outcomes remain veiled."));
        return lb.Build();
    }

    public static string BuildArrayTooltip(
        IContentCatalog content,
        IReadOnlyList<DeployedArrayState> deployed,
        string locationId,
        WorldCharacter? player)
    {
        var lb = new PreviewText.LedgerBuilder(14);
        lb.Group(PreviewText.L("此地阵法机制", "Local Array Mechanics"));

        var here = deployed.Where(a => a.LocationId == locationId).ToList();
        if (here.Count == 0)
        {
            lb.Row(TooltipLedger.Tone.Muted, PreviewText.L("当前布阵", "Deployed"),
                PreviewText.L("暂无己方/此地阵法", "None active here"));
        }
        else
        {
            CultivationModelDefinition cultivation = content.CultivationModel;
            RealmDefinition? target = player != null ? cultivation.NextRealm(player.Realm) : null;
            foreach (DeployedArrayState arr in here.Take(4))
            {
                ArrayModelDefinition model = content.ArrayModel;
                ArrayModeDefinition? definition = model.ModeOf(arr.Mode);
                bool weak = ArrayService.IsWeakened(arr, content.ArrayModel);
                string status = weak
                    ? PreviewText.L("灵石不足", "Low energy")
                    : PreviewText.L("正常运转", "Active");
                if (definition != null)
                {
                    if (weak)
                    {
                        int pct = Math.Clamp(definition.WeakenedEffectPct, 0, 100);
                        status += PreviewText.L($"（受影响效果保留 {pct}%）", $" ({pct}% of affected effects retained)");
                    }
                    ArrayModeDefinition shelter = definition.AtTier(model.TierOf(arr)).AtQuality(model.QualityFactorOf(definition, arr.Quality) * model.DeployerFactor(arr.CraftTier));
                    if (target != null && shelter.PendingNote == null && shelter.ShelterTier > 0 && shelter.TribulationEnergyPerStrike > 0)
                    {
                        int reduction = shelter.ShelterReductionFor(cultivation.RealmRankOf(target.Id));
                        status += PreviewText.L($" · 假设此阵可用且灵石充足，冲击{PreviewText.T(target.Id)}时雷劫基础减伤 {reduction}%",
                            $" · If this array is available to you and fully powered, base lightning mitigation is {reduction}% when advancing to {PreviewText.T(target.Id)}");
                    }
                    if (definition.WardAllyEffects.Count > 0)
                    {
                        string buffs = string.Join("，", definition.WardAllyEffects
                            .Select(content.Effects.Find)
                            .OfType<EffectDefinition>()
                            .Select(e => PreviewText.T(Xgame.Application.Combat.EffectTexts.Describe(e, content.Effects, Guixu.Stage.Contracts.EffectMight.One))));
                        if (!string.IsNullOrEmpty(buffs))
                        {
                            status += PreviewText.L($" · 护山战守方加成：{buffs}（按品质/灵石及超品境界折算）",
                                $" · Siege defender buffs: {buffs} (scaled by quality/stones & realm)");
                        }
                    }
                }
                lb.Row(weak ? TooltipLedger.Tone.Loss : TooltipLedger.Tone.Gain,
                    PreviewText.T(arr.Mode), status);
            }
        }

        return lb.Build();
    }

    public static string BuildBeastTribulationTooltip(BeastTribulationView trial, CultivationModelDefinition model)
    {
        var lb = new PreviewText.LedgerBuilder(10);
        lb.Group(PreviewText.L("灵兽渡劫风险", "Beast Tribulation Risks"));
        lb.Row(TooltipLedger.Tone.Plain, PreviewText.L("初次破境判定", "Initial Breakthrough Roll"),
            $"{PreviewText.T(trial.Target)} ({trial.Chance}%)");
        lb.Row(TooltipLedger.Tone.Loss, PreviewText.L("后续雷劫", "Lightning Afterward"),
            PreviewText.L("通过初次判定后仍须扛过雷击；气血归零则身陨。",
                "Passing the initial roll is not enough: the beast must survive the lightning strikes that follow."));
        lb.Row(TooltipLedger.Tone.Plain, PreviewText.L("劫中疗伤", "Healing During Tribulation"),
            PreviewText.L($"气血降至 {model.Tribulation.AutoPillThresholdPct}% 或以下时，灵兽可在雷击前自动服用食槽内合适的疗伤丹，最多 {model.Tribulation.AutoPillLimit} 次。",
                $"At or below {model.Tribulation.AutoPillThresholdPct}% HP, the beast can automatically use suitable healing pills from its trough before a strike, up to {model.Tribulation.AutoPillLimit} doses."));
        return lb.Build();
    }

    // Base values of InteractionOutcomeService.RecordPlayerGift; nothing here depends on who receives the gift.
    public static string BuildGiftFormulaNote(IContentCatalog content)
    {
        if (content.PlayerGoodwillModel.Gift is not { } gift)
        {
            return "";
        }
        var lb = new PreviewText.LedgerBuilder(12);
        lb.Group(PreviewText.L("每件礼物的基础好感", "Base Affinity per Gift"));
        lb.Row(TooltipLedger.Tone.Plain, PreviewText.L("品阶对比对方境界", "Gift Tier vs Their Realm"),
            PreviewText.L($"高于 +{gift.Base.Above} · 相当 +{gift.Base.Level} · 低一境 +{gift.Base.BelowOne} · 更低 +{gift.Base.BelowTwoOrMore}",
                $"above +{gift.Base.Above} · equal +{gift.Base.Level} · one below +{gift.Base.BelowOne} · lower +{gift.Base.BelowTwoOrMore}"));
        lb.Row(TooltipLedger.Tone.Gain, PreviewText.L("成品", "Finished Goods"),
            PreviewText.L($"×{gift.CraftedFactor}（丹药、装备、书籍等，买来的也算；原材料不加）", $"×{gift.CraftedFactor} (pills, gear, books and so on, bought ones too; not raw materials)"));
        lb.Row(TooltipLedger.Tone.Gain, PreviewText.L("稀有 / 天材地宝", "Rare / Wonder"),
            $"×{gift.RarityFactor.GetValueOrDefault("rare", 1)} / ×{gift.RarityFactor.GetValueOrDefault("wonder", 1)}");
        lb.Row(TooltipLedger.Tone.Gain, PreviewText.L("合心意 / 急需 / 贺喜", "Liked / Urgent / Congratulation"),
            $"×{gift.LikedFactor:0.##} / +{gift.UrgentBonus} / +{gift.CongratsBonus}");
        lb.Row(TooltipLedger.Tone.Loss, PreviewText.L("连续送礼", "Repeat Gifts"),
            PreviewText.L($"{GiftBundle.DecayDays} 日内对同一人每多送一件，好感再 ×{GiftBundle.DecayPerGift:0.##}", $"each further gift to the same person within {GiftBundle.DecayDays} days: another ×{GiftBundle.DecayPerGift:0.##}"));
        return lb.Build();
    }

    public static string BuildClanAndSocialNote(IContentCatalog? content = null)
    {
        int edge = content?.OrgRelationModel.WarRules.WardOffscreenEdge ?? 20;
        // SpiritPool.SharedDrawRateAt / RecoveryRateAt: base rate + residence level × step, as additive points, clamped to 100%.
        int resPoolStep = content?.ClanModel.ResidencePoolRateStepPct ?? 5;
        string drawPct = content != null ? $"{content.CultivationModel.MonthlyDrawRate * 100:0.#}%" : "15%";
        string regenPct = content != null ? $"{content.CultivationModel.MonthlyRecoveryRate * 100:0.#}%" : "20%";
        return PreviewText.L(
            $"宗门与家族机制：护山/护族大阵随掌门或家主境界定品（最高 5 品，阵法宗门 +1），后台守方胜率 +{edge}%；祖地族人居所每级使祖地灵池月供率（基础 {drawPct}）与月回灵率（基础 {regenPct}）各加 {resPoolStep} 个百分点；多情/妒忌与桃瘴易触发冲突；子嗣培育受境界/上限约束。",
            $"Clan & social: Sect & Clan Mountain Wards scale with leader realm (cap Tier 5, +1 for Array sects) and add +{edge}% off-screen defense odds; each Ancestral Residence level adds +{resPoolStep} percentage points to the home spirit pool's monthly draw rate (base {drawPct}) and regen rate (base {regenPct}); Amorousness/Jealousy/Peach Miasma trigger conflicts; child cap scales by realm.");
    }
}

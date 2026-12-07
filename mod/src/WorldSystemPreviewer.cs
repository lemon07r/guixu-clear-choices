using System;
using System.Collections.Generic;
using System.Linq;
using Xgame.Application.Beasts;
using Xgame.Application.Contracts;
using Xgame.Application.Crafting;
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
        WorldCharacter? player,
        IReadOnlyList<(string ItemId, int Quantity)> placed,
        string? classId,
        int itemTier)
    {
        var forge = content.CraftModel.ForgeRules;
        int craftTier = player != null ? CraftingService.CraftTier(player, "炼器") : 1;
        int aptitude = player != null ? player.Profile.CraftAptitudes.GetValueOrDefault("炼器") : 0;

        ForgeScore score = ForgeRules.Score(placed, itemTier, craftTier, aptitude, content.Items, forge, classId);
        int half = Math.Max(1, forge.RandomSpan);
        int totalRolls = half * 2 + 1;
        var counts = new Dictionary<int, int>();
        for (int d = -half; d <= half; d++)
        {
            int q = ForgeRules.QualityOf(score.Total + d, forge);
            counts[q] = counts.GetValueOrDefault(q) + 1;
        }

        var lb = new PreviewText.LedgerBuilder(14);
        lb.Group(PreviewText.L("炼器成色分布", "Forge Roll Breakdown"));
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

        int wondersShort = ForgeRules.WondersShort(forge, classId, placed, content.Items);
        if (wondersShort > 0)
        {
            lb.Row(TooltipLedger.Tone.Loss, PreviewText.L("奇物门槛", "Wonder Gate"),
                PreviewText.L($"还差 {wondersShort} 件本品奇物", $"Missing {wondersShort} Wonder(s)"));
        }

        return lb.Build();
    }

    public static string BuildRefineTooltip(GearRefinePreview preview, ItemStack? stack)
    {
        var lb = new PreviewText.LedgerBuilder(12);
        lb.Group(PreviewText.L("重炼机制明细", "Refine Mechanics"));
        lb.Row(TooltipLedger.Tone.Plain, PreviewText.L("总成功率", "Success Rate"),
            $"{preview.ChancePct}% (" + PreviewText.L($"基础 {preview.BasePct}% + 失败保底 +{preview.Failures * 10}%",
                $"Base {preview.BasePct}% + Pity +{preview.Failures * 10}%") + ")");

        if (preview.WonderOptional && preview.NeedsWonder == false)
        {
            lb.Row(TooltipLedger.Tone.Loss, PreviewText.L("升品保底提示", "Tier-Up Quality Warning"),
                PreviewText.L("升品若不投奇物，成功时装备品质会跌落", "Tier-Up without optional Wonder drops item quality"));
        }

        if (stack != null && NatalArtifactRules.IsNatal(stack))
        {
            lb.Row(TooltipLedger.Tone.Loss, PreviewText.L("本命重炼", "Natal Refine"),
                PreviewText.L("跨品重炼且无奇物保品时，本命品质会重置", "Tier-up without Wonder resets Natal quality"));
        }

        return lb.Build();
    }

    public static string BuildShopPriceTooltip(
        IContentCatalog content,
        WorldCharacter? buyer,
        LocationSlotDefinition? slot,
        ItemDefinition def,
        IReadOnlyDictionary<string, int>? stocks)
    {
        var lb = new PreviewText.LedgerBuilder(10);
        lb.Group(PreviewText.L("商肆定价机制", "Market Pricing"));

        double discount = MarketRules.BuyerDiscount(buyer);
        int pct = (int)Math.Round((1.0 - discount) * 100.0);
        lb.Row(pct > 0 ? TooltipLedger.Tone.Gain : TooltipLedger.Tone.Plain,
            PreviewText.L("买家折让", "Buyer Discount"),
            pct > 0 ? $"-{pct}%" : PreviewText.L("无", "None"));

        if (slot != null && stocks != null)
        {
            ShopItemDefinition? entry = MarketRules.PoolEntry(slot, def.Id);
            if (entry != null)
            {
                int price = MarketRules.BuyPriceAt(stocks, slot, def, content.EconomyModel, entry, buyer);
                if (price > 0)
                {
                    lb.Row(TooltipLedger.Tone.Plain, PreviewText.L("当前挂牌价", "Current Price"),
                        PreviewText.L($"{price} 灵石（含库存供需 ±30% 浮动）", $"{price} Stones (incl. ±30% scarcity)"));
                }
            }
        }

        lb.Row(TooltipLedger.Tone.Muted, PreviewText.L("未鉴定出售", "Unappraised Sell"),
            PreviewText.L("未鉴定物直接出售仅得 50% 价格", "Unappraised items sell for 50% value"));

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
            PreviewText.L("探石准度受自身念力与灵识门槛影响；未开石前不透出内含物",
                "Probe accuracy scales with Mind Power; hidden contents remain veiled"));
        lb.Row(TooltipLedger.Tone.Loss, PreviewText.L("粗切风险", "Rough Cut Risk"),
            PreviewText.L("粗切有 30% 概率损耗稀世灵材，高品石料慎用",
                "Rough Cut has a 30% chance to destroy rare contents"));
        return lb.Build();
    }

    public static string BuildMedicineTrialTooltip(MedicineTrialView view, TrialPillView pill)
    {
        var lb = new PreviewText.LedgerBuilder(10);
        lb.Group(PreviewText.L("试药机制（严守迷雾）", "Medicine Trial Rules"));
        lb.Row(TooltipLedger.Tone.Plain, PreviewText.L("试药状态", "Trial Status"),
            PreviewText.T(pill.Name));
        lb.Row(TooltipLedger.Tone.Gain, PreviewText.L("半剂试药", "Half-Dose Safety"),
            PreviewText.L("半剂可减免大部重伤与心境折损，但药效/进度同步减半",
                "Half-dose protects against severe injury & mood loss, at half potency"));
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
            int targetRank = player != null ? content.CultivationModel.RealmRankOf(player.Realm) : 0;
            foreach (DeployedArrayState arr in here.Take(4))
            {
                bool weak = ArrayService.IsWeakened(arr, content.ArrayModel);
                string status = weak
                    ? PreviewText.L("灵石不足（效用降至50%）", "Low energy (50% effect)")
                    : PreviewText.L("正常运转", "Active");
                int tierDiff = Math.Max(0, targetRank - arr.Tier);
                if (tierDiff > 0)
                {
                    status += PreviewText.L($" · 跨阶衰减 -{tierDiff * 30}%", $" · Tier falloff -{tierDiff * 30}%");
                }
                lb.Row(weak ? TooltipLedger.Tone.Loss : TooltipLedger.Tone.Gain,
                    PreviewText.T(arr.Mode), status);
            }
        }

        return lb.Build();
    }

    public static string BuildBeastTribulationTooltip(BeastTribulationView trial)
    {
        var lb = new PreviewText.LedgerBuilder(10);
        lb.Group(PreviewText.L("灵兽渡劫风险", "Beast Tribulation Risks"));
        lb.Row(TooltipLedger.Tone.Plain, PreviewText.L("渡劫目标", "Target"),
            $"{PreviewText.T(trial.Target)} ({trial.Chance}%)");
        lb.Row(TooltipLedger.Tone.Loss, PreviewText.L("丹药上限警告", "2-Pill Lethal Cap"),
            PreviewText.L("灵兽丹毒阈极严，同场/连服 2 颗渡劫丹极易触发毒发毙命",
                "Feeding 2+ tribulation pills triggers lethal toxin overload"));
        return lb.Build();
    }

    public static string BuildGiftFormulaNote()
    {
        return PreviewText.L(
            "赠礼好感机制：亲手炼制物品享 3× 加成；若对方高于你多个大境界，好感收益逐境衰减。",
            "Gift affinity: self-crafted items grant 3× affinity; higher-realm recipients incur realm-gap decay.");
    }

    public static string BuildClanAndSocialNote()
    {
        return PreviewText.L(
            "宗门与家族机制：护族大阵最高 5 品；多情/妒忌与桃瘴易触发冲突；子嗣培育受境界/上限约束。",
            "Clan & social: Clan Arrays cap at Tier 5; Amorousness/Jealousy/Peach Miasma trigger conflicts; child cap scales by realm.");
    }
}

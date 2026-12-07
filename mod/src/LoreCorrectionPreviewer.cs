using System;
using System.Linq;
using Xgame.Domain.Content;

namespace ClearChoices;

public static class LoreCorrectionPreviewer
{
    public static string GetPuppetCorrection(string? topicId, CultivationModelDefinition model)
    {
        if (string.IsNullOrEmpty(topicId))
        {
            return string.Empty;
        }

        switch (topicId)
        {
            case "learning.p_realm_lotus":
                return PreviewText.L(
                    "[明示勘误 · v0.15.10] 实际代码（RealmCoreRules.QiOptions）允许任何有灵根者在炼气各层自由选择「气 / 体 / 神」，体/神 0 层亦可直接选定（无前置层数限制）。",
                    "[Clear Choices · v0.15.10] Actual rule (RealmCoreRules.QiOptions): any rooted character can pick Qi/Body/Spirit freely at every Qi Refining layer, even with 0 Body/Spirit layers.");

            case "learning.p_form_tier":
            case "learning.p_breakthrough_slots":
            {
                string tiers = model.BreakthroughForm.Tiers.Count > 0
                    ? string.Join(" / ", model.BreakthroughForm.Tiers.OrderBy(t => t.MinScore)
                        .Select(t => $"{PreviewText.T(t.Name)} ≥{t.MinScore}"))
                    : "下 ≥0 / 中 ≥5 / 上 ≥9 / 顶 ≥15";
                return PreviewText.L(
                    $"[明示勘误 · v0.15.10] 当前版本突破成色改按七大项「根基分」定档（{tiers}），并非单纯按投料件数；案上天材地宝只在特定件数门槛加分（其余件数无额外加分）。",
                    $"[Clear Choices · v0.15.10] Breakthrough quality uses the 7-group Root Score ({tiers}), not raw treasure count; treasures only score at discrete step breakpoints.");
            }

            case "learning.p_realm_attr_gap":
            {
                double trackShare = model.StatShares.TrackBarShares;
                return PreviewText.L(
                    $"[明示勘误 · v0.15.10] 实际配置中炼体/炼神每圆满一大境给 {trackShare:0.#} 份属性（非 1 份），并额外固定加 20 点御伐/御法；炼气境亦计入凡俗基础份额。",
                    $"[Clear Choices · v0.15.10] Body/Spirit tracks actually grant {trackShare:0.#} stat shares per realm (not 1) plus +20 Body/Spell Defense; Qi Refining includes Mortal base shares.");
            }

            case "learning.p_attributes":
                return PreviewText.L(
                    "[明示补充 · v0.15.10] 遁速不仅影响移速与赶路，还决定战斗闪避率（己方遁速 − 对方遁速，封顶 60%，妖兽自带隐藏 +10% + 25%/境）与撤离速度；念力>42/>176解锁第2/3法宝格，驱动符箓重铸（25/100/400/1600/6400）并决定领域碰撞胜负。",
                    "[Clear Choices · v0.15.10] Swiftness also drives Combat Evasion (Clamp(def − atk, 0, 60)%; beasts have hidden +10% + 25%/realm) & Flee speed; Mind Power >42/>176 unlocks Artifact Slots 2/3, fuels Talisman recasts, and wins Domain clashes.");

            default:
                return string.Empty;
        }
    }

    public static string CorrectTermGloss(string word, string currentGloss, CultivationModelDefinition? model)
    {
        if (word == "突破成色")
        {
            string tiers = model != null && model.BreakthroughForm.Tiers.Count > 0
                ? string.Join(" / ", model.BreakthroughForm.Tiers.OrderBy(t => t.MinScore)
                    .Select(t => $"{PreviewText.T(t.Name)}≥{t.MinScore}"))
                : "下≥0 / 中≥5 / 上≥9 / 顶≥15";
            return PreviewText.L(
                $"冲大境界时按七大项「根基分」定档（{tiers}），成色越高悟性、寿元上限、新境属性及下境继承（根基分/成算）越佳。",
                $"Breakthrough quality determined by 7-group Root Score ({tiers}); higher tiers improve Insight, Lifespan, realm stats, and next-realm carryover.");
        }

        if (word == "丹毒")
        {
            return currentGloss + PreviewText.L(
                " 阈值：达上限50%重度减益，100%毒发重伤；上限 200+10×炼体层，每月自然消退 16+10×炼神境。",
                " Thresholds: 50% Severe penalty, 100% Fatal injury; cap 200+10×Body layers, monthly decay 16+10×Spirit realms.");
        }

        return currentGloss;
    }
}

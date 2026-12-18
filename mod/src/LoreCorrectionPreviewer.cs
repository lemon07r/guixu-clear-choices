using System;
using System.Linq;
using Xgame.Application.Contracts;
using Xgame.Domain.Content;
using Xgame.Domain.World;

namespace ClearChoices;

public static class LoreCorrectionPreviewer
{
    public static string GetPuppetCorrection(string? topicId, IContentCatalog content)
    {
        if (string.IsNullOrEmpty(topicId) || !content.Learning.Topics.Any(t => t.Id == topicId))
        {
            return string.Empty;
        }

        CultivationModelDefinition model = content.CultivationModel;
        switch (topicId)
        {
            case "learning.p_form_tier":
            case "learning.p_breakthrough_slots":
            {
                string tiers = model.BreakthroughForm.Tiers.Count > 0
                    ? string.Join(" / ", model.BreakthroughForm.Tiers.OrderBy(t => t.MinScore)
                        .Select(t => $"{PreviewText.T(t.Name)} ≥{t.MinScore}"))
                    : "下 ≥0 / 中 ≥5 / 上 ≥9 / 顶 ≥15";
                return PreviewText.L(
                    $"[明示勘误] 突破成色按七大项「根基分」定档（{tiers}），并非单纯按投料件数；案上天材地宝只在特定件数门槛加分。",
                    $"[Clear Choices] Breakthrough quality uses the 7-group Root Score ({tiers}), not raw treasure count; treasures only score at discrete breakpoints.");
            }

            case "learning.p_realm_attr_gap":
            {
                StatSharesDefinition shares = model.StatShares;
                return PreviewText.L(
                    $"[明示勘误] 炼体/炼神每圆满一大境给 {shares.TrackBarShares:0.##} 份属性，另加 {shares.TrackBarDefense:0.##} 点御伐/御法；炼气境亦计入凡俗基础份额。自筑基起，每次入境另有 {shares.EntryShares:0.##} 份属性。",
                    $"[Clear Choices] Body/Spirit tracks grant {shares.TrackBarShares:0.##} stat shares per completed realm plus {shares.TrackBarDefense:0.##} Body/Spell Defense. Qi Refining includes Mortal base shares. From Foundation onward, each new realm also grants {shares.EntryShares:0.##} shares on entry.");
            }

            case "learning.p_attributes":
            {
                int gate2 = CombatLoadoutRules.SpiritGateOf(model, "筑基");
                int gate3 = CombatLoadoutRules.SpiritGateOf(model, "金丹");
                return PreviewText.L(
                    $"[明示补充] 遁速影响移速、赶路、闪避与撤离；可控念力 >{gate2} 解锁第2法宝格，>{gate3} 解锁第3格。念力更高的一方压制对手的领域。\n",
                    $"[Clear Choices] Swiftness affects movement, travel, evasion and fleeing. Control Capacity >{gate2} unlocks Artifact Slot 2; >{gate3} unlocks Slot 3. Higher Mind Power wins domain clashes.\n")
                    + CombatPreviewer.BeastEvasionText(content.CombatModel)
                    + BuildAndGearPreviewer.TalismanRecastExtra(content.CombatModel);
            }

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
            bool hasLifespan = model != null && model.BreakthroughForm.Tiers.Any(t => t.LifespanPct > 0);
            return hasLifespan
                ? PreviewText.L(
                    $"冲大境界时按七大项「根基分」定档（{tiers}），成色越高悟性、寿元上限、新境属性及下境继承（根基分/成算）越佳。",
                    $"Breakthrough quality determined by 7-group Root Score ({tiers}); higher tiers improve Insight, Lifespan, realm stats, and next-realm carryover.")
                : PreviewText.L(
                    $"冲大境界时按七大项「根基分」定档（{tiers}），成色越高悟性、新境属性及下境继承（根基分/成算）越佳。",
                    $"Breakthrough quality determined by 7-group Root Score ({tiers}); higher tiers improve Insight, realm stats, and next-realm carryover.");
        }

        if (word == "丹毒" && model?.InjuryModel is { ToxinEnabled: true } injury)
        {
            return currentGloss + " " + BuildAndGearPreviewer.ToxinRuleText(injury);
        }

        return currentGloss;
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using Guixu.Stage.Combat;
using Xgame.Application.Cognition;
using Xgame.Application.Contracts;
using Xgame.Domain.Content;
using Xgame.Domain.World;
using Xgame.GodotPresentation.Navigation;
using Xgame.GodotPresentation.Ui;

namespace ClearChoices;

public static class CombatPreviewer
{
    public static string BuildFaceoffBreakdown(
        IContentCatalog content,
        WorldSnapshot? world,
        BattleView view,
        int allyTeam)
    {
        var lb = new PreviewText.LedgerBuilder(18);
        lb.Group(PreviewText.L("战前机制透视", "Pre-Battle Mechanics"));

        var setup = view.Session?.Setup;
        if (setup != null)
        {
            string stakeText = setup.Stake switch
            {
                Stake.Spar => PreviewText.L("切磋（败者保留约 60% 气血，不结死仇）", "Spar (loser keeps ~60% HP, non-lethal)"),
                Stake.Contest => PreviewText.L("较艺/争锋（败者留 25% 气血，受轻伤/重伤）", "Contest (loser kept at 25% HP)"),
                _ => PreviewText.L("死斗（气血归零即分生死）", "Duel (lethal at 0 HP)")
            };
            lb.Row(setup.Stake == Stake.Duel ? TooltipLedger.Tone.Loss : TooltipLedger.Tone.Plain,
                PreviewText.L("交锋性质", "Stakes"), stakeText);

            if (setup.Flee != null)
            {
                lb.Row(TooltipLedger.Tone.Plain, PreviewText.L("撤离规则", "Flee Rule"),
                    PreviewText.L($"开战 {setup.Flee.OpensAfter:0.#}s 后开放出口，站定读条 {setup.Flee.HoldSeconds:0.#}s 脱战",
                        $"Exits open after {setup.Flee.OpensAfter:0.#}s; hold {setup.Flee.HoldSeconds:0.#}s to flee"));
            }
            if (setup.StalemateSeconds > 0)
            {
                lb.Row(TooltipLedger.Tone.Muted, PreviewText.L("僵持判平", "Stalemate"),
                    PreviewText.L($"{setup.StalemateSeconds:0.#}s 无决胜自动收手", $"Auto-draw at {setup.StalemateSeconds:0.#}s"));
            }
        }

        var foes = view.Actors.Where(a => a.Team != allyTeam).ToList();
        bool hasKnownBeast = false;
        foreach (var foe in foes)
        {
            if (foe.IsBeast)
            {
                hasKnownBeast = true;
                break;
            }
        }

        if (view.Boss)
        {
            lb.Row(TooltipLedger.Tone.Loss, PreviewText.L("头目/独行加成", "Boss/Solo Scaling"),
                PreviewText.L("头目与独行强者具备高额气血与伤害倍率（1.5×～4×）", "Boss/solo foes carry 1.5×–4× HP & damage scaling"));
        }

        if (hasKnownBeast)
        {
            lb.Row(TooltipLedger.Tone.Plain, PreviewText.L("妖兽隐藏机制", "Beast Hidden Rule"),
                PreviewText.L("妖兽自带 +10% + 25%×境界 隐藏闪避；部分强妖具自爆倾向",
                    "Beasts gain +10% + 25%/realm hidden evasion; watch for self-destruct cues"));
        }

        lb.Row(TooltipLedger.Tone.Plain, PreviewText.L("战姿 · 决意", "Stance · Decisive"),
            PreviewText.L("造成伤害 +25%，受到伤害亦 +25%", "+25% damage dealt, +25% damage taken"));

        if (view.CaptureOffered)
        {
            double hold = content.BeastTamingModel.Battle.HoldSeconds;
            lb.Row(TooltipLedger.Tone.Gain, PreviewText.L("御兽收服", "Beast Capture"),
                PreviewText.L($"压至残血后读条 {hold:0.#}s 结印收服（1 HP 时成功率最高）",
                    $"Channel {hold:0.#}s when low HP to capture (best odds at 1 HP)"));
        }

        if (world != null)
        {
            string? veiledNote = CheckVeiledNote(world, content, foes);
            if (!string.IsNullOrEmpty(veiledNote))
            {
                lb.Tail(veiledNote);
            }
        }

        return lb.Build();
    }

    private static string CheckVeiledNote(WorldSnapshot world, IContentCatalog content, List<BattleActorView> foes)
    {
        foreach (var foe in foes)
        {
            if (!foe.IsBeast && foe.Person != null && foe.PersonId != world.PlayerPersonId)
            {
                if (!CognitionService.SeenCultivation(world, content, world.PlayerPersonId, foe.Person).HasValue)
                {
                    return PreviewText.L("对方修为尚在迷雾之中，未探明前不泄底细。", "Opponent cultivation is veiled by Spirit Sense fog.");
                }
            }
        }
        return string.Empty;
    }

    public static string BuildMethodExtraTooltip(
        IContentCatalog content,
        WorldCharacter? player,
        CombatMethodDefinition? method)
    {
        if (method == null)
        {
            return string.Empty;
        }

        var lines = new List<string>();

        // Scaling & fixed/sealed damage rule
        if (method.Damage > 0)
        {
            bool isSpell = !string.IsNullOrEmpty(method.AttackStat) &&
                method.AttackStat.StartsWith("spell", StringComparison.OrdinalIgnoreCase);
            string stat = isSpell
                ? PreviewText.L("道法", "Dao")
                : PreviewText.L("杀伐", "Might");
            lines.Add(PreviewText.L(
                $"· 伤害属性：{stat}（注：定值/固伤不暴击亦不触发吸血）",
                $"· Scaling: {stat} (note: flat/sealed damage cannot crit or lifesteal)"));
        }

        // Live FocusCost discount for current player (90% cap, min 1)
        if (method.FocusCost > 0)
        {
            if (player != null)
            {
                double rawDiscount = player.Profile.InnatePanel.GetValueOrDefault("focus_cost_pct");
                double cappedDiscount = Math.Clamp(rawDiscount, 0.0, 90.0);
                int actualCost = Math.Max(1, (int)Math.Round(method.FocusCost * (1.0 - cappedDiscount / 100.0), MidpointRounding.AwayFromZero));
                if (cappedDiscount > 0)
                {
                    lines.Add(PreviewText.L(
                        $"· 灵力消耗：原耗 {method.FocusCost:0.#} → 当前减免 {cappedDiscount:0.#}% 后实耗 {actualCost}（减免封顶 90%，最低 1 点）",
                        $"· Mana Cost: {method.FocusCost:0.#} → {actualCost} after {cappedDiscount:0.#}% discount (90% cap, min 1)"));
                }
                else
                {
                    lines.Add(PreviewText.L(
                        $"· 灵力消耗：{method.FocusCost:0.#}（灵力减耗总计封顶 90%，最低耗 1 点）",
                        $"· Mana Cost: {method.FocusCost:0.#} (total cost reduction caps at 90%, min 1)"));
                }
            }
        }

        // Elemental / reaction / family rules
        if (method.RequiredRoots != null && method.RequiredRoots.Count > 0)
        {
            lines.Add(PreviewText.L(
                "· 五行联动：战中存在 9 种五行反应（金火/水火/木火/金木等），集齐五行连锁会触发重置爆发。",
                "· Elemental Reactions: 9 elemental reactions exist in combat; 5-element chains trigger a full cycle reset."));
        }

        return string.Join("\n", lines);
    }
}

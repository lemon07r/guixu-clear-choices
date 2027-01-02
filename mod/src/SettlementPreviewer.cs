using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Xgame.Application.Contracting;
using Xgame.Application.Contracts;
using Xgame.Application.Society;
using Xgame.Application.World;
using Xgame.Domain.Content;
using Xgame.Domain.Society;
using Xgame.Domain.World;
using Xgame.GodotPresentation.Ui;
using PreviewEntry = ClearChoices.EffectDescriber.PreviewEntry;

namespace ClearChoices;

// Options with a SettlementOwner are settled by dedicated game code, not by an effect list. Only the ones whose rules
// are read here get facts; every other one says that it isn't previewed.
public static class SettlementPreviewer
{
    public static IReadOnlyList<PreviewEntry> Describe(
        string owner, WorldSnapshot world, IContentCatalog content, WorldCharacter? cast, string? eventKind, object? identity = null)
    {
        List<PreviewEntry>? known = owner.StartsWith("sect_enemy.", StringComparison.Ordinal)
            ? SectEnemy(owner, world, cast)
            : Door(owner, world, content, cast, eventKind, identity);
        return known ?? new List<PreviewEntry> { NotPreviewed() };
    }

    public static PreviewEntry NotPreviewed() => new(TooltipLedger.Tone.Muted,
        PreviewText.L("未预览", "Not previewed"),
        PreviewText.L("此项由游戏专门结算，本模组不作推测", "Settled by its own game rules; this mod won't guess"));

    private static List<PreviewEntry>? Door(
        string owner, WorldSnapshot world, IContentCatalog content, WorldCharacter? cast, string? eventKind, object? identity)
    {
        WorldCharacter me = world.PlayerCharacter;
        string npc = cast != null ? PreviewText.NpcName(cast.Profile.Name) : PreviewText.L("对方", "Target");
        switch (owner)
        {
            case "debt.pay_in_full" when cast != null:
            {
                int owed = new DebtService().OwedBy(world.ContractList, me.PersonId, cast.PersonId);
                return owed > 0 ? Rows(Stones(me, -owed), Plain(PreviewText.L("债务", "Debt"), PreviewText.L("两清", "Settled"))) : null;
            }
            case "debt.refuse":
            {
                LendingModelDefinition lending = content.LendingModel;
                return Rows(
                    Loss(PreviewText.L($"好感 · {npc}", $"Affinity · {npc}"), PreviewText.L(
                        $"{PreviewText.Signed(lending.RefusedCollectionAffinity)} 并结下大仇；同一笔债再次赖账 {PreviewText.Signed(lending.OverdueAffinityPerMonth)}",
                        $"{PreviewText.Signed(lending.RefusedCollectionAffinity)} and a heavy feud; refusing the same debt again {PreviewText.Signed(lending.OverdueAffinityPerMonth)}")),
                    Loss(PreviewText.L("债务", "Debt"), PreviewText.L("仍然欠着", "Still owed")),
                    Loss(PreviewText.L("若对方境界不低于你", "If their realm is at least yours"), PreviewText.L("可能当场动手", "They may attack on the spot")));
            }
            case "debt.strike":
                return Rows(Fight(npc));
            case "ransom.take":
                return Rows(
                    Gain(PreviewText.L("灵石", "Spirit Stones"), PreviewText.L("你收到赎金", "You receive the ransom")),
                    Plain(PreviewText.L("人质", "Hostage"), PreviewText.L("获释", "Freed")));
            case "vendetta.stand_and_fight":
            case "vendetta.fighting_retreat":
            {
                var rows = Rows(Fight(npc));
                if (eventKind == "ransom_at_door")
                {
                    rows.Add(Loss(PreviewText.L("若未打赢", "If you don't win"), PreviewText.L("人质会被领走", "The hostage is taken back")));
                }
                return rows;
            }
            case "loan.lend" when cast != null && AidVisitService.AskOf(cast, content, world.ContractList) is > 0 and int ask:
            {
                WorldDate due = world.CurrentDate.AdvanceDays(content.LendingModel.TermDays);
                return Rows(Stones(me, -ask), Plain(PreviewText.L("约定归还", "Repayment due"), PreviewText.L(
                    $"{content.LendingModel.RepaymentOf(ask)} 灵石 · {due.Year}年{due.Month}月{due.Day}日（对方可能赖账）",
                    $"{content.LendingModel.RepaymentOf(ask)} stones by {due.Year}-{due.Month}-{due.Day} (borrowers can default)")));
            }
            case "loan.give" when cast != null && AidVisitService.AskOf(cast, content, world.ContractList) is > 0 and int gift:
                return Rows(Stones(me, -gift), Gain(PreviewText.L("人情", "Favour"), PreviewText.L($"{npc} 欠你一份情", $"{npc} owes you one")));
            case "loanrepay.receive" or "loanrepay.waive" when cast != null:
            {
                ContractState? loan = AidVisitService.OwedBy(world, cast.PersonId);
                int due = loan == null ? 0 : ContractService.SlotOf(loan, "#repay")?.Quantity ?? 0;
                if (loan == null || due <= 0) return null;
                // Someone squaring up insists on paying the interest as well.
                bool squares = AidVisitService.SquaredLoanOf(world, cast) != null;
                int principal = ContractService.SlotOf(loan, "#principal")?.Quantity ?? due;
                var rows = Rows(
                    Stones(me, owner == "loanrepay.waive" && !squares ? Math.Min(principal, due) : due),
                    Plain(PreviewText.L("借约", "Loan"), PreviewText.L("了结", "Closed")));
                if (squares)
                {
                    int gift = Math.Max(1, principal * 10 / 100);
                    rows.Add(Gain(PreviewText.L("谢礼", "Thank-you gift"), PreviewText.L($"若对方付得起，另加 {gift} 灵石", $"{gift} more stones if they can afford it")));
                }
                // Whether the visitor has the money isn't shown to the player.
                rows.Add(Muted(PreviewText.L("若对方灵石不够", "If they can't pay in full"), PreviewText.L("分文不付，借约仍在", "They pay nothing and the loan stays open")));
                return rows;
            }
            case "kin_intrusion.deter":
                return Rows(Gain(PreviewText.L("不动手", "No fight"), PreviewText.L($"{npc} 被吓退", $"{npc} backs off")));
            case "kin_intrusion.fight":
                return Rows(Fight(npc));
            case "kin_intrusion.leave" when cast != null && SeizedKin(identity, world, cast) is { } victim:
                return Rows(Loss(PreviewText.L("掳走", "Abduction"), PreviewText.L(
                    $"{victim} 会被扣下；若有人看护，则看能否挡下", $"{victim} is taken hostage, unless a guard can stop it")));
            case "kin_intrusion.leave":
            case "kin_beast_attack.leave":
                return Rows(Muted(PreviewText.L("结果", "Result"), PreviewText.L("看运气，无法预知", "Left to chance; can't be known in advance")));
            case "kin_beast_attack.help":
                return Rows(Fight(PreviewText.L("来袭妖兽", "The attacking beast")));
            case "garrison_raid.meet":
            case "escort_ambush.meet":
                return Rows(Fight(PreviewText.L("来敌", "The attackers")));
            default:
                return null;
        }
    }

    // Someone who can't reach their real enemy takes the relative without any roll; the other kinds of intrusion are rolled.
    private static string? SeizedKin(object? identity, WorldSnapshot world, WorldCharacter culprit) =>
        identity is PendingKinIntrusion { Kind: KinIntrusionKind.DisplacedHostage } pending && !culprit.Wounds.Any(w => w.LaysUp)
        && world.PersonById(pending.VictimId) is { } victim ? PreviewText.NpcName(victim.Profile.Name) : null;

    // Public-enemy orders don't exist before 2.3.0; kept apart so an older game never has to load these members.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static List<PreviewEntry>? SectEnemy(string owner, WorldSnapshot world, WorldCharacter? leader)
    {
        WorldCharacter me = world.PlayerCharacter;
        OrganizationState? sect = world.Organizations?.FirstOrDefault(org =>
            leader != null && org.Id == MembershipTags.Of(leader, world.Organizations).OrganizationId);
        SectBloodDebt? debt = sect == null ? null : SectPublicEnemyService.Debt(sect, me.PersonId);
        if (sect == null || debt == null)
        {
            return null;
        }
        string orderLabel = PreviewText.L("公敌告示", "Public-enemy order");
        switch (owner)
        {
            case "sect_enemy.pay":
            {
                int price = SectPublicEnemyService.Price(world, sect.Id);
                if (price > 0 && sect.TreasuryStones > int.MaxValue - price)
                {
                    return Rows(
                        Loss(PreviewText.L("赔付", "Payment"), PreviewText.L("公库已满，宗门收不下，不扣灵石", "Refused: the sect's treasury is full. You keep your stones")),
                        Loss(orderLabel, PreviewText.L("仍在", "Stays")));
                }
                return price > 0 ? Rows(Stones(me, -price), Gain(orderLabel, PreviewText.L("撤销", "Lifted"))) : null;
            }
            case "sect_enemy.back":
                return Rows(
                    Gain(PreviewText.L("追缉", "Pursuit"), PreviewText.L(
                        $"说项仍有效时暂停，最长 {SectPublicEnemyService.BackingMonths} 个月", $"Paused while the backing stands, up to {SectPublicEnemyService.BackingMonths} months")),
                    Loss(orderLabel, PreviewText.L("仍在，山门仍不许领俸、换物、接差事", "Stays; the sect still bars pay, exchange and errands")));
            case "sect_enemy.fight":
            {
                int left = SectPublicEnemyService.EnforcementThreshold - debt.EnforcementWins - 1;
                return Rows(
                    Fight(PreviewText.NpcName(leader!.Profile.Name)),
                    Gain(PreviewText.L("若全数击败、无人逃脱", "If you defeat them all and none flee"), left <= 0
                        ? PreviewText.L("告示撤销", "The order is lifted")
                        : PreviewText.L($"再击退 {left} 拨即撤令", $"{left} more squad(s) to beat before the order is lifted")),
                    Plain(PreviewText.L("执法弟子前后死满两人", "Once two enforcers have died"), PreviewText.L(
                        "若告示尚未撤销，宗门不再派人，但告示与限制仍在", "If the order hasn't been lifted, the sect sends no more, but the order and its limits stay")));
            }
            case "sect_enemy.retreat":
                return Rows(
                    Fight(PreviewText.NpcName(leader!.Profile.Name)),
                    Loss(orderLabel, PreviewText.L("仍在，打赢也不算击退", "Stays; winning this way doesn't count")));
            default:
                return null;
        }
    }

    private static List<PreviewEntry> Rows(params PreviewEntry[] rows) => rows.ToList();

    private static PreviewEntry Stones(WorldCharacter me, int delta)
    {
        int after = me.SpiritStones + delta;
        string tail = after < 0 ? PreviewText.L("不足", "insufficient") : $"{me.SpiritStones} → {after}";
        return new PreviewEntry(delta >= 0 ? TooltipLedger.Tone.Gain : TooltipLedger.Tone.Loss,
            PreviewText.L("灵石", "Spirit Stones"), $"{PreviewText.Signed(delta)} ({tail})");
    }

    private static PreviewEntry Fight(string foe) => Loss(PreviewText.L("触发战斗", "Combat"), foe);
    private static PreviewEntry Gain(string label, string value) => new(TooltipLedger.Tone.Gain, label, value);
    private static PreviewEntry Loss(string label, string value) => new(TooltipLedger.Tone.Loss, label, value);
    private static PreviewEntry Plain(string label, string value) => new(TooltipLedger.Tone.Plain, label, value);
    private static PreviewEntry Muted(string label, string value) => new(TooltipLedger.Tone.Muted, label, value);
}

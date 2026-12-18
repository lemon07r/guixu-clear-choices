using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Xgame.Application.Beasts;
using Xgame.Application.Contracts;
using Xgame.Application.Cultivation;
using Xgame.Application.Effects;
using Xgame.Application.Items;
using Xgame.Application.Society;
using Xgame.Application.World;
using Xgame.Domain.Characters;
using Xgame.Domain.Content;
using Xgame.Domain.Cultivation;
using Xgame.Domain.Society;
using Xgame.Domain.World;
using Xgame.GodotPresentation.Ui;

namespace ClearChoices;

public static class EffectDescriber
{
    public sealed record PreviewEntry(TooltipLedger.Tone Tone, string Label, string Value, bool IsHidden = false);

    public static List<PreviewEntry> DescribeEffects(
        WorldSnapshot world,
        IContentCatalog content,
        IReadOnlyList<EffectInstruction> effects,
        WorldCharacter? cast,
        EventTemplateDefinition? template,
        LootContainerDefinition? lootContainer,
        string? settlementOwner,
        bool showHidden,
        bool roadRewardScaling)
    {
        var entries = new List<PreviewEntry>();
        WorldCharacter player = world.PlayerCharacter;
        bool hasCast = cast != null && (template?.HasCast ?? true);
        bool departs = template != null && (RoadEventCasts.IsDeparted(template.Cast) || RoadEventCasts.DiesAfter(template.Cast));

        foreach (EffectInstruction eff in effects)
        {
            // When a loot container is present, ItemGrant for the body item is handled by LootContainerService.
            if (lootContainer != null && eff.Type == EffectType.ItemGrant)
            {
                continue;
            }

            if (!hasCast && eff.IsCastEffect && eff.Type != EffectType.CastPay)
            {
                continue;
            }

            switch (eff.Type)
            {
                case EffectType.MoodDelta:
                {
                    int actual = EffectSettlementService.MoodDeltaAfterComposure(player, eff.Amount);
                    entries.Add(new PreviewEntry(
                        actual >= 0 ? TooltipLedger.Tone.Gain : TooltipLedger.Tone.Loss,
                        PreviewText.L("心境", "Mood"),
                        $"{PreviewText.Signed(actual)} ({player.Mood} → {Math.Clamp(player.Mood + actual, 0, 100)})"));
                    break;
                }
                case EffectType.SpiritStonesDelta:
                {
                    bool shortStones = player.SpiritStones + eff.Amount < 0;
                    entries.Add(new PreviewEntry(
                        eff.Amount >= 0 ? TooltipLedger.Tone.Gain : TooltipLedger.Tone.Loss,
                        PreviewText.L("灵石", "Spirit Stones"),
                        shortStones
                            ? $"{PreviewText.Signed(eff.Amount)} ({PreviewText.L("不足", "insufficient")})"
                            : PreviewText.Signed(eff.Amount)));
                    break;
                }
                case EffectType.ItemGrant:
                {
                    string itemId = roadRewardScaling ? RoadEventRules.RewardFor(eff.ItemId, player, content) : eff.ItemId;
                    string name = PreviewText.ItemName(content, itemId);
                    bool canCarry = EffectSettlementService.CanCarry(content, player, itemId);
                    string val = canCarry
                        ? $"+×{eff.Amount}"
                        : $"+×{eff.Amount} ({PreviewText.L("行囊已满", "Pack full")})";
                    entries.Add(new PreviewEntry(canCarry ? TooltipLedger.Tone.Gain : TooltipLedger.Tone.Muted, name, val));
                    break;
                }
                case EffectType.ItemRemove:
                {
                    string name = PreviewText.ItemName(content, eff.ItemId);
                    int held = ItemOperations.CountOf(player, eff.ItemId);
                    string val = held >= eff.Amount
                        ? $"−×{eff.Amount}"
                        : $"−×{eff.Amount} ({PreviewText.L($"仅{held}", $"have {held}")})";
                    entries.Add(new PreviewEntry(TooltipLedger.Tone.Loss, name, val));
                    break;
                }
                case EffectType.ItemRemoveEntry:
                {
                    ItemStack? stack = player.Items.FirstOrDefault(s => s.EntryId == eff.EntryId);
                    string itemId = stack?.ItemId ?? eff.ItemId;
                    string name = PreviewText.ItemName(content, itemId);
                    int qty = eff.Amount > 0 ? eff.Amount : (stack?.Quantity ?? 1);
                    entries.Add(new PreviewEntry(TooltipLedger.Tone.Loss, name, $"−×{qty}"));
                    break;
                }
                case EffectType.VitalityToll:
                {
                    int before = VitalsModel.CurrentVitality(player, content.CultivationModel, content.CultivationMethods);
                    int after = VitalsModel.CurrentVitality(
                        VitalsModel.TakeToll(player, content.CultivationModel, eff.Amount, content.CultivationMethods).Person,
                        content.CultivationModel, content.CultivationMethods);
                    int delta = after - before;
                    string pct = (eff.Amount / 10.0).ToString("0.#", CultureInfo.InvariantCulture);
                    entries.Add(new PreviewEntry(
                        TooltipLedger.Tone.Loss,
                        PreviewText.L("气血", "Vitality"),
                        delta < 0 ? $"−{pct}% ({delta} HP)" : $"−{pct}%"));
                    break;
                }
                case EffectType.DaysSpent:
                {
                    entries.Add(new PreviewEntry(
                        TooltipLedger.Tone.Plain,
                        PreviewText.L("耗时", "Time"),
                        PreviewText.L($"+{eff.Amount} 日", eff.Amount == 1 ? "+1 day" : $"+{eff.Amount} days")));
                    break;
                }
                case EffectType.LifespanDelta:
                {
                    entries.Add(new PreviewEntry(
                        eff.Amount >= 0 ? TooltipLedger.Tone.Gain : TooltipLedger.Tone.Loss,
                        PreviewText.L("寿元", "Lifespan"),
                        PreviewText.L($"{PreviewText.Signed(eff.Amount)} 年", $"{PreviewText.Signed(eff.Amount)} yr")));
                    break;
                }
                case EffectType.KarmaRecord:
                {
                    int scaled = KarmaLedger.Scaled(player.PersonId, eff.Amount);
                    if (scaled != 0)
                    {
                        string reason = string.IsNullOrEmpty(eff.Source) ? "" : $" ({PreviewText.T(eff.Source)})";
                        entries.Add(new PreviewEntry(
                            scaled > 0 ? TooltipLedger.Tone.Loss : TooltipLedger.Tone.Gain,
                            PreviewText.L("业力", "Karma"),
                            $"{PreviewText.Signed(scaled)}{reason}"));
                    }
                    break;
                }
                case EffectType.CastFavour:
                case EffectType.CastGrudge:
                {
                    bool isFavour = eff.Type == EffectType.CastFavour;
                    int delta = isFavour ? eff.Amount : -eff.Amount;
                    string npc = cast != null ? PreviewText.NpcName(cast.Profile.Name) : PreviewText.L("对方", "Target");
                    int rippleCount = cast != null ? CountStanceRipple(world, content, cast, departs) : 0;
                    string ripple = showHidden && rippleCount > 0
                        ? (isFavour
                            ? PreviewText.L($" (波及 {rippleCount} 人)", $" ({rippleCount} in circle)")
                            : (Math.Abs(delta) >= 100
                                ? PreviewText.L($" (波及 {rippleCount} 人·结仇)", $" ({rippleCount} in circle, enmity)")
                                : PreviewText.L($" (波及 {rippleCount} 人)", $" ({rippleCount} in circle)")))
                        : (cast != null && rippleCount == 0 ? PreviewText.L(" (无亲故可记)", " (no witness)") : "");

                    entries.Add(new PreviewEntry(
                        isFavour ? TooltipLedger.Tone.Gain : TooltipLedger.Tone.Loss,
                        isFavour ? PreviewText.L($"记恩 · {npc}", $"Favour · {npc}") : PreviewText.L($"结怨 · {npc}", $"Grudge · {npc}"),
                        $"{PreviewText.Signed(delta)}{ripple}"));
                    break;
                }
                case EffectType.CastPay:
                {
                    if (!hasCast)
                    {
                        int amt = eff.PaysShare ? CastPayScopes.ShareOf(player.SpiritStones, eff.Amount) : eff.Amount;
                        entries.Add(new PreviewEntry(TooltipLedger.Tone.Loss, PreviewText.L("灵石", "Spirit Stones"), $"−{amt}"));
                    }
                    else
                    {
                        int amt = eff.PaysShare ? CastPayScopes.ShareOf(player.SpiritStones, eff.Amount) : eff.Amount;
                        string npc = PreviewText.NpcName(cast!.Profile.Name);
                        entries.Add(new PreviewEntry(
                            amt > 0 ? TooltipLedger.Tone.Loss : TooltipLedger.Tone.Muted,
                            PreviewText.L($"付予 {npc}", $"Pay {npc}"),
                            amt > 0 ? $"−{amt} {PreviewText.L("灵石", "stones")}" : PreviewText.L("无灵石可付", "0 stones")));
                    }
                    break;
                }
                case EffectType.CastHandover:
                {
                    if (cast == null) break;
                    string npc = PreviewText.NpcName(cast.Profile.Name);
                    if (eff.Scope == "stones")
                    {
                        int gain = (int)((long)cast.SpiritStones * eff.Amount / 100);
                        entries.Add(new PreviewEntry(
                            gain > 0 ? TooltipLedger.Tone.Gain : TooltipLedger.Tone.Muted,
                            PreviewText.L($"灵石 ({npc})", $"Stones ({npc})"),
                            gain > 0 ? $"+{gain}" : PreviewText.L("对方身无灵石", "None")));
                    }
                    else if (eff.Scope == "pack")
                    {
                        ItemStack[] loot = RoadRobberyService.LooseValuables(cast, content).Take(eff.Amount).ToArray();
                        if (loot.Length == 0)
                        {
                            entries.Add(new PreviewEntry(TooltipLedger.Tone.Muted, PreviewText.L($"索物 ({npc})", $"Pack ({npc})"), PreviewText.L("行囊空空", "Empty")));
                        }
                        else
                        {
                            foreach (ItemStack stack in loot)
                            {
                                entries.Add(new PreviewEntry(TooltipLedger.Tone.Gain, PreviewText.ItemName(content, stack.ItemId), $"+×{stack.Quantity}"));
                            }
                        }
                    }
                    else
                    {
                        string? methodBook = FindHandoverMethodBookName(content, player, cast);
                        entries.Add(new PreviewEntry(
                            methodBook != null ? TooltipLedger.Tone.Gain : TooltipLedger.Tone.Muted,
                            PreviewText.L($"功法 ({npc})", $"Method ({npc})"),
                            methodBook != null ? methodBook : PreviewText.L("你已掌握其功法", "Already known")));
                    }
                    break;
                }
                case EffectType.CastBury:
                {
                    string npc = cast != null ? PreviewText.NpcName(cast.Profile.Name) : PreviewText.L("遗体", "Corpse");
                    entries.Add(new PreviewEntry(TooltipLedger.Tone.Plain, PreviewText.L("收殓", "Bury"), npc));
                    break;
                }
                case EffectType.QiyuClue:
                {
                    string title = PreviewText.T(MainlineService.QiyuOf(content, eff.Source)?.Title ?? eff.Source);
                    bool known = MainlineService.QiyuStarted(world, eff.Source);
                    entries.Add(new PreviewEntry(
                        known ? TooltipLedger.Tone.Muted : TooltipLedger.Tone.Gain,
                        PreviewText.L("奇遇线索", "Qiyu Clue"),
                        known ? $"{title} ({PreviewText.L("已记录", "known")})" : title));
                    break;
                }
                case EffectType.TrackPractice:
                {
                    var (_, absorbed) = TrackPractice.Credit(player, eff.Scope, eff.Amount, content.CultivationModel);
                    string label = eff.Scope == "body" ? PreviewText.L("炼体进度", "Body Practice") : PreviewText.L("炼神进度", "Spirit Practice");
                    entries.Add(new PreviewEntry(
                        absorbed >= 0.5 ? TooltipLedger.Tone.Gain : TooltipLedger.Tone.Muted,
                        label,
                        absorbed >= 0.5 ? $"+{Math.Round(absorbed)}" : PreviewText.L("已达境界极处", "At realm cap")));
                    break;
                }
                case EffectType.BeastSpoilsGrant:
                {
                    entries.Add(new PreviewEntry(
                        TooltipLedger.Tone.Gain,
                        PreviewText.L("兽材", "Beast Spoils"),
                        $"+×{eff.Amount}"));
                    break;
                }
                case EffectType.PermanentGrant:
                {
                    EffectDefinition? def = content.Effects.Find(eff.Source);
                    string name = def != null ? PreviewText.T(def.DisplayName) : eff.Source;
                    bool has = def != null && ItemUseService.HasPermanent(player, def);
                    entries.Add(new PreviewEntry(
                        has ? TooltipLedger.Tone.Muted : TooltipLedger.Tone.Gain,
                        PreviewText.L("永久心得", "Permanent"),
                        has ? $"{name} ({PreviewText.L("已有", "owned")})" : name));
                    break;
                }
                case EffectType.TimedStatus:
                {
                    EffectDefinition? def = content.Effects.Find(eff.Source);
                    string name = def != null ? PreviewText.T(def.DisplayName) : eff.Source;
                    int days = def?.DurationDays ?? 0;
                    entries.Add(new PreviewEntry(
                        TooltipLedger.Tone.Plain,
                        PreviewText.L("限时状态", "Timed Status"),
                        days > 0 ? PreviewText.L($"{name} ({days} 日)", $"{name} ({days}d)") : name));
                    break;
                }
                case EffectType.LearnBook:
                {
                    MethodBookDefinition? book = content.MethodBooks.Find(eff.BookId);
                    string title = book != null ? PreviewText.T(book.Title) : eff.BookId;
                    entries.Add(new PreviewEntry(TooltipLedger.Tone.Gain, PreviewText.L("习得功法", "Learn Method"), title));
                    break;
                }
                case EffectType.GrantFortune:
                {
                    AffixEntry? affix = content.Affixes.EntryById(eff.FortuneId);
                    string name = affix != null ? PreviewText.T(affix.Name) : eff.FortuneId;
                    bool holds = affix != null && RealmFormService.Holds(player, affix.Id, content.CharacterFortunePool);
                    entries.Add(new PreviewEntry(
                        holds ? TooltipLedger.Tone.Muted : TooltipLedger.Tone.Gain,
                        PreviewText.L("后天气运", "Fortune"),
                        holds ? $"{name} ({PreviewText.L("已有", "owned")})" : name));
                    break;
                }
                case EffectType.AffinityShift:
                {
                    string targetId = !string.IsNullOrEmpty(eff.PersonId) ? eff.PersonId : (cast?.PersonId ?? "");
                    WorldCharacter? target = !string.IsNullOrEmpty(targetId) ? world.PersonById(targetId) : null;
                    string npc = target != null ? PreviewText.NpcName(target.Profile.Name) : targetId;
                    entries.Add(new PreviewEntry(
                        eff.Amount >= 0 ? TooltipLedger.Tone.Gain : TooltipLedger.Tone.Loss,
                        PreviewText.L($"好感 · {npc}", $"Affinity · {npc}"),
                        PreviewText.Signed(eff.Amount)));
                    break;
                }
                case EffectType.VarSet:
                case EffectType.VarAdd:
                {
                    if (showHidden)
                    {
                        string op = eff.Type == EffectType.VarSet ? $"= {eff.Amount}" : PreviewText.Signed(eff.Amount);
                        entries.Add(new PreviewEntry(TooltipLedger.Tone.Muted, PreviewText.L("隐藏变量", "Hidden Var"), $"{eff.Key} {op}", IsHidden: true));
                    }
                    break;
                }
                case EffectType.EventChain:
                {
                    if (showHidden)
                    {
                        EventTemplateDefinition? next = content.Events.ForKind(eff.EventKind);
                        string title = next != null ? PreviewText.T(next.Title) : eff.EventKind;
                        string when = eff.At == "now"
                            ? PreviewText.L("立即触发", "immediate")
                            : PreviewText.L($"{Math.Max(0, eff.Amount)} 日后", $"in {Math.Max(0, eff.Amount)}d");
                        entries.Add(new PreviewEntry(TooltipLedger.Tone.Muted, PreviewText.L("后续事件", "Follow-up"), $"{title} ({when})", IsHidden: true));
                    }
                    break;
                }
                case EffectType.Fight:
                {
                    string foe = !string.IsNullOrEmpty(eff.SpeciesId)
                        ? PreviewText.T(content.BeastCatalog.Species.FirstOrDefault(s => s.Id == eff.SpeciesId)?.Name ?? eff.SpeciesId)
                        : (cast != null ? PreviewText.NpcName(cast.Profile.Name) : PreviewText.L("敌手", "Opponent"));
                    entries.Add(new PreviewEntry(TooltipLedger.Tone.Loss, PreviewText.L("触发战斗", "Combat"), foe));
                    break;
                }
                case EffectType.ObjectiveSet:
                case EffectType.ObjectiveClear:
                {
                    if (showHidden)
                    {
                        entries.Add(new PreviewEntry(
                            TooltipLedger.Tone.Muted,
                            eff.Type == EffectType.ObjectiveSet ? PreviewText.L("目标更新", "Objective +") : PreviewText.L("目标清除", "Objective −"),
                            eff.Key,
                            IsHidden: true));
                    }
                    break;
                }
                case EffectType.NewsLine:
                {
                    if (showHidden)
                    {
                        entries.Add(new PreviewEntry(TooltipLedger.Tone.Muted, PreviewText.L("江湖传闻", "World News"), PreviewText.L("产生传闻记录", "Recorded"), IsHidden: true));
                    }
                    break;
                }
                case EffectType.RelationEstablish:
                case EffectType.RelationRelease:
                {
                    // Mirrors EffectSettlementService.ApplyRelation: subject = personId (or the event cast);
                    // without otherPersonId the pair is player→subject, with it subject→other. The tie kind is
                    // written from the "from" side (mentor = from is to's mentor); reverse swaps the pair and
                    // both only adds the mirrored edge for one-way ties.
                    bool establish = eff.Type == EffectType.RelationEstablish;
                    bool paired = !string.IsNullOrEmpty(eff.OtherPersonId);
                    string subjectId = !string.IsNullOrEmpty(eff.PersonId) ? eff.PersonId : (cast?.PersonId ?? "");
                    string fromId = paired ? subjectId : player.PersonId;
                    string toId = paired ? eff.OtherPersonId : subjectId;
                    if (eff.Direction == AppointedTieDefinition.DirReverse)
                    {
                        (fromId, toId) = (toId, fromId);
                    }
                    bool mutual = eff.Direction == AppointedTieDefinition.DirBoth && AppointedTieDefinition.IsOneWay(eff.Scope);
                    string NameFor(string pid) => string.Equals(pid, player.PersonId, StringComparison.Ordinal)
                        ? PreviewText.L("你", "You")
                        : (world.PersonById(pid) is WorldCharacter p ? PreviewText.NpcName(p.Profile.Name) : pid);
                    string roleZh = AppointedTieDefinition.Labels.FirstOrDefault(row => row.Key == eff.Scope).Label ?? "";
                    string role = roleZh.Length > 0 ? PreviewText.T(roleZh) : eff.Scope;
                    string desc = string.IsNullOrEmpty(fromId) || string.IsNullOrEmpty(toId)
                        ? role
                        : PreviewText.L(
                            $"{NameFor(fromId)}{(mutual ? " ↔ " : " → ")}{NameFor(toId)}：{role}",
                            $"{NameFor(fromId)}{(mutual ? " ↔ " : " → ")}{NameFor(toId)}: {role}");
                    entries.Add(new PreviewEntry(
                        establish ? TooltipLedger.Tone.Gain : TooltipLedger.Tone.Loss,
                        establish ? PreviewText.L("立下名分", "Establish Tie") : PreviewText.L("解除名分", "Release Tie"),
                        desc));
                    break;
                }
            }
        }

        if (lootContainer != null)
        {
            string bodyName = PreviewText.ItemName(content, lootContainer.BodyItemId);
            entries.Add(new PreviewEntry(
                TooltipLedger.Tone.Gain,
                PreviewText.L("战利袋/遗物", "Loot Container"),
                $"{bodyName} + {PreviewText.L("随机掉落", "random loot")}"));
        }

        DescribeSettlementOwner(settlementOwner, cast, entries);
        return entries;
    }

    private static void DescribeSettlementOwner(string? owner, WorldCharacter? cast, List<PreviewEntry> entries)
    {
        if (string.IsNullOrEmpty(owner))
        {
            return;
        }
        string npc = cast != null ? PreviewText.NpcName(cast.Profile.Name) : PreviewText.L("对方", "Target");
        switch (owner)
        {
            case "road.robbery_fight":
                entries.Add(new PreviewEntry(TooltipLedger.Tone.Loss, PreviewText.L("触发战斗", "Combat"), npc));
                break;
            case "road.wanted_strike":
                entries.Add(new PreviewEntry(
                    cast?.IsAlive == true ? TooltipLedger.Tone.Loss : TooltipLedger.Tone.Muted,
                    PreviewText.L("出手缉拿", "Assault Target"),
                    cast?.IsAlive == true ? npc : PreviewText.L("目标已离去", "Target gone")));
                break;
            case "debt.pay_in_full":
                entries.Add(new PreviewEntry(TooltipLedger.Tone.Plain, PreviewText.L("清偿债务", "Repay Debt"), PreviewText.L("结清欠款", "Settled in full")));
                break;
            case "debt.refuse":
                entries.Add(new PreviewEntry(TooltipLedger.Tone.Loss, PreviewText.L("赖账", "Refuse Debt"), PreviewText.L("好感大降 / 可能翻脸", "Severe relationship penalty")));
                break;
            case "debt.strike":
                entries.Add(new PreviewEntry(TooltipLedger.Tone.Loss, PreviewText.L("翻脸动手", "Attack Creditor"), npc));
                break;
            case "ransom.take":
                entries.Add(new PreviewEntry(TooltipLedger.Tone.Loss, PreviewText.L("赎回人质", "Pay Ransom"), PreviewText.L("交付灵石赎人", "Pay stones to free hostage")));
                break;
            case "vendetta.stand_and_fight":
            case "vendetta.fighting_retreat":
            case "vendetta.rally_companions":
            case "vendetta.sue_for_peace":
                entries.Add(new PreviewEntry(TooltipLedger.Tone.Loss, PreviewText.L("寻仇交锋", "Vendetta"), PreviewText.L("进入寻仇结算/战斗", "Resolves vendetta encounter")));
                break;
            default:
            {
                string family = owner.Split('.')[0];
                (TooltipLedger.Tone tone, string label, string desc) = family switch
                {
                    "garrison_raid" => (TooltipLedger.Tone.Loss, PreviewText.L("驻守遇袭", "Garrison Raid"), PreviewText.L("触发驻守交锋或退让结算", "Resolves garrison raid")),
                    "escort_ambush" => (TooltipLedger.Tone.Loss, PreviewText.L("护送遇伏", "Escort Ambush"), PreviewText.L("触发护送劫道结算", "Resolves escort ambush")),
                    "loan" or "itemloan" => (TooltipLedger.Tone.Plain, PreviewText.L("借贷往来", "Loan"), PreviewText.L("结算灵石或物品借贷", "Resolves loan/item request")),
                    "visit" or "seclusion_guest" or "dengxu_call" => (TooltipLedger.Tone.Plain, PreviewText.L("登门拜访", "Visitor"), PreviewText.L("触发来访互动与关系结算", "Resolves visitor interaction")),
                    "confess" or "tryst" => (TooltipLedger.Tone.Plain, PreviewText.L("情缘互动", "Romance"), PreviewText.L("影响双方情缘关系", "Affects romantic bond")),
                    "befriend" or "recruit" or "fawn" or "farewell" or "kin" => (TooltipLedger.Tone.Plain, PreviewText.L("社交结算", "Social"), PreviewText.L("影响好感、同门或家族关系", "Affects affinity or social ties")),
                    "entrust" or "rescue" or "caught" or "showdown" or "grievance" => (TooltipLedger.Tone.Plain, PreviewText.L("事件结算", "Outcome"), PreviewText.L("触发专属剧情与关系结算", "Resolves custom encounter")),
                    _ => (TooltipLedger.Tone.Plain, string.Empty, string.Empty)
                };
                if (!string.IsNullOrEmpty(label))
                {
                    entries.Add(new PreviewEntry(tone, label, desc));
                }
                break;
            }
        }
    }

    private static int CountStanceRipple(WorldSnapshot world, IContentCatalog content, WorldCharacter cast, bool departs)
    {
        int count = (!departs && cast.IsAlive) ? 1 : 0;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        if (count > 0) seen.Add(cast.PersonId);
        foreach (string id in CloseTieRules.CircleOf(world, cast))
        {
            WorldCharacter? p = world.PersonById(id);
            if (p != null && p.IsAlive && id != world.PlayerPersonId && seen.Add(id))
            {
                count++;
            }
        }
        MembershipTag tag = MembershipTags.Of(cast, world.Organizations);
        if (tag.Kind == "sect")
        {
            OrganizationState? org = world.Organizations?.FirstOrDefault(o => o.Id == tag.OrganizationId);
            OrganizationKindDefinition? kind = org != null ? content.OrganizationModel.KindOf(org.Kind) : null;
            if (org != null && kind != null)
            {
                WorldCharacter? leader = OrganizationService.LeaderOf(org, kind, world.Characters);
                if (leader != null && leader.IsAlive && leader.PersonId != world.PlayerPersonId && seen.Add(leader.PersonId))
                {
                    count++;
                }
            }
        }
        return count;
    }

    private static string? FindHandoverMethodBookName(IContentCatalog content, WorldCharacter player, WorldCharacter cast)
    {
        string? methodId = new[] { cast.CultivationMethodId, cast.BodyMethodId, cast.SpiritMethodId }
            .FirstOrDefault(id => !string.IsNullOrEmpty(id) && !KnowsOrCarries(content, player, id) && HandcopyOf(content, id) != null);
        if (methodId == null)
        {
            return null;
        }
        ItemDefinition? item = HandcopyOf(content, methodId);
        return item != null ? PreviewText.T(item.DisplayName) : null;
    }

    private static bool KnowsOrCarries(IContentCatalog content, WorldCharacter player, string methodId)
    {
        return player.CultivationMethodId == methodId
            || player.BodyMethodId == methodId
            || player.SpiritMethodId == methodId
            || (player.ShelvedMethods ?? Array.Empty<ShelvedMethod>()).Any(s => s.MethodId == methodId)
            || player.Items.Any(s => content.Items.Find(s.ItemId)?.Knowledge?.MethodId == methodId);
    }

    private static ItemDefinition? HandcopyOf(IContentCatalog content, string methodId)
    {
        ItemDefinition[] candidates = content.Items.All
            .Where(item => item.Knowledge?.MethodId == methodId && BookGrades.Of(item).HasValue)
            .OrderBy(item => item.Id, StringComparer.Ordinal)
            .ToArray();
        return candidates.FirstOrDefault(item => BookGrades.Of(item) == RecipeBookGrade.Earth) ?? candidates.FirstOrDefault();
    }
}

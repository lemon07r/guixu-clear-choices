using System;
using System.Collections.Generic;
using System.Linq;
using Xgame.Application.Contracts;
using Xgame.Application.Items;
using Xgame.Domain.Content;
using Xgame.Domain.World;
using Xgame.GodotPresentation.Ui;

namespace ClearChoices;

public static class ItemPreviewBuilder
{
    public sealed record ItemQuickPreview(
        string ItemId,
        string Title,
        string Subtitle,
        string Body,
        string Footer,
        bool Recognized);

    public static ItemQuickPreview? Build(
        IContentCatalog content,
        WorldSnapshot? world,
        string itemId,
        bool revealUnknown)
    {
        if (string.IsNullOrWhiteSpace(itemId))
        {
            return null;
        }
        ItemDefinition? def = content.Items.Find(itemId);
        if (def == null)
        {
            return null;
        }

        bool recognized = revealUnknown || world == null || ItemCodex.Recognizes(world, content, itemId);
        string title = PreviewText.T(def.DisplayName);
        if (!recognized)
        {
            return new ItemQuickPreview(
                itemId,
                title,
                PreviewText.L("未收录图鉴", "Unrecognized in Codex"),
                PreviewText.L(
                    "尚未识得此物细节。点击词条可打开图鉴，或在 F7 中开启「预览未收录图鉴物品」。",
                    "Details are veiled until recognized. Click to open Codex, or enable reveal in F7."),
                PreviewText.L("点击打开图鉴", "Click to open Codex"),
                false);
        }

        var subParts = new List<string>(3);
        if (def.ShownTier.HasValue && def.ShownTier.Value > 0)
        {
            subParts.Add(PreviewText.L($"{def.ShownTier.Value}品", $"Tier {def.ShownTier.Value}"));
        }
        if (!string.IsNullOrEmpty(def.Category))
        {
            subParts.Add(PreviewText.T(BagTaxonomy.CategoryName(def.Category)));
        }
        if (!string.IsNullOrEmpty(def.Element))
        {
            subParts.Add(PreviewText.T(CraftAffinityRules.ElementName(def.Element)));
        }
        string subtitle = string.Join(" · ", subParts);

        var lb = new PreviewText.LedgerBuilder(12);
        if (def.BaseValueStones > 0)
        {
            lb.Row(TooltipLedger.Tone.Plain, PreviewText.L("基准价值", "Base Value"),
                PreviewText.L($"{def.BaseValueStones} 灵石", $"{def.BaseValueStones} Stones"));
        }

        WorldCharacter? player = world?.PlayerCharacter;
        if (player != null)
        {
            int owned = ItemOperations.CountOf(player, itemId);
            if (owned > 0)
            {
                lb.Row(TooltipLedger.Tone.Gain, PreviewText.L("行囊持有", "In Bag"), $"×{owned}");
            }
        }

        if (def.Use?.EffectIds != null && def.Use.EffectIds.Count > 0)
        {
            foreach (string eid in def.Use.EffectIds.Take(3))
            {
                EffectDefinition? ed = content.Effects.Find(eid);
                if (ed != null)
                {
                    lb.Row(TooltipLedger.Tone.Plain, PreviewText.L("使用效果", "Use"),
                        PreviewText.T(ed.DisplayName));
                }
            }
        }

        if (player != null && PillPoolRules.Pools(def, content.Effects, content.CultivationModel))
        {
            int room = PillPoolRules.RoomOf(player, content.CultivationModel);
            lb.Row(room > 0 ? TooltipLedger.Tone.Gain : TooltipLedger.Tone.Loss,
                PreviewText.L("当前药力余量", "Pool Room"),
                PreviewText.L($"{room} 点", $"{room} pts"));
        }

        if (def.Equipment != null)
        {
            if (def.Equipment.Slots != null && def.Equipment.Slots.Count > 0)
            {
                lb.Row(TooltipLedger.Tone.Plain, PreviewText.L("装备部位", "Slot"),
                    string.Join("/", def.Equipment.Slots.Select(PreviewText.T)));
            }
            if (def.Equipment.PassiveEffectIds != null)
            {
                foreach (string eid in def.Equipment.PassiveEffectIds.Take(2))
                {
                    EffectDefinition? ed = content.Effects.Find(eid);
                    if (ed != null)
                    {
                        lb.Row(TooltipLedger.Tone.Gain, PreviewText.L("佩戴效果", "Passive"),
                            PreviewText.T(ed.DisplayName));
                    }
                }
            }
            var art = ArtifactRules.EffectOf(def);
            if (art != null)
            {
                string label = !string.IsNullOrEmpty(art.Affix) ? art.Affix : (art.Effect ?? "");
                if (!string.IsNullOrEmpty(label))
                {
                    lb.Row(TooltipLedger.Tone.Gain, PreviewText.L("法宝主效", "Artifact"), PreviewText.T(label));
                }
            }
        }

        var sources = ItemSources.Of(content, itemId);
        if (sources.Count > 0)
        {
            string srcText = string.Join(" / ", sources.Take(3).Select(SourceLabel));
            lb.Row(TooltipLedger.Tone.Muted, PreviewText.L("来源", "Sources"), srcText);
        }

        string purpose = string.IsNullOrWhiteSpace(def.Purpose) ? "" : PreviewText.T(def.Purpose).Trim();
        if (purpose.Length > 120)
        {
            purpose = purpose.Substring(0, 117) + "…";
        }
        if (purpose.Length > 0)
        {
            lb.Tail(purpose);
        }

        string body = lb.HasRows
            ? lb.Build()
            : (purpose.Length > 0 ? purpose : PreviewText.L("点击打开图鉴查看详情。", "Click to open Codex for details."));

        return new ItemQuickPreview(
            itemId,
            title,
            subtitle,
            body,
            PreviewText.L("点击打开完整图鉴", "Click to open full Codex"),
            true);
    }

    private static string SourceLabel(ItemSourceKind kind) => kind switch
    {
        ItemSourceKind.Shop => PreviewText.L("商肆", "Shop"),
        ItemSourceKind.Gather => PreviewText.L("采集", "Gather"),
        ItemSourceKind.Beast => PreviewText.L("妖兽", "Beast"),
        ItemSourceKind.Garden => PreviewText.L("灵园", "Garden"),
        ItemSourceKind.Sanctuary => PreviewText.L("洞天", "Sanctuary"),
        ItemSourceKind.Ruins => PreviewText.L("秘境", "Ruins"),
        ItemSourceKind.SectExchange => PreviewText.L("宗门兑换", "Sect"),
        ItemSourceKind.Holders => PreviewText.L("修士持有", "Holders"),
        ItemSourceKind.RelicPouch => PreviewText.L("遗物袋", "Relic Pouch"),
        ItemSourceKind.Commission => PreviewText.L("委托赏物", "Commission Reward"),
        ItemSourceKind.Auction => PreviewText.L("拍卖会", "Auction"),
        ItemSourceKind.Jinyuan => PreviewText.L("烬原兑换", "Jinyuan Exchange"),
        ItemSourceKind.StoneGamble => PreviewText.L("赌石", "Stone Gamble"),
        ItemSourceKind.GhostMarket => PreviewText.L("鬼市", "Ghost Market"),
        ItemSourceKind.Voyage => PreviewText.L("出海行船", "Sea Voyage"),
        ItemSourceKind.Discourse => PreviewText.L("论道", "Dao Discourse"),
        ItemSourceKind.Expedition => PreviewText.L("灵兽历练", "Beast Expedition"),
        _ => PreviewText.L("来源不明", "Unknown Source")
    };
}

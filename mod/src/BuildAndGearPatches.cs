using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using HarmonyLib;
using Xgame.Application.Characters;
using Xgame.Application.Contracts;
using Xgame.Domain.Content;
using Xgame.Domain.World;
using Xgame.GodotPresentation.Navigation;
using Xgame.GodotPresentation.Ui;

namespace ClearChoices;

internal static class BuildAndGearPatches
{
    private static readonly AccessTools.FieldRef<CharacterSheet, ScreenContext>? SheetContextRef =
        PatchUtil.SafeFieldRef<CharacterSheet, ScreenContext>("_context");

    private static readonly AccessTools.FieldRef<PillPoolPopup, ScreenContext>? PillContextRef =
        PatchUtil.SafeFieldRef<PillPoolPopup, ScreenContext>("_context");
    private static readonly AccessTools.FieldRef<PillPoolPopup, Label>? PillToxinRef =
        PatchUtil.SafeFieldRef<PillPoolPopup, Label>("_toxin");
    private static readonly AccessTools.FieldRef<PillPoolPopup, Label>? PillPendingRef =
        PatchUtil.SafeFieldRef<PillPoolPopup, Label>("_pending");
    private static readonly AccessTools.FieldRef<PillPoolPopup, Label>? PillRoomRef =
        PatchUtil.SafeFieldRef<PillPoolPopup, Label>("_room");

    public static void Apply(Harmony harmony)
    {
        PatchUtil.TryPatch(harmony, AccessTools.Method(typeof(FortuneTip), nameof(FortuneTip.Innate)),
            typeof(BuildAndGearPatches), postfix: nameof(AfterFortuneInnate));

        PatchUtil.TryPatch(harmony, AccessTools.Method(typeof(FortuneChoiceView), "Card"),
            typeof(BuildAndGearPatches), postfix: nameof(AfterFortuneCard));
        PatchUtil.TryPatch(harmony, AccessTools.Method(typeof(CultivationResultPanel), "FortuneCard"),
            typeof(BuildAndGearPatches), postfix: nameof(AfterFortuneButton));

        PatchUtil.TryPatch(harmony, AccessTools.Method(typeof(CharacterSheet), "BuildRoots"),
            typeof(BuildAndGearPatches), postfix: nameof(AfterSheetBuildRoots));

        PatchUtil.TryPatch(harmony, AccessTools.Method(typeof(CharacterSheet), "BuildAttributes"),
            typeof(BuildAndGearPatches), postfix: nameof(AfterSheetBuildAttributes));

        PatchUtil.TryPatch(harmony, AccessTools.Method(typeof(CharacterSheet), "BuildSpiritSense"),
            typeof(BuildAndGearPatches), postfix: nameof(AfterSheetBuildSpiritSense));

        PatchUtil.TryPatch(harmony, AccessTools.Method(typeof(ItemTooltip), "DetailsOf"),
            typeof(BuildAndGearPatches), postfix: nameof(AfterItemDetailsOf));

        PatchUtil.TryPatch(harmony, AccessTools.Method(typeof(ItemTooltip), nameof(ItemTooltip.PresentItem)),
            typeof(BuildAndGearPatches), prefix: nameof(BeforePresentItem));

        PatchUtil.TryPatch(harmony, AccessTools.Method(typeof(PillPoolPopup), "Sync"),
            typeof(BuildAndGearPatches), postfix: nameof(AfterPillPoolSync));
    }

    private static void AfterFortuneInnate(FortuneTraitDefinition trait, IContentCatalog content, ref IReadOnlyList<string> __result)
    {
        if (!ModConfig.Current.Enabled || !ModConfig.Current.ShowBuildAndGearDetails) return;
        try
        {
            var extra = BuildAndGearPreviewer.BuildInnateNotes(trait, content.CultivationModel);
            if (extra.Count == 0) return;
            var merged = __result.ToList();
            merged.AddRange(extra);
            __result = merged;
        }
        catch { }
    }

    // Only cards on offer: the character sheet lists held Fortunes with the same TipAt text, for other people too.
    private static void AfterFortuneCard(IContentCatalog content, AffixEntry entry, ref FortuneChoiceCard __result)
    {
        if (!ModConfig.Current.Enabled || !ModConfig.Current.ShowBuildAndGearDetails) return;
        try
        {
            LiveContext.TryGet(out _, out _, out WorldCharacter? player);
            string extra = BuildAndGearPreviewer.BuildAcquiredAffixNotes(entry, content.Affixes, player, content.Items);
            if (extra.Length == 0 || __result.Lines.Count == 0) return;
            __result = __result with { Lines = __result.Lines.SkipLast(1).Append(PatchUtil.MergeTooltip(__result.Lines[^1], extra)).ToArray() };
        }
        catch { }
    }

    // The button has no text of its own, so the game would title its tooltip "说明".
    private static void AfterFortuneButton(FortuneChoiceCard card, Button __result)
    {
        if (!ModConfig.Current.Enabled || !ModConfig.Current.ShowBuildAndGearDetails) return;
        try
        {
            __result.SetMeta("tooltip_title", PreviewText.T(card.Name));
        }
        catch { }
    }

    private static void AfterSheetBuildRoots(Control parent, WorldCharacter person, CharacterFortunePoolDefinition pool, bool known)
    {
        if (!ModConfig.Current.Enabled || !ModConfig.Current.ShowBuildAndGearDetails || !known) return;
        try
        {
            Control? section = parent.GetNodeOrNull<Control>("CharacterRoots");
            Control? slots = section?.GetNodeOrNull<Control>("CharacterRootSlots");
            if (slots == null) return;

            foreach (Node child in slots.GetChildren())
            {
                if (child is not Control ctrl) continue;
                string name = ctrl.Name.ToString();
                if (!name.StartsWith("CharacterRoot_", StringComparison.Ordinal)) continue;
                string id = name.Substring("CharacterRoot_".Length).Replace('_', '.');
                SpiritualRootDefinition? root = pool.SpiritualRoots.FirstOrDefault(r => r.Id == id);
                string tip = BuildAndGearPreviewer.BuildRootChipTooltip(root, person, known: true);
                if (!string.IsNullOrEmpty(tip))
                {
                    PatchUtil.SetTooltip(ctrl, PreviewText.T(root?.Name ?? id), tip, append: false);
                }
            }
        }
        catch { }
    }

    private static void AfterSheetBuildAttributes(CharacterSheet __instance, Control parent, WorldCharacter person, bool known)
    {
        if (!ModConfig.Current.Enabled || !ModConfig.Current.ShowBuildAndGearDetails) return;
        if (SheetContextRef == null) return;
        try
        {
            Control? grid = parent.GetNodeOrNull<Control>("CharacterAttributes")?.GetNodeOrNull<Control>("CharacterAttributeGrid");
            if (grid == null) return;

            ScreenContext ctx = SheetContextRef(__instance);
            var attrs = CharacterAttributes.Of(person, ctx.Content);

            Control? resistBtn = FindControlByName(grid, "CharacterStatusResist");
            if (resistBtn != null)
            {
                PatchUtil.SetTooltip(resistBtn, PreviewText.T("状态抗性"),
                    BuildAndGearPreviewer.BuildStatusResistExtra(attrs.StatusResist.Total), append: true);
            }

            Control? swiftBtn = FindControlByName(grid, "CharacterSwiftness");
            if (swiftBtn != null)
            {
                PatchUtil.SetTooltip(swiftBtn, PreviewText.T("遁速"),
                    BuildAndGearPreviewer.BuildSwiftnessExtra(ctx.Content.CombatModel), append: true);
            }
        }
        catch { }
    }

    private static void AfterSheetBuildSpiritSense(CharacterSheet __instance, Control parent, WorldCharacter person, bool known)
    {
        if (!ModConfig.Current.Enabled || !ModConfig.Current.ShowBuildAndGearDetails || !known) return;
        if (SheetContextRef == null) return;
        try
        {
            Control? cell = FindControlByName(parent, "SpiritSenseCapacity");
            if (cell == null) return;
            ScreenContext ctx = SheetContextRef(__instance);
            string extra = BuildAndGearPreviewer.BuildMindPowerExtra(person, ctx.Content);
            PatchUtil.SetTooltip(cell, PreviewText.T("念力"), extra, append: true);
        }
        catch { }
    }

    private static void AfterItemDetailsOf(ScreenContext context, WorldSnapshot world, ItemDefinition definition, ItemStack stack, bool shopGood, ref string __result)
    {
        if (!ModConfig.Current.Enabled || !ModConfig.Current.ShowBuildAndGearDetails) return;
        try
        {
            string extra = BuildAndGearPreviewer.BuildItemDeepDetails(context.Content, world, definition, stack, shopGood);
            if (!string.IsNullOrEmpty(extra))
            {
                __result = PatchUtil.MergeTooltip(__result, extra);
            }
        }
        catch { }
    }

    private static void BeforePresentItem(ScreenContext context, WorldSnapshot world, ItemStack stack, bool shopGood, ref string prefix)
    {
        if (!ModConfig.Current.Enabled || !ModConfig.Current.ShowBuildAndGearDetails) return;
        try
        {
            ItemDefinition? def = context.Content.Items.Find(stack.ItemId);
            if (def == null) return;
            string warn = BuildAndGearPreviewer.BuildItemPrefixWarning(context.Content, world, def, stack, shopGood);
            if (!string.IsNullOrEmpty(warn))
            {
                prefix = PatchUtil.MergeTooltip(prefix, warn);
            }
        }
        catch { }
    }

    private static void AfterPillPoolSync(PillPoolPopup __instance)
    {
        if (!ModConfig.Current.Enabled || !ModConfig.Current.ShowBuildAndGearDetails) return;
        if (PillContextRef == null || PillToxinRef == null || PillPendingRef == null || PillRoomRef == null) return;
        try
        {
            ScreenContext ctx = PillContextRef(__instance);
            WorldSnapshot? world = ctx.GetActiveWorld();
            WorldCharacter? player = world?.PlayerCharacter;
            if (player == null) return;

            var (toxinTip, pendingTip, roomTip) = BuildAndGearPreviewer.BuildPillPoolTooltips(player, ctx.Content);
            PatchUtil.SetTooltip(PillToxinRef(__instance), PreviewText.T("丹毒"), toxinTip, append: false);
            PatchUtil.SetTooltip(PillPendingRef(__instance), PreviewText.T("待化药力"), pendingTip, append: false);
            PatchUtil.SetTooltip(PillRoomRef(__instance), PreviewText.T("药力上限"), roomTip, append: false);
        }
        catch { }
    }

    private static Control? FindControlByName(Node root, string name)
    {
        if (root is Control c && c.Name == name) return c;
        foreach (Node child in root.GetChildren())
        {
            Control? found = FindControlByName(child, name);
            if (found != null) return found;
        }
        return null;
    }
}

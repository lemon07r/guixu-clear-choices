using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using HarmonyLib;
using Xgame.Application.Contracts;
using Xgame.Application.Cultivation;
using Xgame.Application.Samsara;
using Xgame.Domain.Content;
using Xgame.Domain.Cultivation;
using Xgame.Domain.World;
using Xgame.GodotPresentation.Navigation;
using Xgame.GodotPresentation.Screens;
using Xgame.GodotPresentation.Ui;

namespace ClearChoices;

internal static class ProgressionPatches
{
    private static readonly System.Reflection.MethodInfo? ScreenContextOf = AccessTools.PropertyGetter(typeof(ScreenController), "Context");
    private static readonly AccessTools.FieldRef<RealmStrokePicker, RealmCoreView?>? PickerViewRef =
        PatchUtil.SafeFieldRef<RealmStrokePicker, RealmCoreView?>("_view");
    private static readonly AccessTools.FieldRef<RealmStrokePicker, MethodBookCatalogDefinition?>? PickerBooksRef =
        PatchUtil.SafeFieldRef<RealmStrokePicker, MethodBookCatalogDefinition?>("_books");
    private static readonly AccessTools.FieldRef<RealmStrokePicker, CultivationModelDefinition?>? PickerModelRef =
        PatchUtil.SafeFieldRef<RealmStrokePicker, CultivationModelDefinition?>("_model");

    private static readonly AccessTools.FieldRef<RealmPanel, ScreenContext>? RealmContextRef =
        PatchUtil.SafeFieldRef<RealmPanel, ScreenContext>("_context");
    private static readonly AccessTools.FieldRef<RealmPanel, VBoxContainer>? RealmCoreRef =
        PatchUtil.SafeFieldRef<RealmPanel, VBoxContainer>("_core");
    private static readonly AccessTools.FieldRef<RealmPanel, bool>? RealmOpaqueRef =
        PatchUtil.SafeFieldRef<RealmPanel, bool>("_opaque");
    private static readonly AccessTools.FieldRef<RealmPanel, bool>? RealmReadOnlyRef =
        PatchUtil.SafeFieldRef<RealmPanel, bool>("_readOnly");
    private static readonly AccessTools.FieldRef<RealmPanel, bool>? RealmDetailRef =
        PatchUtil.SafeFieldRef<RealmPanel, bool>("_detail");

    public static void Apply(Harmony harmony)
    {
        PatchUtil.TryPatch(harmony, AccessTools.Method(typeof(RealmStrokePicker), "LeadsTip"),
            typeof(ProgressionPatches), postfix: nameof(AfterLeadsTip));

        PatchUtil.TryPatch(harmony, AccessTools.Method(typeof(RealmStrokePicker), "UpperTip"),
            typeof(ProgressionPatches), postfix: nameof(AfterUpperTip));

        PatchUtil.TryPatch(harmony, AccessTools.Method(typeof(RealmStrokePicker), "Card"),
            typeof(ProgressionPatches), postfix: nameof(AfterCard));

        PatchUtil.TryPatch(harmony, AccessTools.Method(typeof(RealmStrokePicker), "UpperCard"),
            typeof(ProgressionPatches), postfix: nameof(AfterUpperCard));

        PatchUtil.TryPatch(harmony, AccessTools.Method(typeof(RealmStrokePicker), "Rebuild"),
            typeof(ProgressionPatches), postfix: nameof(AfterPickerRebuild));

        PatchUtil.TryPatch(harmony, AccessTools.Method(typeof(RealmPanel), "BuildCore"),
            typeof(ProgressionPatches), postfix: nameof(AfterRealmBuildCore));

        PatchUtil.TryPatch(harmony, AccessTools.Method(typeof(RealmPanel), "FormSealTip"),
            typeof(ProgressionPatches), postfix: nameof(AfterFormSealTip));

        PatchUtil.TryPatch(harmony, AccessTools.Method(typeof(RealmPanel), "GroupRow"),
            typeof(ProgressionPatches), postfix: nameof(AfterGroupRow));

        PatchUtil.TryPatch(harmony, AccessTools.Method(typeof(SamsaraScreen), "Ask"),
            typeof(ProgressionPatches), postfix: nameof(AfterSamsaraAsk));
    }

    private static void AfterLeadsTip(RealmStrokePicker __instance, RealmStrokeCard card, bool qi, ref string __result)
    {
        if (!ModConfig.Current.Enabled || !ModConfig.Current.ShowProgressionPreviews) return;
        if (PickerViewRef == null || PickerModelRef == null || PickerBooksRef == null) return;
        try
        {
            RealmCoreView? view = PickerViewRef(__instance);
            CultivationModelDefinition? model = PickerModelRef(__instance);
            MethodBookCatalogDefinition? books = PickerBooksRef(__instance);
            if (view == null || model == null || books == null) return;

            LiveContext.TryGet(out ScreenContext? ctx, out _, out WorldCharacter? player);
            if (qi && ctx == null) return;
            string extra = qi
                ? ProgressionPreviewer.BuildQiStrokeTooltip(view, __instance.Slot, card, ctx!.Content, player)
                : ProgressionPreviewer.BuildFoundationStrokeTooltip(view, card, books, model);

            if (!string.IsNullOrEmpty(extra))
            {
                __result = PatchUtil.MergeTooltip(__result, extra);
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine("GUIXU_CLEAR_CHOICES_LEADS_TIP_ERR: " + ex.Message);
        }
    }

    private static void AfterUpperTip(RealmStrokePicker __instance, RealmStrokeCard card, bool golden, ref string __result)
    {
        if (!ModConfig.Current.Enabled || !ModConfig.Current.ShowProgressionPreviews) return;
        if (PickerViewRef == null || PickerModelRef == null) return;
        try
        {
            RealmCoreView? view = PickerViewRef(__instance);
            CultivationModelDefinition? model = PickerModelRef(__instance);
            if (view == null || model == null) return;

            string extra = golden
                ? ProgressionPreviewer.BuildGoldenStrokeTooltip(view, card, model)
                : ProgressionPreviewer.BuildInfantStrokeTooltip(view, card, model, null, null);

            if (!string.IsNullOrEmpty(extra))
            {
                __result = PatchUtil.MergeTooltip(__result, extra);
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine("GUIXU_CLEAR_CHOICES_UPPER_TIP_ERR: " + ex.Message);
        }
    }

    private static void AfterCard(RealmStrokePicker __instance, RealmStrokeCard card, bool qi, ref Control __result)
    {
        if (!ModConfig.Current.Enabled || !ModConfig.Current.ShowProgressionPreviews) return;
        try
        {
            if (GodotObject.IsInstanceValid(__result))
            {
                string title = qi
                    ? (card.Value == "qi" ? PreviewText.T("气")
                        : card.Value == "body" ? PreviewText.T("体")
                        : card.Value == "spirit" ? PreviewText.T("神")
                        : PreviewText.T(card.Title))
                    : PreviewText.T(card.Title);
                if (!string.IsNullOrEmpty(title))
                {
                    __result.SetMeta("tooltip_title", title);
                }
            }
        }
        catch { }
    }

    private static void AfterUpperCard(RealmStrokePicker __instance, RealmStrokeCard card, string mode, ref Control __result)
    {
        if (!ModConfig.Current.Enabled || !ModConfig.Current.ShowProgressionPreviews) return;
        if (PickerViewRef == null || PickerModelRef == null || PickerBooksRef == null) return;
        try
        {
            if (!GodotObject.IsInstanceValid(__result)) return;
            string title = card.Title.Length > 0 ? PreviewText.T(card.Title) : PreviewText.T(card.Value);

            if (mode == "spirit")
            {
                RealmCoreView? view = PickerViewRef(__instance);
                CultivationModelDefinition? model = PickerModelRef(__instance);
                if (view != null && model != null)
                {
                    LiveContext.TryGet(out ScreenContext? ctx, out WorldSnapshot? world, out WorldCharacter? player);
                    string tip = ProgressionPreviewer.BuildSpiritStrokeTooltip(view, card, ctx?.Content, player, world);
                    PatchUtil.SetTooltip(__result, title, tip, append: false);
                }
            }
            else if (!string.IsNullOrEmpty(title))
            {
                __result.SetMeta("tooltip_title", title);
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine("GUIXU_CLEAR_CHOICES_UPPER_CARD_ERR: " + ex.Message);
        }
    }

    private static void AfterPickerRebuild(RealmStrokePicker __instance)
    {
        if (!ModConfig.Current.Enabled || !ModConfig.Current.ShowProgressionPreviews) return;
        if (PickerViewRef == null || PickerModelRef == null) return;
        try
        {
            RealmCoreView? view = PickerViewRef(__instance);
            CultivationModelDefinition? model = PickerModelRef(__instance);
            if (view == null || model == null || view.Stage != "qi" || __instance.Retro) return;

            if (__instance.GetNodeOrNull("ClearChoicesPlatformGuideBtn") != null) return;

            var btn = new Button
            {
                Name = "ClearChoicesPlatformGuideBtn",
                Text = PreviewText.L("七大道台与四档成色总览", "7-Platform × 4-Tier Guide"),
                FocusMode = Control.FocusModeEnum.None,
                CustomMinimumSize = new Vector2(300f, 44f),
                SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter
            };
            UiType.Apply(btn, UiType.Tier.Action);
            InkSkin.VenueButton(btn);
            LiveContext.TryGet(out _, out _, out WorldCharacter? player);
            bool isRootless = player != null && TrackBarRules.BodyIsRealm(player) && !TrackBarRules.OneBar(player);
            btn.Pressed += () => FoundationComparePanel.Show(__instance, model, view.Strokes, isRootless);
            __instance.AddChild(btn);
        }
        catch (Exception ex)
        {
            Console.WriteLine("GUIXU_CLEAR_CHOICES_PICKER_REBUILD_ERR: " + ex.Message);
        }
    }

    private static void AfterRealmBuildCore(RealmPanel __instance, WorldCharacter player, CultivationModelDefinition model, RealmDefinition selected, bool viewingCurrent, bool passed)
    {
        if (!ModConfig.Current.Enabled || !ModConfig.Current.ShowProgressionPreviews) return;
        if (PreviewText.DisableGodotIcalls || (!passed && !viewingCurrent) || RealmCoreRef == null || RealmOpaqueRef == null || RealmReadOnlyRef == null || RealmDetailRef == null) return;
        try
        {
            if (RealmOpaqueRef(__instance) || (RealmReadOnlyRef(__instance) && !RealmDetailRef(__instance))) return;
            if (selected.Id != "炼气" && selected.Id != "筑基") return;
            VBoxContainer core = RealmCoreRef(__instance);
            if (!GodotObject.IsInstanceValid(core) || core.GetNodeOrNull("ClearChoicesCoreGuideLink") != null) return;

            Button link = InkSkin.CoreLink(PreviewText.L("道台总览与对比", "Platform Guide") + " ›");
            link.Name = "ClearChoicesCoreGuideLink";
            link.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
            IReadOnlyList<string> strokes = RealmCoreRules.QiStrokesOf(player);
            bool rootless = TrackBarRules.BodyIsRealm(player) && !TrackBarRules.OneBar(player);
            link.Pressed += () => FoundationComparePanel.Show(__instance, model, strokes, rootless);
            core.AddChild(link);
        }
        catch (Exception ex)
        {
            Console.WriteLine("GUIXU_CLEAR_CHOICES_REALM_CORE_ERR: " + ex.Message);
        }
    }

    private static void AfterFormSealTip(RealmPanel __instance, BreakthroughFormPlan plan, RealmDefinition? reached, WorldCharacter player, ref string __result)
    {
        if (!ModConfig.Current.Enabled || !ModConfig.Current.ShowProgressionPreviews) return;
        if (RealmContextRef == null) return;
        try
        {
            ScreenContext ctx = RealmContextRef(__instance);
            WorldSnapshot? world = ctx.GetActiveWorld();
            if (world == null) return;

            string notes = ProgressionPreviewer.BuildBreakthroughPrepNotes(world, player, plan, reached, ctx.Content);
            if (!string.IsNullOrEmpty(notes))
            {
                __result = PatchUtil.MergeTooltip(__result, notes);
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine("GUIXU_CLEAR_CHOICES_FORM_SEAL_ERR: " + ex.Message);
        }
    }

    private static void AfterGroupRow(BreakthroughRootGroup group, bool open, ref Control __result)
    {
        if (!ModConfig.Current.Enabled || !ModConfig.Current.ShowProgressionPreviews) return;
        try
        {
            if (open || group.Id == "previous" || !GodotObject.IsInstanceValid(__result)) return;
            BreakthroughRootLine? line = group.Lines.FirstOrDefault(item => item.Shown && !item.Got && item.Max > Math.Max(0, item.Points));
            if (line == null) return;
            int realGain = Math.Max(1, line.Max - Math.Max(0, line.Points));
            if (realGain == 1) return;

            string wrong = PreviewText.T(line.Label) + " +1";
            string right = PreviewText.T(line.Label) + $" +{realGain}";
            foreach (Node child in __result.GetChildren())
            {
                if (child is HBoxContainer hbox)
                {
                    foreach (Label lbl in hbox.GetChildren().OfType<Label>())
                    {
                        if (lbl.Text == wrong)
                        {
                            lbl.Text = right;
                            return;
                        }
                    }
                }
            }
        }
        catch { }
    }

    private static void AfterSamsaraAsk(SamsaraScreen __instance, SamsaraLife life)
    {
        if (!ModConfig.Current.Enabled || !ModConfig.Current.ShowProgressionPreviews || PreviewText.DisableGodotIcalls) return;
        try
        {
            if (life.Now is not { } ask || ScreenContextOf?.Invoke(__instance, null) is not ScreenContext context) return;
            SamsaraModelDefinition model = context.Content.SamsaraModel;
            for (int i = 0; i < ask.Options.Count; i++)
            {
                if (__instance.FindChild("SamsaraOption_" + i, recursive: true, owned: false) is Button button && !button.IsQueuedForDeletion())
                {
                    button.SetMeta("tooltip_title", PreviewText.T(ask.Options[i].Label));
                    button.TooltipText = ProgressionPreviewer.BuildSamsaraOptionTooltip(life, ask.Options[i], model);
                }
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine("GUIXU_CLEAR_CHOICES_SAMSARA_ERR: " + ex.Message);
        }
    }
}

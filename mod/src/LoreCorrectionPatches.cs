using System;
using System.Reflection;
using Godot;
using HarmonyLib;
using Xgame.Domain.World;
using Xgame.GodotPresentation.Navigation;
using Xgame.GodotPresentation.Ui;

namespace ClearChoices;

internal static class LoreCorrectionPatches
{
    private static readonly AccessTools.FieldRef<CommsPanel, ScreenContext>? CommsContextRef =
        PatchUtil.SafeFieldRef<CommsPanel, ScreenContext>("_context");

    private static readonly Type? KeywordType =
        AccessTools.TypeByName("Xgame.GodotPresentation.Ui.StatusKeywordText+Keyword");
    private static readonly PropertyInfo? KeywordWordProp = KeywordType?.GetProperty("Word");
    private static readonly PropertyInfo? KeywordGlossProp = KeywordType?.GetProperty("Gloss");
    private static readonly PropertyInfo? KeywordDetailProp = KeywordType?.GetProperty("Detail");

    public static void Apply(Harmony harmony)
    {
        PatchUtil.TryPatch(harmony,
            AccessTools.Method(typeof(CommsPanel), "PuppetTopicAnswer"),
            typeof(LoreCorrectionPatches),
            postfix: nameof(AfterPuppetTopicAnswer));

        PatchUtil.TryPatch(harmony,
            AccessTools.Method(typeof(ItemTooltip), "TermOf"),
            typeof(LoreCorrectionPatches),
            postfix: nameof(AfterTermOf));
    }

    private static void AfterPuppetTopicAnswer(CommsPanel __instance, WorldSnapshot world, string topicId, ref Control __result)
    {
        if (!ModConfig.Current.Enabled || !ModConfig.Current.ShowProgressionPreviews) return;
        if (CommsContextRef == null || !GodotObject.IsInstanceValid(__result)) return;
        try
        {
            ScreenContext ctx = CommsContextRef(__instance);
            string note = LoreCorrectionPreviewer.GetPuppetCorrection(topicId, ctx.Content.CultivationModel);
            if (string.IsNullOrEmpty(note)) return;

            if (__result is VBoxContainer box)
            {
                var lbl = new Label
                {
                    Name = "ClearChoicesPuppetCorrection",
                    Text = note,
                    AutowrapMode = TextServer.AutowrapMode.WordSmart,
                    SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                    MouseFilter = Control.MouseFilterEnum.Ignore
                };
                UiType.Apply(lbl, UiType.Tier.Caption);
                lbl.AddThemeColorOverride("font_color", InkSkin.Rooms.Gold);
                box.AddChild(lbl);
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine("GUIXU_CLEAR_CHOICES_PUPPET_ERR: " + ex.Message);
        }
    }

    private static void AfterTermOf(string word, ref object __result)
    {
        if (!ModConfig.Current.Enabled || !ModConfig.Current.ShowProgressionPreviews) return;
        if (__result == null || KeywordType == null || KeywordWordProp == null || KeywordGlossProp == null || KeywordDetailProp == null) return;
        try
        {
            string curWord = KeywordWordProp.GetValue(__result) as string ?? word;
            string curGloss = KeywordGlossProp.GetValue(__result) as string ?? "";
            string curDetail = KeywordDetailProp.GetValue(__result) as string ?? "";

            LiveContext.TryGet(out ScreenContext? ctx, out _, out _);
            string updated = LoreCorrectionPreviewer.CorrectTermGloss(curWord, curGloss, ctx?.Content.CultivationModel);
            if (!string.Equals(updated, curGloss, StringComparison.Ordinal))
            {
                object? replacement = Activator.CreateInstance(KeywordType, curWord, updated, curDetail);
                if (replacement != null)
                {
                    __result = replacement;
                }
            }
        }
        catch { }
    }
}

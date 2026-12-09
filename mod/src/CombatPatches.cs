using System;
using System.Linq;
using System.Reflection;
using Godot;
using HarmonyLib;
using Xgame.Application.Cultivation;
using Xgame.Domain.Content;
using Xgame.Domain.World;
using Xgame.GodotPresentation.Navigation;
using Xgame.GodotPresentation.Ui;

namespace ClearChoices;

internal static class CombatPatches
{
    private static readonly Type? FaceoffType = AccessTools.TypeByName("Xgame.GodotPresentation.Ui.BattleFaceoff");
    private static readonly FieldInfo? FaceoffContextField = FaceoffType != null ? AccessTools.Field(FaceoffType, "_context") : null;
    private static readonly FieldInfo? FaceoffViewField = FaceoffType != null ? AccessTools.Field(FaceoffType, "_view") : null;
    private static readonly FieldInfo? FaceoffEngageField = FaceoffType != null ? AccessTools.Field(FaceoffType, "_engage") : null;

    private static readonly AccessTools.FieldRef<MethodPanel, ScreenContext>? MethodContextRef =
        PatchUtil.SafeFieldRef<MethodPanel, ScreenContext>("_context");
    private static readonly AccessTools.FieldRef<MethodPanel, MethodLoadoutView>? MethodViewRef =
        PatchUtil.SafeFieldRef<MethodPanel, MethodLoadoutView>("_shownMethods");
    private static readonly AccessTools.FieldRef<MethodPanel, string?>? MethodSubjectRef =
        PatchUtil.SafeFieldRef<MethodPanel, string?>("_subjectId");

    public static void Apply(Harmony harmony)
    {
        PatchUtil.TryPatch(harmony, FaceoffType != null ? AccessTools.Method(FaceoffType, "Build") : null,
            typeof(CombatPatches), postfix: nameof(AfterFaceoffBuild));

        PatchUtil.TryPatch(harmony, AccessTools.Method(typeof(MethodPanel), "BindSkillTooltip"),
            typeof(CombatPatches), postfix: nameof(AfterBindSkillTooltip));
    }

    private static void AfterFaceoffBuild(object __instance)
    {
        if (!ModConfig.Current.Enabled || !ModConfig.Current.ShowCombatDetails) return;
        if (FaceoffContextField == null || FaceoffViewField == null || FaceoffEngageField == null) return;
        try
        {
            if (FaceoffContextField.GetValue(__instance) is not ScreenContext ctx) return;
            if (FaceoffViewField.GetValue(__instance) is not BattleView view) return;
            if (FaceoffEngageField.GetValue(__instance) is not Button engage || !GodotObject.IsInstanceValid(engage)) return;

            WorldSnapshot? world = ctx.GetActiveWorld();
            int allyTeam = 0;
            if (world != null)
            {
                foreach (var a in view.Actors)
                {
                    if (a.PersonId == world.PlayerPersonId)
                    {
                        allyTeam = a.Team;
                        break;
                    }
                }
            }

            string tip = CombatPreviewer.BuildFaceoffBreakdown(ctx.Content, world, view, allyTeam);
            if (!string.IsNullOrEmpty(tip))
            {
                PatchUtil.SetTooltip(engage, PreviewText.L("战前机制明细", "Combat Breakdown"), tip, append: true);
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine("GUIXU_CLEAR_CHOICES_FACEOFF_ERR: " + ex.Message);
        }
    }

    private static void AfterBindSkillTooltip(MethodPanel __instance, Control control, string id)
    {
        if (!ModConfig.Current.Enabled || !ModConfig.Current.ShowCombatDetails) return;
        if (PreviewText.DisableGodotIcalls || MethodContextRef == null || MethodViewRef == null || MethodSubjectRef == null || !GodotObject.IsInstanceValid(control)) return;
        try
        {
            ScreenContext ctx = MethodContextRef(__instance);
            WorldSnapshot? world = ctx.GetActiveWorld();
            string? subjectId = MethodSubjectRef(__instance);
            // Do not expose a read-only subject's loadout effects through a skill tooltip.
            WorldCharacter? player = subjectId == null || subjectId == world?.PlayerPersonId ? world?.PlayerCharacter : null;
            int rank = MethodViewRef(__instance).Moves.FirstOrDefault(m => m.MethodId == id)?.CurrentRank ?? 1;
            CombatMethodDefinition? def = null;
            foreach (var m in ctx.Content.CombatMethods)
            {
                if (m.Id == id)
                {
                    def = m;
                    break;
                }
            }
            string extra = CombatPreviewer.BuildMethodExtraTooltip(ctx.Content, player, def, rank);
            if (!string.IsNullOrEmpty(extra))
            {
                control.TooltipText = PatchUtil.MergeTooltip(control.TooltipText, extra);
            }
        }
        catch { }
    }
}

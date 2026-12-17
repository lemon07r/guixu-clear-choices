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

    private static readonly Type? SkillTooltipType = AccessTools.TypeByName("Xgame.GodotPresentation.Ui.SkillTooltip");

    public static void Apply(Harmony harmony)
    {
        PatchUtil.TryPatch(harmony, FaceoffType != null ? AccessTools.Method(FaceoffType, "Build") : null,
            typeof(CombatPatches), postfix: nameof(AfterFaceoffBuild));

        if (SkillTooltipType != null)
        {
            PatchUtil.TryPatch(harmony, AccessTools.Method(SkillTooltipType, "Bind"),
                typeof(CombatPatches), postfix: nameof(AfterBindSkillTooltip));
        }
        else
        {
            PatchUtil.TryPatch(harmony, AccessTools.Method(typeof(MethodPanel), "BindSkillTooltip"),
                typeof(CombatPatches), postfix: nameof(AfterBindSkillTooltipLegacy));
        }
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

    private static void AfterBindSkillTooltip(Control control, ScreenContext context, WorldCharacter? person, MethodLoadoutView view, string id)
    {
        if (!ModConfig.Current.Enabled || !ModConfig.Current.ShowCombatDetails) return;
        if (PreviewText.DisableGodotIcalls || !GodotObject.IsInstanceValid(control)) return;
        try
        {
            WorldSnapshot? world = context.GetActiveWorld();
            // Do not expose a read-only subject's loadout effects through a skill tooltip.
            WorldCharacter? player = person == null || person.PersonId == world?.PlayerPersonId ? world?.PlayerCharacter : null;
            int rank = view.Moves.FirstOrDefault(m => m.MethodId == id)?.CurrentRank ?? 1;
            CombatMethodDefinition? def = null;
            foreach (var m in context.Content.CombatMethods)
            {
                if (m.Id == id)
                {
                    def = m;
                    break;
                }
            }
            string extra = CombatPreviewer.BuildMethodExtraTooltip(context.Content, player, def, rank);
            if (!string.IsNullOrEmpty(extra))
            {
                control.TooltipText = PatchUtil.MergeTooltip(control.TooltipText, extra);
            }
        }
        catch { }
    }

    private static void AfterBindSkillTooltipLegacy(MethodPanel __instance, Control control, string id)
    {
        if (!ModConfig.Current.Enabled || !ModConfig.Current.ShowCombatDetails) return;
        if (PreviewText.DisableGodotIcalls || !GodotObject.IsInstanceValid(control)) return;
        try
        {
            var ctx = AccessTools.Field(typeof(MethodPanel), "_context")?.GetValue(__instance) as ScreenContext;
            var view = AccessTools.Field(typeof(MethodPanel), "_shownMethods")?.GetValue(__instance) as MethodLoadoutView;
            var subjectId = AccessTools.Field(typeof(MethodPanel), "_subjectId")?.GetValue(__instance) as string;
            if (ctx == null || view == null) return;
            WorldSnapshot? world = ctx.GetActiveWorld();
            WorldCharacter? player = subjectId == null || subjectId == world?.PlayerPersonId ? world?.PlayerCharacter : null;
            AfterBindSkillTooltip(control, ctx, player, view, id);
        }
        catch { }
    }
}

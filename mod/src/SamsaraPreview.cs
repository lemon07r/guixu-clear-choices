using System;
using System.Collections.Generic;
using Godot;
using HarmonyLib;
using Xgame.Application.Samsara;
using Xgame.Domain.Content;
using Xgame.GodotPresentation.Navigation;
using Xgame.GodotPresentation.Screens;
using Xgame.GodotPresentation.Ui;

namespace ClearChoices;

// Kept apart from the other previews because older game branches have no Samsara types at all.
public static class SamsaraPreview
{
    private static readonly System.Reflection.MethodInfo? ScreenContextOf = AccessTools.PropertyGetter(typeof(ScreenController), "Context");

    public static void Apply(Harmony harmony)
    {
        Type? screen = typeof(ScreenController).Assembly.GetType("Xgame.GodotPresentation.Screens.SamsaraScreen");
        PatchUtil.TryPatch(harmony, screen == null ? null : AccessTools.Method(screen, "Ask"),
            typeof(SamsaraPreview), postfix: nameof(AfterSamsaraAsk));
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
                    button.TooltipText = BuildSamsaraOptionTooltip(life, ask.Options[i], model);
                }
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine("GUIXU_CLEAR_CHOICES_SAMSARA_ERR: " + ex.Message);
        }
    }

    /// <summary>
    /// Exact base odds behind the game's four-step wording. A life also carries hidden luck, which stays hidden here.
    /// </summary>
    public static string BuildSamsaraOptionTooltip(SamsaraLife life, SamsaraOption option, SamsaraModelDefinition model)
    {
        int stat = life.Stats.GetValueOrDefault(option.Stat, 5);
        int pct = (int)Math.Round(Math.Clamp(option.Base + (stat - 5) * 0.07, 0.05, 0.95) * 100);
        int big = life.Now?.Event.Big == true ? model.GainBig : 0;
        var lb = new PreviewText.LedgerBuilder(6);
        lb.Row(TooltipLedger.Tone.Muted, PreviewText.L("基础成功率", "Base chance"),
            PreviewText.L($"{pct}%（该项 {stat} 点，每点 ±7%；此世另有隐藏运气，实际会有浮动）",
                $"{pct}% (stat {stat}, ±7% per point; this life's hidden luck shifts the real odds)"));
        lb.Row(TooltipLedger.Tone.Gain, PreviewText.L("成功阅历", "On success"), PreviewText.L($"+{life.Prize(option)} 阅历", $"+{life.Prize(option)} experience"));
        lb.Row(SamsaraLife.Deadly(option) ? TooltipLedger.Tone.Loss : TooltipLedger.Tone.Muted, PreviewText.L("失败阅历", "On failure"),
            PreviewText.L($"+{model.GainLose + big} 阅历", $"+{model.GainLose + big} experience")
            + (SamsaraLife.Deadly(option) ? PreviewText.L("，此世就此结束", ", and this life ends") : ""));
        return lb.Build();
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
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
    private static readonly System.Reflection.MethodInfo? RealChance = AccessTools.Method(typeof(SamsaraLife), "Chance");
    private static readonly System.Reflection.MethodInfo? RealRoll = AccessTools.Method(typeof(SamsaraLife), "Roll");
    private static readonly System.Reflection.FieldInfo? TagRows = AccessTools.Field(typeof(SamsaraLife), "_tagRows");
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
                    int index = i;
                    string hint = button.TooltipText;
                    static (bool On, bool Real) Now() => (ModConfig.Current.Enabled && ModConfig.Current.ShowProgressionPreviews, RealRolls.On);
                    void Show() => button.TooltipText = !Now().On ? hint : BuildSamsaraOptionTooltip(life, ask.Options[index], model, index, change => Worded(__instance, life, change));
                    Show();
                    // F7 can switch previews or real rolls while the question is open.
                    var shown = Now();
                    button.MouseEntered += () =>
                    {
                        if (shown == Now() || !ReferenceEquals(life.Now, ask)) return;
                        shown = Now();
                        Show();
                    };
                }
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine("GUIXU_CLEAR_CHOICES_SAMSARA_ERR: " + ex.Message);
        }
    }

    /// <summary>
    /// Exact base odds behind the game's four-step wording. A life also carries hidden luck, which shows only with real
    /// rolls switched on. The index is the option's place in the open question; without it there is no roll to show.
    /// </summary>
    public static string BuildSamsaraOptionTooltip(SamsaraLife life, SamsaraOption option, SamsaraModelDefinition model,
        int index = -1, Func<SamsaraChange, (string Text, bool Good)?>? worded = null)
    {
        int stat = life.Stats.GetValueOrDefault(option.Stat, 5);
        int pct = (int)Math.Round(Math.Clamp(option.Base + (stat - 5) * 0.07, 0.05, 0.95) * 100);
        int big = life.Now?.Event.Big == true ? model.GainBig : 0;
        var lb = new PreviewText.LedgerBuilder();
        lb.Row(TooltipLedger.Tone.Muted, PreviewText.L("基础成功率", "Base chance"),
            PreviewText.L($"{pct}%（该项 {stat} 点，每点 ±7%；此世另有隐藏运气，实际会有浮动）",
                $"{pct}% (stat {stat}, ±7% per point; this life's hidden luck shifts the real odds)"));
        lb.Row(TooltipLedger.Tone.Gain, PreviewText.L("成功阅历", "On success"), PreviewText.L($"+{life.Prize(option)} 阅历", $"+{life.Prize(option)} experience"));
        lb.Row(SamsaraLife.Deadly(option) ? TooltipLedger.Tone.Loss : TooltipLedger.Tone.Muted, PreviewText.L("失败阅历", "On failure"),
            PreviewText.L($"+{model.GainLose + big} 阅历", $"+{model.GainLose + big} experience")
            + (SamsaraLife.Deadly(option) ? PreviewText.L("，此世就此结束", ", and this life ends") : ""));
        if (RealRolls.On && index >= 0) AppendReal(lb, life, option, model, index, model.GainLose + big, worded);
        return lb.Build();
    }

    // Mirrors the rolls in SamsaraLife.Choose: a wild outcome comes first, then success or failure.
    private static void AppendReal(PreviewText.LedgerBuilder lb, SamsaraLife life, SamsaraOption option, SamsaraModelDefinition model,
        int index, int lost, Func<SamsaraChange, (string Text, bool Good)?>? worded)
    {
        if (life.Now is not { } ask || RealChance == null || RealRoll == null) return;
        double Roll(string key) => (double)RealRoll.Invoke(life, new object[] { key })!;
        double chance = (double)RealChance.Invoke(life, new object[] { option })!;
        bool wild = option.Wild is { } odd && Roll(ask.Event.Id + "*" + index) < odd.P;
        bool won = Roll(ask.Event.Id + "#" + index) < chance;
        SamsaraOutcome outcome = wild ? option.Wild! : won ? option.Win : option.Lose;
        bool dies = outcome.Fx?.Die ?? false;
        int gain = wild ? life.Prize(option) + model.GainWild : won ? life.Prize(option) : lost;
        lb.Group(RealRolls.Title);
        lb.Row(TooltipLedger.Tone.Muted, PreviewText.L("含隐藏运气的成功率", "Chance with hidden luck"), $"{chance * 100:0.#}%");
        lb.Row((wild || won) && !dies ? TooltipLedger.Tone.Gain : TooltipLedger.Tone.Loss, PreviewText.L("你会", "You will"),
            (wild ? PreviewText.L("触发意外结局", "get the rare outcome") : won ? PreviewText.L("成功", "succeed") : PreviewText.L("失败", "fail"))
            + PreviewText.L($"，+{gain} 阅历", $", +{gain} experience")
            + (dies ? PreviewText.L("，此世就此结束", ", and this life ends") : ""));
        if (outcome.Fx is not { } fx || worded == null) return;
        foreach (SamsaraChange change in Changes(life, fx))
        {
            if (worded(change) is { } said)
            {
                lb.Row(said.Good ? TooltipLedger.Tone.Gain : TooltipLedger.Tone.Loss, PreviewText.L("变化", "Change"), said.Text);
            }
        }
    }

    // Mirrors SamsaraLife.Apply on a copy of the tags: gaining one drops its opposite.
    private static List<SamsaraChange> Changes(SamsaraLife life, SamsaraFx fx)
    {
        var changes = fx.Stats.Select(s => new SamsaraChange(s.Key, s.Value, false)).ToList();
        var tags = life.Tags.ToHashSet();
        var known = TagRows?.GetValue(life) as IReadOnlyDictionary<string, SamsaraTag>;
        foreach (string tag in fx.Tag)
        {
            if (tags.Contains(tag) || (tag == "in_debt" && life.Birth.Id == "rich")) continue;
            if (known?.GetValueOrDefault(tag)?.Opposite is { Length: > 0 } opposite && tags.Remove(opposite)) changes.Add(new SamsaraChange(opposite, -1, true));
            tags.Add(tag);
            changes.Add(new SamsaraChange(tag, 1, true));
        }
        changes.AddRange(fx.Untag.Where(tags.Remove).Select(t => new SamsaraChange(t, -1, true)));
        return changes;
    }

    // The game's own words for a change. Without them the result still shows, just without this detail.
    private static (string Text, bool Good)? Worded(SamsaraScreen screen, SamsaraLife life, SamsaraChange change)
    {
        try
        {
            object? book = AccessTools.Property(typeof(SamsaraScreen), "Book")?.GetValue(screen), facts = AccessTools.Property(typeof(SamsaraScreen), "Facts")?.GetValue(screen);
            return AccessTools.Method(typeof(SamsaraScreen).Assembly.GetType("Xgame.GodotPresentation.Ui.SamsaraText"), "Change")
                ?.Invoke(null, new[] { book, life, change, facts }) is ValueTuple<string, bool> said ? said : null;
        }
        catch (Exception ex)
        {
            Console.WriteLine("GUIXU_CLEAR_CHOICES_SAMSARA_ERR: " + ex.Message);
            return null;
        }
    }
}

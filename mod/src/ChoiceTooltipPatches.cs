using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Godot;
using HarmonyLib;
using Xgame.Application.Contracts;
using Xgame.Application.World;
using Xgame.Domain.Content;
using Xgame.Domain.World;
using Xgame.GodotPresentation.Navigation;
using Xgame.GodotPresentation.Ui;

namespace ClearChoices;

internal static class ChoiceTooltipPatches
{
    private static readonly ConditionalWeakTable<EventPrompt, Func<IReadOnlyDictionary<string, string>>> PromptPreviews = new();

    private static readonly AccessTools.FieldRef<EventScrollPanel, EventPrompt?>? EventPromptRef =
        PatchUtil.SafeFieldRef<EventScrollPanel, EventPrompt?>("_prompt");
    private static readonly AccessTools.FieldRef<EventScrollPanel, List<Button>>? EventButtonsRef =
        PatchUtil.SafeFieldRef<EventScrollPanel, List<Button>>("_optionButtons");

    private static readonly AccessTools.FieldRef<MainlineDialoguePanel, ScreenContext>? MainlineContextRef =
        PatchUtil.SafeFieldRef<MainlineDialoguePanel, ScreenContext>("_context");
    private static readonly AccessTools.FieldRef<MainlineDialoguePanel, MainlinePrompt?>? MainlinePromptRef =
        PatchUtil.SafeFieldRef<MainlineDialoguePanel, MainlinePrompt?>("_prompt");
    private static readonly AccessTools.FieldRef<MainlineDialoguePanel, bool>? MainlineChoosingRef =
        PatchUtil.SafeFieldRef<MainlineDialoguePanel, bool>("_choosing");
    private static readonly AccessTools.FieldRef<MainlineDialoguePanel, VBoxContainer>? MainlineChoicesRef =
        PatchUtil.SafeFieldRef<MainlineDialoguePanel, VBoxContainer>("_choices");

    private static readonly AccessTools.FieldRef<InteractionPanel, ScreenContext>? DoorContextRef =
        PatchUtil.SafeFieldRef<InteractionPanel, ScreenContext>("_context");
    private static readonly AccessTools.FieldRef<InteractionPanel, PendingChoiceEvent?>? DoorChoiceRef =
        PatchUtil.SafeFieldRef<InteractionPanel, PendingChoiceEvent?>("_door");
    private static readonly AccessTools.FieldRef<InteractionPanel, bool>? DoorChoosingRef =
        PatchUtil.SafeFieldRef<InteractionPanel, bool>("_choosing");
    private static readonly AccessTools.FieldRef<InteractionPanel, List<Button>>? DoorButtonsRef =
        PatchUtil.SafeFieldRef<InteractionPanel, List<Button>>("_optionButtons");

    public static void Apply(Harmony harmony)
    {
        PatchUtil.TryPatch(harmony,
            AccessTools.Method(typeof(EventPromptFactory), nameof(EventPromptFactory.Choice)),
            typeof(ChoiceTooltipPatches), postfix: nameof(AfterEventPromptChoice));

        PatchUtil.TryPatch(harmony,
            AccessTools.Method(typeof(EventScrollPanel), "Fill"),
            typeof(ChoiceTooltipPatches), postfix: nameof(AfterEventScrollFill));

        PatchUtil.TryPatch(harmony,
            AccessTools.Method(typeof(MainlineDialoguePanel), "Continue"),
            typeof(ChoiceTooltipPatches), postfix: nameof(AfterMainlineContinue));

        PatchUtil.TryPatch(harmony,
            AccessTools.Method(typeof(InteractionPanel), "ShowDoor"),
            typeof(ChoiceTooltipPatches), postfix: nameof(AfterInteractionShowDoor));

        PatchUtil.TryPatch(harmony,
            AccessTools.Method(typeof(SwordGrowCards), "Compose"),
            typeof(ChoiceTooltipPatches), postfix: nameof(AfterSwordGrowCompose));
    }

    private static void AfterEventPromptChoice(ScreenContext context, WorldSnapshot? world, PendingChoiceEvent choice, ref EventPrompt __result)
    {
        if (!ModConfig.Current.Enabled || !ModConfig.Current.ShowRoadAndEncounters)
        {
            return;
        }
        try
        {
            var previews = RoadEventPreviewer.BuildPreviews(context.Content, world, choice);
            if (previews.Count > 0)
            {
                bool real = RealRolls.On;
                PromptPreviews.AddOrUpdate(__result, () =>
                {
                    if (real != RealRolls.On)
                    {
                        previews = RoadEventPreviewer.BuildPreviews(context.Content, world, choice);
                        real = RealRolls.On;
                    }
                    return previews;
                });
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine("GUIXU_CLEAR_CHOICES_EVENT_PROMPT_ERR: " + ex.Message);
        }
    }

    private static void AfterEventScrollFill(EventScrollPanel __instance)
    {
        if (!ModConfig.Current.Enabled || !ModConfig.Current.ShowRoadAndEncounters)
        {
            return;
        }
        if (EventPromptRef == null || EventButtonsRef == null)
        {
            return;
        }
        try
        {
            EventPrompt? prompt = EventPromptRef(__instance);
            List<Button> buttons = EventButtonsRef(__instance);
            if (prompt == null || buttons.Count == 0 || !PromptPreviews.TryGetValue(prompt, out var build))
            {
                return;
            }

            var previews = build();
            var byId = prompt.Options.ToDictionary(o => o.Id, StringComparer.Ordinal);
            for (int i = 0; i < buttons.Count; i++)
            {
                Button btn = buttons[i];
                if (!GodotObject.IsInstanceValid(btn)) continue;

                EventOption? opt = MatchEventOption(btn.Name.ToString(), i, prompt.Options, byId);
                if (opt == null || !previews.TryGetValue(opt.Id, out string? preview) || string.IsNullOrEmpty(preview))
                {
                    continue;
                }

                if (btn.HasMeta("clear_choices_applied")) continue;
                FollowRolls(btn, () => build().GetValueOrDefault(opt.Id), () => ReferenceEquals(EventPromptRef(__instance), prompt));
                btn.TooltipText = PatchUtil.MergeTooltip(btn.TooltipText, preview);
                btn.SetMeta("clear_choices_applied", true);
                btn.SetMeta("tooltip_title", opt.Label);
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine("GUIXU_CLEAR_CHOICES_EVENT_FILL_ERR: " + ex.Message);
        }
    }

    // F7 can switch previews or real rolls while the choice is open. Call before the tooltip gets its first preview.
    private static void FollowRolls(Button btn, Func<string?> build, Func<bool> current)
    {
        string hint = btn.TooltipText;
        static (bool On, bool Real) Now() => (ModConfig.Current.Enabled && ModConfig.Current.ShowRoadAndEncounters, RealRolls.On);
        var shown = Now();
        btn.MouseEntered += () =>
        {
            // The game disables a button when a fight becomes unavoidable, and says so in its own tooltip.
            if (shown == Now() || btn.Disabled) return;
            try
            {
                if (!current()) return;
                shown = Now();
                btn.TooltipText = shown.On ? PatchUtil.MergeTooltip(hint, build() ?? "") : hint;
            }
            catch (Exception ex)
            {
                Console.WriteLine("GUIXU_CLEAR_CHOICES_REAL_ROLLS_ERR: " + ex.Message);
            }
        };
    }

    private static void AfterMainlineContinue(MainlineDialoguePanel __instance)
    {
        if (!ModConfig.Current.Enabled || !ModConfig.Current.ShowMainlineDialogues)
        {
            return;
        }
        if (MainlineContextRef == null || MainlinePromptRef == null || MainlineChoosingRef == null || MainlineChoicesRef == null)
        {
            return;
        }
        try
        {
            if (!MainlineChoosingRef(__instance)) return;
            MainlinePrompt? prompt = MainlinePromptRef(__instance);
            ScreenContext context = MainlineContextRef(__instance);
            VBoxContainer choices = MainlineChoicesRef(__instance);
            if (prompt == null || prompt.Options.Count == 0) return;

            WorldSnapshot? world = context.GetActiveWorld();
            if (world == null) return;

            var byId = prompt.Options.ToDictionary(o => o.Id, StringComparer.Ordinal);
            var guidance = new Dictionary<int, TaskGuidanceView>();
            foreach (Button btn in choices.GetChildren().OfType<Button>())
            {
                if (!GodotObject.IsInstanceValid(btn)) continue;
                string name = btn.Name.ToString();
                if (!name.StartsWith("StoryChoice_", StringComparison.Ordinal)) continue;
                string optId = name.Substring("StoryChoice_".Length);
                if (!byId.TryGetValue(optId, out MainlineOption? opt)) continue;

                if (!opt.Enabled || btn.HasMeta("clear_choices_applied")) continue;

                // Trying out a choice takes a moment, so it waits for the first hover. The game's tooltip picks up the new text.
                string hint = btn.TooltipText;
                btn.TooltipText = PatchUtil.MergeTooltip(hint, PreviewText.L("结果预览", "Outcome Preview"));
                btn.SetMeta("clear_choices_applied", true);
                string title = !string.IsNullOrEmpty(btn.Text)
                    ? btn.Text
                    : (PatchUtil.FindChildLabelText(btn) ?? PreviewText.T(opt.Label));
                btn.SetMeta("tooltip_title", title);
                string? shown = null;
                bool real = RealRolls.On;
                btn.MouseEntered += () =>
                {
                    bool current = ModConfig.Current.Enabled && ModConfig.Current.ShowMainlineDialogues
                        && ReferenceEquals(MainlinePromptRef(__instance), prompt) && ReferenceEquals(context.GetActiveWorld(), world);
                    if (real != RealRolls.On) (shown, real) = (null, RealRolls.On);
                    btn.TooltipText = current ? PatchUtil.MergeTooltip(hint, shown ??= OnePreview(world, context.Content, prompt, opt, guidance)) : hint;
                };
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine("GUIXU_CLEAR_CHOICES_MAINLINE_ERR: " + ex.Message);
        }
    }

    private static void AfterInteractionShowDoor(InteractionPanel __instance)
    {
        if (!ModConfig.Current.Enabled || !ModConfig.Current.ShowRoadAndEncounters)
        {
            return;
        }
        if (DoorContextRef == null || DoorChoiceRef == null || DoorChoosingRef == null || DoorButtonsRef == null)
        {
            return;
        }
        try
        {
            if (!DoorChoosingRef(__instance)) return;
            PendingChoiceEvent? door = DoorChoiceRef(__instance);
            ScreenContext context = DoorContextRef(__instance);
            List<Button> buttons = DoorButtonsRef(__instance);
            if (door == null || buttons.Count == 0) return;

            WorldSnapshot? world = context.GetActiveWorld();
            var previews = RoadEventPreviewer.BuildPreviews(context.Content, world, door);
            if (previews.Count == 0) return;

            for (int i = 0; i < Math.Min(buttons.Count, door.Options.Count); i++)
            {
                Button btn = buttons[i];
                if (!GodotObject.IsInstanceValid(btn)) continue;
                var opt = door.Options[i];
                if (!previews.TryGetValue(opt.Id, out string? preview) || string.IsNullOrEmpty(preview)) continue;

                if (btn.HasMeta("clear_choices_applied")) continue;
                FollowRolls(btn, () => RoadEventPreviewer.BuildPreviews(context.Content, world, door).GetValueOrDefault(opt.Id),
                    () => ReferenceEquals(DoorChoiceRef(__instance), door) && ReferenceEquals(context.GetActiveWorld(), world));
                btn.TooltipText = PatchUtil.MergeTooltip(btn.TooltipText, preview);
                btn.SetMeta("clear_choices_applied", true);
                string title = !string.IsNullOrEmpty(btn.Text)
                    ? btn.Text
                    : (PatchUtil.FindChildLabelText(btn) ?? PreviewText.T(opt.Label));
                btn.SetMeta("tooltip_title", title);
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine("GUIXU_CLEAR_CHOICES_DOOR_ERR: " + ex.Message);
        }
    }

    private static void AfterSwordGrowCompose(SwordGrowCards __instance, MainlinePrompt prompt)
    {
        if (!ModConfig.Current.Enabled || !ModConfig.Current.ShowMainlineDialogues)
        {
            return;
        }
        try
        {
            if (!LiveContext.TryGet(out ScreenContext? ctx, out WorldSnapshot? world, out _) || ctx == null || world == null)
            {
                return;
            }
            HBoxContainer? row = __instance.GetNodeOrNull<HBoxContainer>("SwordGrowFrame/VBoxContainer/SwordGrowRow")
                ?? FindFirstChildByName<HBoxContainer>(__instance, "SwordGrowRow");
            if (row == null || !GodotObject.IsInstanceValid(row)) return;

            var cards = row.GetChildren().OfType<PanelContainer>()
                .Where(c => c.Name == "SwordGrowCard" && GodotObject.IsInstanceValid(c))
                .ToList();
            var enabledOpts = prompt.Options.Where(o => o.Enabled).ToList();
            for (int i = 0; i < Math.Min(cards.Count, enabledOpts.Count); i++)
            {
                PanelContainer card = cards[i];
                MainlineOption opt = enabledOpts[i];
                string preview = OnePreview(world, ctx.Content, prompt, opt, null);
                if (!string.IsNullOrEmpty(preview))
                {
                    PatchUtil.SetTooltip(card, PreviewText.T(opt.Label), preview, append: true);
                }
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine("GUIXU_CLEAR_CHOICES_SWORD_GROW_ERR: " + ex.Message);
        }
    }

    // Every option of one dialogue, as hovering them in turn builds them.
    internal static Dictionary<string, string> MainlineTips(WorldSnapshot world, IContentCatalog content, MainlinePrompt prompt)
    {
        var guidance = new Dictionary<int, TaskGuidanceView>();
        return prompt.Options.ToDictionary(o => o.Id, o => OnePreview(world, content, prompt, o, guidance), StringComparer.Ordinal);
    }

    // One option that can't be previewed must not cost the others their tooltips.
    private static string OnePreview(WorldSnapshot world, IContentCatalog content, MainlinePrompt prompt, MainlineOption opt, Dictionary<int, TaskGuidanceView>? guidance)
    {
        try
        {
            return MainlinePreviewer.BuildPreview(world, content, prompt, opt, guidance);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"GUIXU_CLEAR_CHOICES_MAINLINE_ERR ({prompt.Id}/{opt.Id}): {ex.Message}");
            return opt.Enabled ? MainlinePreviewer.NotPreviewed() : string.Empty;
        }
    }

    private static T? FindFirstChildByName<T>(Node root, string name) where T : Node
    {
        if (root is T match && root.Name == name) return match;
        foreach (Node child in root.GetChildren())
        {
            T? found = FindFirstChildByName<T>(child, name);
            if (found != null) return found;
        }
        return null;
    }

    private static EventOption? MatchEventOption(
        string buttonName,
        int index,
        IReadOnlyList<EventOption> options,
        Dictionary<string, EventOption> byId)
    {
        if (buttonName.StartsWith("RoadChoice_", StringComparison.Ordinal))
        {
            string id = buttonName.Substring("RoadChoice_".Length);
            if (byId.TryGetValue(id, out var opt)) return opt;
        }
        if (buttonName.StartsWith("EncounterAction_", StringComparison.Ordinal))
        {
            string id = buttonName.Substring("EncounterAction_".Length);
            if (byId.TryGetValue(id, out var opt)) return opt;
        }
        return index >= 0 && index < options.Count ? options[index] : null;
    }
}

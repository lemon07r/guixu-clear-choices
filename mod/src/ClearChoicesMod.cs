using System;
using Godot;
using HarmonyLib;
using Xgame.GodotPresentation.Bootstrap;
using Xgame.Infrastructure.Modding;

namespace ClearChoices;

public static class ClearChoicesMod
{
    [ModInitializer]
    public static void Initialize(ModCodeContext context)
    {
        ModConfig.Load(context.Folder);
        var harmony = new Harmony(context.ModId);
        ChoiceTooltipPatches.Apply(harmony);

        try
        {
            var processMethod = AccessTools.Method(typeof(GameBootstrap), nameof(GameBootstrap._Process));
            if (processMethod != null)
            {
                harmony.Patch(processMethod, postfix: new HarmonyMethod(typeof(ClearChoicesMod), nameof(OnProcess)));
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine("GUIXU_CLEAR_CHOICES_UI_PATCH_SKIPPED: " + ex.Message);
        }

        Console.WriteLine("GUIXU_CLEAR_CHOICES_READY: " + context.ModId);
    }

    private static bool _hotkeyHeld;

    private static void OnProcess(GameBootstrap __instance)
    {
        try
        {
            bool pressed = Input.IsKeyPressed(Key.F9)
                && (Input.IsKeyPressed(Key.Ctrl) || Input.IsKeyPressed(Key.Meta));
            if (pressed && !_hotkeyHeld)
            {
                ClearChoicesPanel.Toggle(__instance);
            }
            _hotkeyHeld = pressed;
        }
        catch (Exception ex)
        {
            Console.WriteLine("GUIXU_CLEAR_CHOICES_TICK_ERROR: " + ex.Message);
        }
    }
}

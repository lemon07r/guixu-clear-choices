using System;
using System.Reflection;
using HarmonyLib;
using Xgame.Application.Combat;
using Xgame.Application.World;

namespace ClearChoices;

// Previews run real game rules. While one runs, the game's global observers read as unset, but only on its own thread:
// nothing is overwritten, so other threads keep reporting and nothing has to be restored.
internal sealed class QuietScope : IDisposable
{
    [ThreadStatic] private static int _depth;

    // While false, nothing that could reach an observer may run.
    public static bool Hooked { get; private set; }

    public QuietScope() => _depth++;

    public void Dispose() => _depth--;

    private static MethodBase?[] Getters() => new MethodBase?[]
    {
        AccessTools.PropertyGetter(typeof(CashLedger), nameof(CashLedger.Sink)),
        AccessTools.PropertyGetter(typeof(BalanceProbe), nameof(BalanceProbe.Sink)),
        AccessTools.PropertyGetter(typeof(MainlineService), nameof(MainlineService.FacadeObserved)),
        AccessTools.PropertyGetter(typeof(MainlineService), nameof(MainlineService.MissingSceneObserved)),
        AccessTools.PropertyGetter(typeof(MainlineService), nameof(MainlineService.MissingTextObserved)),
        AccessTools.PropertyGetter(typeof(MainlineService), nameof(MainlineService.QiyuHookFaulted)),
        AccessTools.PropertyGetter(typeof(CombatService), nameof(CombatService.MinorCombatantObserved)),
    };

    public static void Apply(Harmony harmony) => Apply(harmony, Getters());

    internal static void Apply(Harmony harmony, MethodBase?[] getters)
    {
        Hooked = false;
        try
        {
            foreach (MethodBase? getter in getters) harmony.Patch(getter, prefix: new HarmonyMethod(typeof(QuietScope), nameof(IsHeard)));
            Hooked = true;
        }
        catch (Exception ex)
        {
            Console.WriteLine("GUIXU_CLEAR_CHOICES_QUIET_PATCH_SKIPPED: " + ex.Message);
        }
    }

    // Skipping the getter leaves its result null.
    private static bool IsHeard() => _depth == 0;
}

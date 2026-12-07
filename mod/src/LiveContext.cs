using System.Reflection;
using HarmonyLib;
using Xgame.Domain.World;
using Xgame.GodotPresentation.Navigation;
using Xgame.GodotPresentation.Ui;

namespace ClearChoices;

internal static class LiveContext
{
    private static readonly FieldInfo? SharedContextField =
        AccessTools.Field(typeof(ItemCodexWindow), "_shared");

    public static bool TryGet(out ScreenContext? context, out WorldSnapshot? world, out WorldCharacter? player)
    {
        context = null;
        world = null;
        player = null;
        try
        {
            context = SharedContextField?.GetValue(null) as ScreenContext;
            if (context == null)
            {
                return false;
            }
            world = context.GetActiveWorld();
            player = world?.PlayerCharacter;
            return true;
        }
        catch
        {
            return false;
        }
    }
}

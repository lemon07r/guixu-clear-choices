using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Godot;
using Xgame.Domain.Content;
using Xgame.GodotPresentation.Ui;

namespace ClearChoices;

// Workshop ships one DLL to every game branch. Game members that an older branch lacks are used only through here.
internal static class GameCompat
{
    private static readonly MethodInfo? GoldenMethod = typeof(InkSkin).GetMethods().FirstOrDefault(m =>
        m.Name == "Golden" && m.GetParameters() is { Length: > 0 } p && p[0].ParameterType == typeof(Button) && p.Skip(1).All(x => x.HasDefaultValue));

    private static readonly PropertyInfo? TierScaleProperty = typeof(GearLinesDefinition).GetProperty("UntieredTierScale");

    public static IReadOnlyList<double>? UntieredTierScale(GearLinesDefinition gear) =>
        TierScaleProperty?.GetValue(gear) as IReadOnlyList<double>;

    // The game adds optional parameters to its records in most updates, which breaks a compiled constructor call.
    public static T Create<T>(params object?[] leading)
    {
        ConstructorInfo ctor = typeof(T).GetConstructors().MaxBy(c => c.GetParameters().Length)!;
        return (T)ctor.Invoke(leading.Concat(ctor.GetParameters().Skip(leading.Length).Select(p => p.DefaultValue)).ToArray());
    }

    public static void Golden(Button button)
    {
        if (GoldenMethod == null)
        {
            InkSkin.VenueButton(button);
            return;
        }
        GoldenMethod.Invoke(null, GoldenMethod.GetParameters().Select((p, i) => i == 0 ? button : p.DefaultValue).ToArray());
    }
}

using System;
using System.Reflection;
using Godot;
using HarmonyLib;

namespace ClearChoices;

internal static class PatchUtil
{
    public static void TryPatch(
        Harmony harmony,
        MethodBase? target,
        Type patchType,
        string? prefix = null,
        string? postfix = null)
    {
        if (target == null)
        {
            Console.WriteLine($"GUIXU_CLEAR_CHOICES_PATCH_MISSING: {patchType.Name}.{postfix ?? prefix ?? "?"}");
            return;
        }
        HarmonyMethod? pre = prefix != null ? new HarmonyMethod(patchType, prefix) : null;
        HarmonyMethod? post = postfix != null ? new HarmonyMethod(patchType, postfix) : null;
        try
        {
            harmony.Patch(target, prefix: pre, postfix: post);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"GUIXU_CLEAR_CHOICES_PATCH_ERR: {patchType.Name}.{postfix ?? prefix ?? "?"}: {ex.Message}");
        }
    }

    public static AccessTools.FieldRef<T, TField>? SafeFieldRef<T, TField>(string name)
    {
        try
        {
            return AccessTools.FieldRefAccess<T, TField>(name);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"GUIXU_CLEAR_CHOICES_FIELD_MISSING ({typeof(T).Name}.{name}): {ex.Message}");
            return null;
        }
    }

    public static string MergeTooltip(string? existing, string addition)
    {
        string lead = (existing ?? string.Empty).Trim();
        string tail = (addition ?? string.Empty).Trim();
        if (lead.Length == 0)
        {
            return tail;
        }
        if (tail.Length == 0 || lead.Contains(tail, StringComparison.Ordinal))
        {
            return lead;
        }
        return LedgerFit.Wrap(lead + "\n" + tail);
    }

    public static void SetTooltip(Control control, string title, string body, bool append = true)
    {
        if (!GodotObject.IsInstanceValid(control) || string.IsNullOrWhiteSpace(body))
        {
            return;
        }
        control.TooltipText = append ? MergeTooltip(control.TooltipText, body) : body.Trim();
        if (!string.IsNullOrWhiteSpace(title))
        {
            control.SetMeta("tooltip_title", title);
        }
        if (control.MouseFilter == Control.MouseFilterEnum.Ignore)
        {
            control.MouseFilter = Control.MouseFilterEnum.Pass;
        }
    }

    public static string? FindChildLabelText(Node root)
    {
        foreach (Node child in root.GetChildren())
        {
            if (child is Label lbl && !string.IsNullOrWhiteSpace(lbl.Text))
            {
                return lbl.Text;
            }
            string? nested = FindChildLabelText(child);
            if (nested != null)
            {
                return nested;
            }
        }
        return null;
    }
}

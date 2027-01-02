using System;
using System.Collections.Generic;
using System.Text;
using Xgame.Application.Contracts;
using Xgame.GodotPresentation.Ui;

namespace ClearChoices;

public static class PreviewText
{
    public static bool? ForceEnglish { get; set; }
    public static bool DisableGodotIcalls { get; set; }

    public static bool IsEnglish
    {
        get
        {
            if (ForceEnglish.HasValue)
            {
                return ForceEnglish.Value;
            }
            if (DisableGodotIcalls)
            {
                return false;
            }
            try
            {
                return UiText.English;
            }
            catch
            {
                return false;
            }
        }
    }

    public static string L(string zh, string en) => IsEnglish ? en : zh;

    public static string T(string zh)
    {
        if (string.IsNullOrEmpty(zh))
        {
            return string.Empty;
        }
        if (DisableGodotIcalls || ForceEnglish == false)
        {
            return zh;
        }
        try
        {
            return UiText.T(zh);
        }
        catch
        {
            return zh;
        }
    }

    public static string NpcName(string name)
    {
        if (string.IsNullOrEmpty(name))
        {
            return string.Empty;
        }
        if (DisableGodotIcalls || ForceEnglish == false)
        {
            return name;
        }
        try
        {
            return UiText.NpcName(name);
        }
        catch
        {
            return name;
        }
    }

    public static string ItemName(IContentCatalog content, string itemId)
    {
        if (string.IsNullOrEmpty(itemId))
        {
            return string.Empty;
        }
        return T(content.Items.NameOf(itemId));
    }

    public static string Signed(int delta) => delta >= 0 ? $"+{delta}" : $"−{-delta}";
    public static string Signed(long delta) => delta >= 0 ? $"+{delta}" : $"−{-delta}";

    public sealed class LedgerBuilder
    {
        private readonly List<string> _lines = new();
        private readonly HashSet<string> _seenRows = new(StringComparer.Ordinal);
        private readonly List<string> _tails = new();
        private readonly int _maxRows;

        public LedgerBuilder(int maxRows = 16)
        {
            _maxRows = maxRows;
        }

        public int Count => _lines.Count + _tails.Count;
        public bool HasRows => _lines.Count > 0 || _tails.Count > 0;

        public void Group(string title)
        {
            if (!string.IsNullOrWhiteSpace(title))
            {
                _seenRows.Clear();
                _lines.Add(TooltipLedger.Group(title));
            }
        }

        public void Row(TooltipLedger.Tone tone, string label, string value)
        {
            if (string.IsNullOrWhiteSpace(label) && string.IsNullOrWhiteSpace(value))
            {
                return;
            }
            string row = TooltipLedger.Row(tone, new[] { label, value });
            if (!_seenRows.Add(row))
            {
                return;
            }
            if (_lines.Count < _maxRows)
            {
                _lines.Add(row);
            }
            else if (_lines.Count == _maxRows)
            {
                _lines.Add(TooltipLedger.Row(TooltipLedger.Tone.Muted, new[] { L("更多", "More"), "…" }));
            }
        }

        public void Tail(string note)
        {
            if (!string.IsNullOrWhiteSpace(note) && !_tails.Contains(note))
            {
                _tails.Add(note.Trim());
            }
        }

        public string Build(string existingLead = "", bool wrap = true)
        {
            var sb = new StringBuilder();
            string lead = (existingLead ?? string.Empty).Trim();
            if (lead.Length > 0)
            {
                sb.Append(lead);
            }
            foreach (string line in _lines)
            {
                if (sb.Length > 0) sb.Append('\n');
                sb.Append(line);
            }
            foreach (string tail in _tails)
            {
                if (sb.Length > 0) sb.Append('\n');
                sb.Append(tail);
            }
            return wrap ? LedgerFit.Wrap(sb.ToString()) : sb.ToString();
        }
    }
}

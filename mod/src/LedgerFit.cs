using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Xgame.GodotPresentation.Ui;

namespace ClearChoices;

// The game's ledger never wraps: a long value pushes its label out and is then cut off. Long cells go on to further rows,
// and long titles too.
public static class LedgerFit
{
    // ItemTooltip.CardWidth allows 40% of the fixed 3840 canvas; LedgerNaturalWidth adds 76 of padding and a column gap.
    public const int Room = 3840 * 2 / 5 - 76 - 48;
    private const int FontSize = 44;

    // Advance widths of ' '..'~' in the game's body font (LXGW WenKai GB Lite), in thousandths of the font size.
    private static readonly int[] Ascii =
    {
        350, 350, 350, 600, 600, 800, 700, 350, 350, 350, 500, 600, 350, 350, 350, 350, 600, 600, 600, 600, 600, 600, 600, 600, 600, 600, 350, 350, 600, 600, 600, 600,
        784, 690, 650, 703, 728, 638, 582, 752, 700, 375, 492, 630, 547, 855, 738, 745, 618, 745, 635, 617, 577, 710, 620, 880, 600, 600, 600, 350, 350, 350, 600, 500,
        500, 575, 573, 530, 575, 543, 370, 580, 588, 263, 301, 510, 263, 816, 588, 562, 572, 576, 430, 510, 360, 590, 490, 730, 500, 500, 490, 350, 350, 350, 600,
    };

    // A word, or one wide character with the punctuation that may not start a line.
    private static readonly Regex Piece = new(@"[^\s\u2E80-\uFFFF]+[\u3001\u3002\uFF09\uFF0C\uFF1A\uFF1B]*|\s+|(?:[\uD800-\uDBFF][\uDC00-\uDFFF]|[\u2E80-\uFFFF])[\u3001\u3002\uFF01\uFF09\uFF0C\uFF1A\uFF1B\uFF1F]*", RegexOptions.Compiled);

    public static int Width(string text) => (int)Math.Ceiling(text.EnumerateRunes().Select(r => r.IsBmp ? (char)r.Value : '\uFFFF').Sum(c => c is >= ' ' and <= '~' ? Ascii[c - ' ']
        : c is '·' or (>= '\u2018' and <= '\u201D') ? 350 : c is '−' or '×' ? 600 : c < '\u2000' ? 800 : 1000) * FontSize / 1000.0);

    public static string Wrap(string text)
    {
        if (TooltipLedger.Parse(text) is not { } table) return text;
        var rows = table.Lines.Where(l => !l.IsGroup).ToArray();
        if (rows.Any(r => r.Cells.Count != 2)) return text;
        int label = rows.Select(r => Width(r.Cells[0])).DefaultIfEmpty().Max(), value = rows.Select(r => Width(r.Cells[1])).DefaultIfEmpty().Max();
        if (label + value <= Room && table.Lines.All(l => Width(l.Title) <= Room)) return text;
        label = Math.Min(label, Math.Max(Room * 2 / 5, Room - value));

        var lines = new List<string>();
        if (table.Lead.Length > 0) lines.Add(table.Lead);
        foreach (TooltipLedger.Line line in table.Lines)
        {
            if (line.IsGroup)
            {
                lines.AddRange(Split(line.Title, Room).Select(TooltipLedger.Group));
                continue;
            }
            List<string> labels = Split(line.Cells[0], label), values = Split(line.Cells[1], Room - label);
            for (int i = 0; i < Math.Max(labels.Count, values.Count); i++)
            {
                lines.Add(TooltipLedger.Row(line.Tone, new[] { labels.ElementAtOrDefault(i) ?? "", values.ElementAtOrDefault(i) ?? "" }, line.Dim.ToArray()));
            }
        }
        if (table.Tail.Length > 0) lines.Add(table.Tail);
        return string.Join("\n", lines);
    }

    private static List<string> Split(string text, int room)
    {
        var lines = new List<string>();
        string line = "";
        foreach (string piece in Piece.Matches(text).SelectMany(m => Width(m.Value) <= room ? new[] { m.Value } : m.Value.EnumerateRunes().Select(r => r.ToString())))
        {
            if (line.Length > 0 && Width((line + piece).TrimEnd()) > room)
            {
                lines.Add(line.Trim());
                line = "";
            }
            line += piece;
        }
        if (line.Trim().Length > 0) lines.Add(line.Trim());
        return lines;
    }
}

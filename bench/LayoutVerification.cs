using System;
using System.Linq;
using ClearChoices;
using HarmonyLib;
using Xgame.GodotPresentation.Ui;

namespace ClearChoicesBench;

// Watches every ledger the previewers hand to the game, in any suite, for rows that don't fit the tooltip.
internal static class LayoutVerification
{
    private static int _tables, _wrapped;

    public static void Watch()
    {
        var harmony = new Harmony("clear.choices.layout");
        harmony.Patch(AccessTools.Method(typeof(PreviewText.LedgerBuilder), nameof(PreviewText.LedgerBuilder.Build)), postfix: new HarmonyMethod(typeof(LayoutVerification), nameof(AfterBuild)));
        harmony.Patch(AccessTools.Method(typeof(Luck), nameof(Luck.Agreed)), postfix: new HarmonyMethod(typeof(LayoutVerification), nameof(AfterAgreed)));
    }

    private static void AfterBuild(bool wrap, string __result)
    {
        if (wrap) Check(__result);
    }

    private static void AfterAgreed(string? __result) => Check(__result ?? "");

    public static (int Label, int Value) Columns(string text)
    {
        var rows = TooltipLedger.Parse(text)?.Lines.Where(l => !l.IsGroup).ToArray() ?? Array.Empty<TooltipLedger.Line>();
        return rows.Length == 0 ? (0, 0) : (rows.Max(r => LedgerFit.Width(r.Cells[0])), rows.Max(r => LedgerFit.Width(r.Cells[^1])));
    }

    // The values of a ledger as they read before long ones were wrapped, without spaces, for tests about what they say.
    public static string Values(string text) =>
        string.Concat(TooltipLedger.Parse(text)!.Lines.Where(l => !l.IsGroup).Select(l => (l.Cells[0].Length > 0 ? "\n" : "") + l.Cells[1].Replace(" ", "")));

    private static void Check(string text)
    {
        if (TooltipLedger.Parse(text) is not { } table) return;
        System.Threading.Interlocked.Increment(ref _tables);
        if (table.Lines.Any(l => !l.IsGroup && l.Cells[0].Length == 0)) System.Threading.Interlocked.Increment(ref _wrapped);
        (int label, int value) = Columns(text);
        if (label + value > LedgerFit.Room || table.Lines.Any(l => l.IsGroup && LedgerFit.Width(l.Title) > LedgerFit.Room))
        {
            Console.WriteLine($"WIDE {label}+{value} of {LedgerFit.Room}: {text.Replace("\n", " / ")}");
            Wide++;
        }
    }

    public static int Wide { get; private set; }

    public static void Report(Action<bool, string> assert)
    {
        Console.WriteLine("\n=== [20] Rows Fit the Tooltip ===");
        // Measured in the real game at 1920x1080, where one pixel is two canvas units.
        const string Seen = "A Delivery to Make (Ask Feng Niancheng what brought them to see";
        assert(Math.Abs(LedgerFit.Width(Seen) - 2 * 698) < 50, $"Text width {LedgerFit.Width(Seen)} is off from the 1396 the game draws");

        foreach (var (label, value) in new[]
        {
            ("Quest Accepted", "Out for Herbs (Seven-Leaf Spirit Herb 0/2 · Lannan Seed Nursery) and then back to the old man's hut before the month is over"),
            ("接取任务", "采药去（七叶灵草 0/2 · 岚南种圃），再把采到的灵草送回老人的旧屋，并在本月之内向他回话，问清他当年为何离开宗门，以及那封信的来历"),
            ("If their realm is at least as high as yours and they bear a grudge against you", "They may attack on the spot"),
            ("Long id", new string('x', 90)),
            ("任务接取", new string('甲', 28) + "𠮷"),
            ("Long id", string.Concat(Enumerable.Repeat("x𠮷", 40))),
        })
        {
            var lb = new PreviewText.LedgerBuilder();
            lb.Group("Outcome Preview");
            lb.Row(TooltipLedger.Tone.Gain, label, value);
            lb.Row(TooltipLedger.Tone.Plain, "Time", "+1 day");
            lb.Tail("note");
            string raw = lb.Build(wrap: false), text = lb.Build();
            (int a, int b) = Columns(raw);
            (int c, int d) = Columns(text);
            var table = TooltipLedger.Parse(text)!;
            var rows = table.Lines.Where(l => !l.IsGroup).ToArray();
            string Joined(int cell) => string.Concat(rows.SkipLast(1).Select(r => r.Cells[cell])).Replace(" ", "");
            assert(a + b > LedgerFit.Room && c + d <= LedgerFit.Room && rows.Length > 2, $"Long row still too wide ({c}+{d} of {LedgerFit.Room}):\n{text}");
            assert(Joined(0) == label.Replace(" ", "") && Joined(1) == value.Replace(" ", "") && rows[..^1].All(r => r.Tone == TooltipLedger.Tone.Gain) && table.Tail == "note", $"Wrapping lost text, colour or the note:\n{text}");
            assert(rows.All(r => r.Cells[1].Length == 0 || !"，。、）；：".Contains(r.Cells[1][0])), $"A line starts with punctuation:\n{text}");
            assert(text.EnumerateRunes().All(r => r != System.Text.Rune.ReplacementChar), $"A character was split in two:\n{text}");
            assert(LedgerFit.Wrap(text) == text, "Wrapping twice changes nothing");
        }
        // Each pair of surrogates is one character, so this row fits the game's tooltip exactly.
        string pair = TooltipLedger.Row(TooltipLedger.Tone.Plain, new[] { "任务接取", new string('甲', 27) + "𠮷" });
        assert(LedgerFit.Wrap(pair) == pair, $"A row that fits was wrapped:\n{LedgerFit.Wrap(pair)}");
        assert(Wide == 0, $"{Wide} ledger(s) are wider than the tooltip");
        Console.WriteLine($"  PASS: {_tables} ledgers checked, {_wrapped} of them had long rows wrapped.");
    }
}

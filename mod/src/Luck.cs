using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Xgame.Application.Society;
using Xgame.Domain.World;
using Xgame.GodotPresentation.Ui;

namespace ClearChoices;

// The game rolls from the world seed, so running a choice in the real world already yields its coming result. Agreed()
// runs it only under fixed trial seeds and keeps the lines they all share, so nothing shown can depend on the real roll,
// unless the player turned on real rolls in F7.
// That is a sample, so a choice that rolls always says so. The hook only counts seed use; it never changes what the game gets.
public static class Luck
{
    public readonly record struct Outcome(bool Ok, string Text);

    private static readonly int[] TrialSeeds = { 0x2F6E2B1, 0x5BD1E995, 0x1B873593, 0x4CF5AD43, 0x38495AB5, 0x7A3D2E1F };
    private const int TrialsWithoutRolls = 2;

    [ThreadStatic] private static bool _counting;
    [ThreadStatic] private static int _rolls;

    public static bool Hooked { get; internal set; }

    public static void Apply(Harmony harmony)
    {
        try
        {
            var counter = new HarmonyMethod(typeof(Luck), nameof(AfterSeedRead));
            harmony.Patch(AccessTools.Method(typeof(DeterministicRng), nameof(DeterministicRng.DeriveSeed)), postfix: counter);
            // Remembered by the game after the first read, which would hide the later ones.
            harmony.Patch(AccessTools.Method(typeof(TasteRules), nameof(TasteRules.Of)), postfix: counter);
            Hooked = true;
        }
        catch (Exception ex)
        {
            Console.WriteLine("GUIXU_CLEAR_CHOICES_LUCK_PATCH_SKIPPED: " + ex.Message);
        }
    }

    // Seed 0 marks facts that are the same in every world, such as a person's looks.
    private static void AfterSeedRead(int worldSeed)
    {
        if (_counting && worldSeed != 0) _rolls++;
    }

    public static T? Count<T>(Func<T?> choice, out int rolls)
    {
        (bool counting, int before) = (_counting, _rolls);
        (_counting, _rolls) = (true, 0);
        try
        {
            return choice();
        }
        finally
        {
            rolls = _rolls;
            (_counting, _rolls) = (counting, before);
        }
    }

    // Null when the choice can't be run or compared, so nothing may be said about it.
    public static string? Agreed(WorldSnapshot world, Func<WorldSnapshot, Outcome?> choice)
    {
        try
        {
            if (RealRolls.On) return Real(world, choice);
            bool luck = !Hooked;
            Outcome? first = null;
            string[] lines = Array.Empty<string>();
            for (int i = 0; i < (luck ? TrialSeeds.Length : TrialsWithoutRolls); i++)
            {
                WorldSnapshot trial = world with { WorldSeed = TrialSeeds[i] };
                if (Count(() => choice(trial), out int rolls) is not { } outcome) return null;
                string[] own = outcome.Text.Split('\n');
                luck |= rolls > 0 || (first != null && outcome != first);
                lines = first == null ? own : first.Value.Ok != outcome.Ok ? Array.Empty<string>() : lines.Where(own.Contains).ToArray();
                first ??= outcome;
                if (i > 0 && OnlyHeader(lines)) break;
            }
            if (luck) return WithNote(lines);
            return first is { Ok: true } agreed ? LedgerFit.Wrap(agreed.Text) : null;
        }
        catch (Exception ex)
        {
            Console.WriteLine("GUIXU_CLEAR_CHOICES_DRYRUN_SKIPPED: " + ex.Message);
            return null;
        }
    }

    // Seed reads can't decide on the note: the game also reads it for things the choice doesn't touch, and remembers some of them.
    private static string? Real(WorldSnapshot world, Func<WorldSnapshot, Outcome?> choice)
    {
        if (choice(world) is not { } outcome) return null;
        if (TrialSeeds.All(seed => choice(world with { WorldSeed = seed }) == outcome)) return LedgerFit.Wrap(outcome.Text);
        var lb = new PreviewText.LedgerBuilder();
        lb.Tail(RealRolls.Note);
        return lb.Build(outcome.Text);
    }

    private static string Header => TooltipLedger.Group(PreviewText.L("结果预览", "Outcome Preview"));

    private static bool OnlyHeader(string[] lines) => lines.All(l => l == Header);

    private static string WithNote(string[] lines)
    {
        bool nothing = OnlyHeader(lines);
        var lb = new PreviewText.LedgerBuilder();
        lb.Tail(nothing
            ? PreviewText.L("结果看运气，无法预知。", "The result depends on chance and can't be shown.")
            : PreviewText.L("此项看运气：只列出几次试算都相同的结果，少见的结果可能不同。", "Involves chance: lists only what several trial runs agree on. Rare results may differ."));
        return lb.Build(nothing ? Header : string.Join("\n", lines));
    }
}

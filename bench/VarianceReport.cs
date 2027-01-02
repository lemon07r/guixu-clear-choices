using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using ClearChoices;
using HarmonyLib;
using Xgame.Application.World;
using Xgame.Application.World.Rootless;
using Xgame.Domain.Content;
using Xgame.Domain.World;
using Xgame.GodotPresentation.Navigation;
using Xgame.Infrastructure.Content;

namespace ClearChoicesBench;

// Brute force: what does each choice give under many other rolls? Used to judge the cheap check that ships.
internal static class VarianceReport
{
    private const int Others = 40;
    private static int _salt;

    private static void Reroll(ref int worldSeed)
    {
        if (_salt != 0 && worldSeed != 0) worldSeed += _salt;
    }

    public static int Run()
    {
        string[] walks = { "story:0", "story:1", "rootless:0", "side:0", "side:1", "events:0" };
        string[] logs = Task.WhenAll(walks.Select(w => PurityVerification.Play(w + ":vary"))).GetAwaiter().GetResult();
        foreach (string line in logs.SelectMany(l => PurityVerification.Lines(l, "VAR")).Distinct().OrderBy(l => l, StringComparer.Ordinal)) Console.WriteLine(line);
        foreach (var (tag, names) in new[] { ("TIME ", new[] { "option, two seeds", "option, now" }), ("DIALOGUE ", new[] { "dialogue, v0.4.1", "dialogue, now" }) })
        {
            double[][] times = logs.SelectMany(l => PurityVerification.Lines(l, tag)).Select(l => l.Split(' ').Skip(1).Select(t => double.Parse(t, System.Globalization.CultureInfo.InvariantCulture)).ToArray()).ToArray();
            for (int i = 0; i < names.Length; i++)
            {
                double[] sorted = times.Select(t => t[i]).Order().ToArray();
                Console.WriteLine(FormattableString.Invariant($"{names[i]}: {sorted.Length}, median {sorted[sorted.Length / 2]:0.0} ms, p95 {sorted[sorted.Length * 95 / 100]:0.0} ms, max {sorted[^1]:0.0} ms"));
            }
        }
        return 0;
    }

    public static void Story(WorldSnapshot world, JsonContentCatalog content, MainlinePrompt prompt)
    {
        TimeDialogue(world, content, prompt);
        foreach (MainlineOption option in prompt.Options.Where(o => o.Enabled && !o.Exit))
        {
            if (MainlineService.ItemPick(world, content, prompt.Id, option.Id) != null) continue;
            Luck.Outcome? Raw(WorldSnapshot w) => MainlinePreviewer.Raw(w, content, prompt.Id, option.Id);
            Luck.Outcome? actual = Luck.Count(() => Raw(world), out int rolls);
            var all = Variants(world, Raw);

            string Shipped() => MainlinePreviewer.BuildPreview(world, content, prompt, option);
            bool OldCatches() => Old(world, content, prompt.Id, option.Id);
            string tip = Shipped();
            bool old = OldCatches();
            double[] shippedMs = new double[3], oldMs = new double[3];
            for (int i = 0; i < 3; i++)
            {
                var sw = Stopwatch.StartNew();
                OldCatches();
                oldMs[i] = sw.Elapsed.TotalMilliseconds;
                sw.Restart();
                Shipped();
                shippedMs[i] = sw.Elapsed.TotalMilliseconds;
            }
            if (rolls > 0 && !tip.Contains("看运气", StringComparison.Ordinal)) Console.WriteLine($"VAR unnoted {prompt.Id}/{option.Id}: {tip.Replace("\n", " / ")}");
            Console.WriteLine($"VAR story {prompt.Id}/{option.Id} differ={all.Count(o => o != actual)}/{all.Count} ok_flips={all.Count(o => o?.Ok != actual?.Ok)} rolls={rolls} old_hides={old} new_hides={actual is { } a && LedgerFit.Wrap(a.Text).Split('\n').Except(tip.Split('\n')).Any()} noted={tip.Contains("看运气", StringComparison.Ordinal)}");
            Console.WriteLine(FormattableString.Invariant($"TIME {oldMs.Order().ElementAt(1):0.0} {shippedMs.Order().ElementAt(1):0.0}"));
        }
    }

    // v0.4.1 ran each option once, in the real world, while the dialogue opened.
    private static void TimeDialogue(WorldSnapshot world, JsonContentCatalog content, MainlinePrompt prompt)
    {
        void First()
        {
            TaskGuidanceView before = TaskGuidanceService.Query(world, content);
            foreach (MainlineOption o in prompt.Options.Where(o => o.Enabled && !o.Exit && MainlineService.ItemPick(world, content, prompt.Id, o.Id) == null))
            {
                MainlineActionResult result = RootlessMainlineService.Enabled(world, content) && !MainlineService.IsSharedScene(prompt.Id)
                    ? RootlessMainlineService.Act(world, content, prompt.Id, o.Id) : MainlineService.Act(world, content, prompt.Id, o.Id);
                MainlinePreviewer.FormatDiff(world, content, result, before);
            }
        }
        double Median(Action run) => Enumerable.Range(0, 3).Select(_ => { var sw = Stopwatch.StartNew(); run(); return sw.Elapsed.TotalMilliseconds; }).Order().ElementAt(1);
        First();
        ChoiceTooltipPatches.MainlineTips(world, content, prompt);
        Console.WriteLine(FormattableString.Invariant($"DIALOGUE {Median(First):0.0} {Median(() => ChoiceTooltipPatches.MainlineTips(world, content, prompt)):0.0}"));
    }

    // The check this replaced: two other seeds, ignoring any that changed whether the choice works at all.
    private static bool Old(WorldSnapshot world, JsonContentCatalog content, string promptId, string optionId)
    {
        TaskGuidanceView before = TaskGuidanceService.Query(world, content);
        (bool Ok, string Text) Once(WorldSnapshot w)
        {
            MainlineActionResult result = RootlessMainlineService.Enabled(w, content) && !MainlineService.IsSharedScene(promptId)
                ? RootlessMainlineService.Act(w, content, promptId, optionId)
                : MainlineService.Act(w, content, promptId, optionId);
            return (result.Ok, MainlinePreviewer.FormatDiff(w, content, result, before));
        }
        var actual = Once(world);
        var others = new[] { 0x2F6E2B1, 0x5BD1E995 }.Select(mask => Once(world with { WorldSeed = world.WorldSeed ^ mask })).ToArray();
        return others.Any(o => o.Ok == actual.Ok && actual.Text.Split('\n').Except(o.Text.Split('\n')).Any());
    }

    // Half with other world seeds, half with the same world and every stream rolled again.
    private static List<T> Variants<T>(WorldSnapshot world, Func<WorldSnapshot, T> run)
    {
        var all = Enumerable.Range(1, Others).Select(i => run(world with { WorldSeed = i * 7919 })).ToList();
        for (int i = 1; i <= Others; i++)
        {
            _salt = i * 104729;
            all.Add(run(world with { }));
        }
        _salt = 0;
        return all;
    }

    public static void Hook() => new Harmony("clear.choices.variance").Patch(
        AccessTools.Method(typeof(DeterministicRng), nameof(DeterministicRng.DeriveSeed)), prefix: new HarmonyMethod(typeof(VarianceReport), nameof(Reroll)));

    public static void Events(JsonContentCatalog content, WorldSnapshot world)
    {
        string cast = world.Characters.First(c => c.PersonId != world.PlayerPersonId && c.IsAlive).PersonId;
        foreach (bool reveal in new[] { false, true })
        {
            ModConfig.Current.RevealHiddenSituations = reveal;
            foreach (EventTemplateDefinition template in content.Events.All.Where(t => t.OptionList.Count > 0))
            {
                bool figure = template.HasCast || PendingChoiceEvent.IsDoorKind(template.Kind);
                var choice = new PendingChoiceEvent(template.Title, template.Body, template.OptionList, template.Kind, FigurePersonId: figure ? cast : null);
                var actual = RoadEventPreviewer.BuildPreviews(content, world, choice);
                var all = Variants(world, w => RoadEventPreviewer.BuildPreviews(content, w, choice));
                foreach (EventOptionDefinition option in template.OptionList)
                {
                    int differ = all.Count(v => v.GetValueOrDefault(option.Id) != actual.GetValueOrDefault(option.Id));
                    if (differ > 0) Console.WriteLine($"VAR event reveal={reveal} {template.Kind}/{option.Id} differ={differ}/{all.Count} sees={RoadEventRules.SeesThrough(world, content, figure ? cast : null)} {actual.GetValueOrDefault(option.Id)?.Replace("\n", " / ")}");
                }
            }
        }
        WorldSnapshot recall = RecollectionService.Begin(world);
        foreach (string beat in new[] { "yabian", "lukou", "insight", "home" })
        foreach (string option in new[] { "climb", "rope", "leave", "sell_some", "keep", "tell", "take", "go", "continue" })
        {
            string Tip(WorldSnapshot w) => MainlinePreviewer.BuildPreview(w, content, new MainlinePrompt("recall:" + beat, "", "", Array.Empty<MainlineOption>()), new MainlineOption(option, option, true));
            int differ = Variants(recall, Tip).Count(t => t != Tip(recall));
            Console.WriteLine($"VAR recall {beat}/{option} differ={differ}");
        }
    }
}

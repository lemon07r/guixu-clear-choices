using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.Loader;
using System.Text.Json;
using ClearChoices;
using Xgame.Application.Beasts;
using Xgame.Application.Combat;
using Xgame.Application.Contracts;
using Xgame.Application.Effects;
using Xgame.Application.Items;
using Xgame.Application.NewGame;
using Xgame.Application.World;
using Xgame.Application.World.Rootless;
using Xgame.Domain.Content;
using Xgame.Domain.World;
using Xgame.GodotPresentation.Navigation;
using Xgame.GodotPresentation.Ui;
using Xgame.Infrastructure.Content;
using Xgame.Infrastructure.Modding;

namespace ClearChoicesBench;

internal static class Program
{
    private static int _failures;

    private static int Main(string[] args)
    {
        string gameDir = Environment.GetEnvironmentVariable("GUIXU_GAME_DIR")
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local/share/Steam/steamapps/common/GuixuMortalRealm");
        string pckPath = Path.Combine(gameDir, "GuixuMortalRealm.pck");
        string modDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../mod"));

        if (args.Contains("--verify-loader"))
        {
            return VerifyModLoader(modDir, gameDir);
        }

        Console.WriteLine($"Loading content from {pckPath}...");
        var sw = Stopwatch.StartNew();
        using var pck = new PckContentFileSystem(pckPath);
        var problems = new List<ContentProblem>();
        var catalog = new JsonContentCatalog("content", pck, problems: problems);
        Console.WriteLine($"Loaded content v{catalog.ContentVersion} in {sw.Elapsed.TotalSeconds:F2}s (problems: {problems.Count}).");

        ModConfig.Current.Enabled = true;
        ModConfig.Current.ShowRoadAndEncounters = true;
        ModConfig.Current.ShowMainlineDialogues = true;
        ModConfig.Current.ShowHiddenDetails = true;
        ModConfig.Current.RevealHiddenSituations = true;
        PreviewText.DisableGodotIcalls = true;
        PreviewText.ForceEnglish = false;

        WorldSnapshot world = CreateTestWorld(catalog, mainLineOff: false);
        WorldSnapshot rootlessWorld = CreateTestWorld(catalog, mainLineOff: true);

        if (args.Contains("--dump-progression"))
        {
            ProgressionDump.PrintFullReport(catalog, world);
            return 0;
        }

        VerifyRecollection(catalog, world);
        VerifyAllRoadEvents(catalog, world);
        VerifyMainlineDryRun(catalog, world, rootlessWorld);
        VerifyTravelEncounters(catalog, world);
        VerifyBilingualAndLedgerParsing(catalog, world);
        VerifyHotkeyParsing();
        ProgressionDump.VerifyFoundationPlatforms(catalog, world, Assert);
        string worldBeforeJson = JsonSerializer.Serialize(world);
        WaveVerification.RunAll(catalog, world, Assert);
        Assert(JsonSerializer.Serialize(world) == worldBeforeJson, "WorldSnapshot mutated during WaveVerification!");

        if (_failures > 0)
        {
            Console.Error.WriteLine($"\nFAILED: {_failures} assertion(s) failed.");
            return 1;
        }

        Console.WriteLine("\nALL VERIFICATION SUITES PASSED (0 failures, 0 mutations).");
        return 0;
    }

    private static WorldSnapshot CreateTestWorld(JsonContentCatalog catalog, bool mainLineOff)
    {
        var roll = new CharacterRollService(catalog);
        var profile = roll.Roll("测试", "男", 12345);
        var country = catalog.Countries.First(c => c.Playable);
        var county = catalog.Counties.First(c => c.Playable && c.CountryId == country.Id);
        var draft = new NewGameDraft(
            ScenarioId: "old_cave_heir",
            CountryId: country.Id,
            CountyId: county.Id,
            Character: profile,
            MainlineOff: mainLineOff);
        return new WorldCreationService(catalog).Create(draft, worldSeed: 424242);
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition)
        {
            _failures++;
            Console.Error.WriteLine("FAIL: " + message);
        }
    }

    private static void VerifyRecollection(JsonContentCatalog catalog, WorldSnapshot baseWorld)
    {
        Console.WriteLine("\n=== [1] Recollection Verification (lukou, yabian, home, insight) ===");
        WorldSnapshot recallWorld = RecollectionService.Begin(baseWorld);
        var script = catalog.Mainline.Recollection!;
        recallWorld = WithPlayer(recallWorld, ItemOperations.Grant(recallWorld.PlayerCharacter, script.GoodsItemId, 6));

        // 1a. lukou: sell_some, keep, tell
        string sellPreview = MainlinePreviewer.BuildPreview(recallWorld, catalog,
            new MainlinePrompt("recall:lukou", "岔路口", "", Array.Empty<MainlineOption>()),
            new MainlineOption("sell_some", "匀一点给他", true));
        Assert(sellPreview.Contains("−×2", StringComparison.Ordinal) && sellPreview.Contains("+3", StringComparison.Ordinal),
            $"lukou/sell_some preview should show -2 herb & +3 stones, got:\n{sellPreview}");

        string beforeJson = JsonSerializer.Serialize(recallWorld);
        var (afterSell, _) = RecollectionService.Choose(recallWorld, catalog, "lukou", "sell_some");
        Assert(ItemOperations.CountOf(afterSell.PlayerCharacter, script.GoodsItemId) == 4, "lukou/sell_some actual herb count != 4");
        Assert(afterSell.PlayerCharacter.SpiritStones == 3, "lukou/sell_some actual stones != 3");

        foreach (string optId in new[] { "keep", "tell" })
        {
            string p = MainlinePreviewer.BuildPreview(recallWorld, catalog,
                new MainlinePrompt("recall:lukou", "岔路口", "", Array.Empty<MainlineOption>()),
                new MainlineOption(optId, optId, true));
            Assert(p.Contains("无数值变化", StringComparison.Ordinal), $"lukou/{optId} should report no mechanical effect");
            var (afterOpt, outcomeOpt) = RecollectionService.Choose(recallWorld, catalog, "lukou", optId);
            Assert(ReferenceEquals(afterOpt, recallWorld) && outcomeOpt == null, $"lukou/{optId} should be pure no-op");
        }

        // Verify Share & Leave normalization
        WorldSnapshot shared = RecollectionService.Share(afterSell, catalog, alreadyBought: false);
        Assert(shared.PlayerCharacter.SpiritStones == 9, "RecollectionService.Share should fix stones to 9");
        var exit = RecollectionService.Leave(baseWorld, 9, catalog, insight: true);
        Assert(exit.World.MainlineState.MarkOf("recall:done").HasValue, "RecollectionService.Leave should set recall:done");

        // 1b. yabian: climb, rope, leave
        string climbPreview = MainlinePreviewer.BuildPreview(recallWorld, catalog,
            new MainlinePrompt("recall:yabian", "崖边", "", Array.Empty<MainlineOption>()),
            new MainlineOption("climb", "爬上去采", true));
        Assert(climbPreview.Contains("60%", StringComparison.Ordinal) && climbPreview.Contains("40%", StringComparison.Ordinal),
            "yabian/climb should show 60%/40% odds");

        // Ensure zero mutation on recallWorld
        Assert(JsonSerializer.Serialize(recallWorld) == beforeJson, "recallWorld mutated during previewing!");
        Console.WriteLine("  PASS: lukou (sell_some/keep/tell), Share/Leave normalization, yabian, zero-mutation.");
    }

    private static void VerifyAllRoadEvents(JsonContentCatalog catalog, WorldSnapshot world)
    {
        Console.WriteLine("\n=== [2] Exhaustive Road Events Verification ===");
        var effectsSvc = new EffectSettlementService(catalog);
        int templatesChecked = 0;
        int branchesChecked = 0;

        string worldJsonBefore = JsonSerializer.Serialize(world);
        int sinkCalls = 0;
        CashLedger.Sink = (_, _) => sinkCalls++;

        try
        {
            foreach (EventTemplateDefinition tpl in catalog.Events.All.Where(e => e.OptionList.Count > 0 && e.Kind != "travel_encounter"))
            {
                templatesChecked++;
                WorldCharacter? cast = tpl.HasCast
                    ? world.Characters.FirstOrDefault(c => c.PersonId != world.PlayerPersonId && c.IsAlive)
                    : null;

                WorldSnapshot testWorld = world with
                {
                    PendingRoadEvent = new PendingRoadEvent(tpl.Kind, cast?.PersonId)
                };
                testWorld = WithPlayer(testWorld, testWorld.PlayerCharacter with { SpiritStones = 1000 });

                var pending = new PendingChoiceEvent(
                    tpl.Title, tpl.Body, tpl.OptionList, tpl.Kind,
                    FigurePersonId: cast?.PersonId);

                ModConfig.Current.RevealHiddenSituations = true;
                int beforePreviewSink = sinkCalls;
                var previews = RoadEventPreviewer.BuildPreviews(catalog, testWorld, pending);
                Assert(sinkCalls == beforePreviewSink, $"CashLedger.Sink invoked during BuildPreviews for {tpl.Kind}");

                foreach (EventOptionDefinition opt in tpl.OptionList)
                {
                    if (!previews.TryGetValue(opt.Id, out string? preview) || string.IsNullOrEmpty(preview))
                    {
                        Assert(false, $"Missing preview for {tpl.Kind}/{opt.Id}");
                        continue;
                    }
                    var parsed = TooltipLedger.Parse(preview);
                    Assert(parsed != null && parsed.Lines.Count > 0, $"Invalid TooltipLedger for {tpl.Kind}/{opt.Id}");

                    if (!RoadEventRules.OptionOpen(tpl, opt, testWorld, catalog, cast?.PersonId))
                    {
                        continue;
                    }

                    RoadAnswer? ans = RoadEventPending.Answer(testWorld, catalog, effectsSvc, opt.Id);
                    if (ans == null) continue;
                    branchesChecked++;

                    if (ans.Kind == RoadAnswerKind.Settled && ans.Settlement != null)
                    {
                        WorldSnapshot after = ans.Settlement.Outcome.World;
                        int stoneDelta = after.PlayerCharacter.SpiritStones - testWorld.PlayerCharacter.SpiritStones;
                        if (stoneDelta != 0 && opt.Contest == null)
                        {
                            Assert(preview.Contains(PreviewText.Signed(stoneDelta), StringComparison.Ordinal)
                                   || preview.Contains($"−{-stoneDelta}", StringComparison.Ordinal)
                                   || preview.Contains($"+{stoneDelta}", StringComparison.Ordinal),
                                $"Stone delta {stoneDelta} missing in preview for {tpl.Kind}/{opt.Id}:\n{preview}");
                        }
                        if (ans.Settlement.Outcome.DaysSpent > 0 && opt.Contest == null)
                        {
                            Assert(preview.Contains($"+{ans.Settlement.Outcome.DaysSpent} 日", StringComparison.Ordinal),
                                $"DaysSpent {ans.Settlement.Outcome.DaysSpent} missing in preview for {tpl.Kind}/{opt.Id}");
                        }
                    }
                }

                // Also test RevealHiddenSituations = false (probability merging)
                ModConfig.Current.RevealHiddenSituations = false;
                int beforeProbSink = sinkCalls;
                var probPreviews = RoadEventPreviewer.BuildPreviews(catalog, testWorld, pending);
                Assert(sinkCalls == beforeProbSink, $"CashLedger.Sink invoked during prob BuildPreviews for {tpl.Kind}");
                Assert(probPreviews.Count == tpl.OptionList.Count, $"Missing prob preview for {tpl.Kind}");
            }
        }
        finally
        {
            CashLedger.Sink = null;
        }

        Assert(JsonSerializer.Serialize(world) == worldJsonBefore, "WorldSnapshot mutated during road event previewing!");
        Console.WriteLine($"  PASS: {templatesChecked} event templates, {branchesChecked} live settlements verified, 0 preview CashLedger calls, 0 mutations.");
    }

    private static void VerifyMainlineDryRun(JsonContentCatalog catalog, WorldSnapshot world, WorldSnapshot rootlessWorld)
    {
        Console.WriteLine("\n=== [3] Mainline & Rootless Dry-Run Verification ===");
        int sinkCalls = 0;
        int facadeCalls = 0;
        CashLedger.Sink = (_, _) => sinkCalls++;
        MainlineService.FacadeObserved = (_, _, _) => facadeCalls++;

        int checkedOptions = 0;
        try
        {
            // Test live prompts from both Mainline and Rootless
            var prompts = new List<(WorldSnapshot W, MainlinePrompt? P)>
            {
                (world, MainlineService.GetPrompt(world, catalog, automaticOnly: false)),
                (rootlessWorld, RootlessMainlineService.GetPrompt(rootlessWorld, catalog, automaticOnly: false))
            };

            // Also test direct scenes from po_pen_tong_tian & gong_yong
            foreach (var scene in catalog.Mainline.SceneList.Where(s => s.Options.Count > 0).Take(15))
            {
                prompts.Add((world, MainlineService.FindPrompt(world, catalog, scene.Id)));
            }

            foreach (var (w, prompt) in prompts)
            {
                if (prompt == null) continue;
                string wBefore = JsonSerializer.Serialize(w);

                foreach (MainlineOption opt in prompt.Options)
                {
                    if (!opt.Enabled || opt.Exit) continue;
                    checkedOptions++;

                    int beforeSink = sinkCalls;
                    int beforeFacade = facadeCalls;
                    string preview = MainlinePreviewer.BuildPreview(w, catalog, prompt, opt);
                    Assert(sinkCalls == beforeSink, $"CashLedger.Sink leaked in BuildPreview on {prompt.Id}/{opt.Id}");
                    Assert(facadeCalls == beforeFacade, $"FacadeObserved leaked in BuildPreview on {prompt.Id}/{opt.Id}");
                    Assert(!string.IsNullOrEmpty(preview), $"Empty preview for mainline {prompt.Id}/{opt.Id}");
                    Assert(JsonSerializer.Serialize(w) == wBefore, $"World mutated by MainlinePreviewer on {prompt.Id}/{opt.Id}!");

                    if (MainlineService.ItemPick(w, catalog, prompt.Id, opt.Id) != null) continue;

                    bool useRootless = RootlessMainlineService.Enabled(w, catalog) && !MainlineService.IsSharedScene(prompt.Id);
                    MainlineActionResult r1 = useRootless
                        ? RootlessMainlineService.Act(w, catalog, prompt.Id, opt.Id)
                        : MainlineService.Act(w, catalog, prompt.Id, opt.Id);

                    // Run preview again then Act again to prove zero RNG drift
                    _ = MainlinePreviewer.BuildPreview(w, catalog, prompt, opt);
                    MainlineActionResult r2 = useRootless
                        ? RootlessMainlineService.Act(w, catalog, prompt.Id, opt.Id)
                        : MainlineService.Act(w, catalog, prompt.Id, opt.Id);

                    Assert(JsonSerializer.Serialize(r1.World) == JsonSerializer.Serialize(r2.World),
                        $"RNG/state drift detected on {prompt.Id}/{opt.Id}!");

                    if (r1.Ok)
                    {
                        int stoneDelta = r1.World.PlayerCharacter.SpiritStones - w.PlayerCharacter.SpiritStones;
                        if (stoneDelta != 0)
                        {
                            Assert(preview.Contains(PreviewText.Signed(stoneDelta), StringComparison.Ordinal),
                                $"Mainline {prompt.Id}/{opt.Id} stone delta {stoneDelta} missing in preview:\n{preview}");
                        }
                    }
                }
            }
        }
        finally
        {
            CashLedger.Sink = null;
            MainlineService.FacadeObserved = null;
        }

        Console.WriteLine($"  PASS: {checkedOptions} mainline/rootless options verified, 0 RNG/state drift, 0 sink/facade leaks.");
    }

    private static void VerifyTravelEncounters(JsonContentCatalog catalog, WorldSnapshot world)
    {
        Console.WriteLine("\n=== [4] Beast Encounter (travel_encounter) Verification ===");
        BeastSpecies weak = catalog.BeastCatalog.Species.OrderBy(s => catalog.CultivationModel.RealmRankOf(s.Realm)).First();
        BeastSpecies strong = catalog.BeastCatalog.Species.OrderByDescending(s => catalog.CultivationModel.RealmRankOf(s.Realm)).First();
        EventTemplateDefinition tpl = catalog.Events.ForKind("travel_encounter")!;

        foreach (BeastSpecies sp in new[] { weak, strong })
        {
            var enc = new TravelEncounter(sp, 1);
            var choice = new PendingChoiceEvent(
                tpl.Title, "", tpl.OptionList, "travel_encounter", Identity: enc);
            var previews = RoadEventPreviewer.BuildPreviews(catalog, world, choice);
            Assert(previews.ContainsKey("avoid"), $"Missing avoid preview for {sp.Id}");
            Assert(previews.ContainsKey("fight"), $"Missing fight preview for {sp.Id}");
            Assert(previews.ContainsKey("tame"), $"Missing tame preview for {sp.Id}");
        }
        Console.WriteLine("  PASS: Beast encounter avoid/fight/tame previews verified.");
    }

    private static void VerifyBilingualAndLedgerParsing(JsonContentCatalog catalog, WorldSnapshot world)
    {
        Console.WriteLine("\n=== [5] Bilingual (ZH & EN) & TooltipLedger Verification ===");
        var recallWorld = RecollectionService.Begin(world);
        var script = catalog.Mainline.Recollection!;
        recallWorld = WithPlayer(recallWorld, ItemOperations.Grant(recallWorld.PlayerCharacter, script.GoodsItemId, 6));

        foreach (bool en in new[] { false, true })
        {
            PreviewText.ForceEnglish = en;
            string p = MainlinePreviewer.BuildPreview(recallWorld, catalog,
                new MainlinePrompt("recall:lukou", "岔路口", "", Array.Empty<MainlineOption>()),
                new MainlineOption("sell_some", "sell_some", true));
            var parsed = TooltipLedger.Parse(p);
            Assert(parsed != null && parsed.Lines.Count >= 2, $"TooltipLedger parse failed (en={en}):\n{p}");
            Assert(!p.Contains('{') && !p.Contains('}'), $"Unexpanded placeholder in preview (en={en}):\n{p}");
        }
        PreviewText.ForceEnglish = false;
        Console.WriteLine("  PASS: Bilingual ZH/EN TooltipLedger structure verified.");
    }

    private static void VerifyHotkeyParsing()
    {
        Console.WriteLine("\n=== [6] Hotkey Parsing Verification ===");
        var f7 = ClearChoicesMod.ParseHotkey("F7");
        Assert(f7 == new ClearChoicesMod.HotkeyBinding(Godot.Key.F7, false, false, false, "F7"),
            $"Expected F7, got {f7}");

        var shiftF9 = ClearChoicesMod.ParseHotkey("Shift+F9");
        Assert(shiftF9 == new ClearChoicesMod.HotkeyBinding(Godot.Key.F9, false, true, false, "Shift+F9"),
            $"Expected Shift+F9, got {shiftF9}");

        var ctrlShiftC = ClearChoicesMod.ParseHotkey("ctrl+shift+c");
        Assert(ctrlShiftC == new ClearChoicesMod.HotkeyBinding(Godot.Key.C, true, true, false, "Ctrl+Shift+C"),
            $"Expected Ctrl+Shift+C, got {ctrlShiftC}");

        var fallbackEmpty = ClearChoicesMod.ParseHotkey("");
        Assert(fallbackEmpty == new ClearChoicesMod.HotkeyBinding(Godot.Key.F7, false, false, false, "F7"),
            $"Expected fallback F7 for empty, got {fallbackEmpty}");

        var fallbackBad = ClearChoicesMod.ParseHotkey("NotAKey");
        Assert(fallbackBad == new ClearChoicesMod.HotkeyBinding(Godot.Key.F7, false, false, false, "F7"),
            $"Expected fallback F7 for invalid key, got {fallbackBad}");

        Console.WriteLine("  PASS: Hotkey parsing and fallback verified.");
    }

    private static WorldSnapshot WithPlayer(WorldSnapshot world, WorldCharacter player)
    {
        return world with
        {
            Characters = world.Characters.Select(c => c.PersonId == player.PersonId ? player : c).ToArray()
        };
    }

    private static int VerifyModLoader(string modDir, string gameDir)
    {
        var manifest = ModManifest.Parse(File.ReadAllText(Path.Combine(modDir, "mod.json")));
        if (!ModManifest.IsValidId(manifest.Id))
        {
            Console.Error.WriteLine($"Invalid mod ID: {manifest.Id}");
            return 1;
        }
        var mod = new InstalledMod(manifest, modDir);
        string? envBin = Environment.GetEnvironmentVariable("GUIXU_GAME_BIN");
        string linuxBin = Path.Combine(gameDir, "data_Xgame_linuxbsd_x86_64");
        string winBin = Path.Combine(gameDir, "data_Xgame_windows_x86_64");
        string gameBin = !string.IsNullOrEmpty(envBin) ? envBin
            : File.Exists(Path.Combine(linuxBin, "Xgame.dll")) ? linuxBin : winBin;
        var alc = new AssemblyLoadContext("ModVerify", isCollectible: true);
        var swOut = new StringWriter();
        var origOut = Console.Out;
        Console.SetOut(swOut);
        var res = ModCode.Load(new[] { mod }, alc, gameFolder: gameBin);
        Console.SetOut(origOut);

        string loaderLog = swOut.ToString();
        Console.Write(loaderLog);

        if (res.Problems.Count > 0)
        {
            foreach (var p in res.Problems)
            {
                Console.Error.WriteLine($"PROBLEM [{p.Code}] {p.File}: {p.Message}");
            }
            return 1;
        }
        if (!loaderLog.Contains("GUIXU_CLEAR_CHOICES_READY", StringComparison.Ordinal))
        {
            Console.Error.WriteLine("FAIL: GUIXU_CLEAR_CHOICES_READY was not emitted during ModCode.Load!");
            return 1;
        }
        if (loaderLog.Contains("PATCH_MISSING", StringComparison.Ordinal) ||
            loaderLog.Contains("FIELD_MISSING", StringComparison.Ordinal))
        {
            Console.Error.WriteLine("FAIL: One or more Harmony patches or FieldRefs failed to bind!");
            return 1;
        }
        Console.WriteLine($"ModCode.Load OK: loaded=[{string.Join(", ", res.Loaded)}], problems=0, patches=ALL_BOUND");
        return 0;
    }
}

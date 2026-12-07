using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Xgame.Application.Characters;
using Xgame.Application.World;
using Xgame.Domain.Cognition;
using Xgame.Domain.Content;
using Xgame.Domain.Cultivation;
using Xgame.Domain.World;
using Xgame.Infrastructure.Content;

namespace ClearChoicesBench;

internal static class ProgressionDump
{
    private static readonly Dictionary<string, string> PlatformEnglishNames = new(StringComparer.Ordinal)
    {
        ["sanyuan"] = "Trinity Platform",
        ["longhu"] = "Dragon-Tiger Platform",
        ["zifu"] = "Purple Mansion Platform",
        ["xingshen"] = "Form-Spirit Platform",
        ["linghai"] = "Spirit Sea Platform",
        ["jingang"] = "Vajra Platform",
        ["mingshen"] = "Bright Mind Platform"
    };

    private static readonly Dictionary<string, string> TierEnglishNames = new(StringComparer.Ordinal)
    {
        ["下"] = "Low",
        ["中"] = "Med",
        ["上"] = "High",
        ["顶"] = "Top"
    };

    private static WorldCharacter CleanCharacter(WorldCharacter template, string realm, int stage, int points, IReadOnlyList<string> roots)
    {
        return template with
        {
            Realm = realm,
            RealmStage = stage,
            CultivationPoints = points,
            Profile = template.Profile with
            {
                SpiritualRootIds = roots,
                InnatePanel = new Dictionary<string, double>(StringComparer.Ordinal),
                FortuneTraitIds = Array.Empty<string>()
            },
            Gear = Array.Empty<EquippedItem>(),
            Injuries = Array.Empty<Injury>(),
            TimedModifiers = Array.Empty<TimedModifier>(),
            PermanentModifiers = new Dictionary<string, CharacterModifier>(StringComparer.Ordinal),
            SectTraitModifiers = Array.Empty<CharacterModifier>(),
            AcquiredFortunes = Array.Empty<AcquiredFortune>(),
            Methods = null,
            BodyTrack = null,
            SpiritTrack = null,
            OverStageShares = null,
            RealmCore = null
        };
    }

    private static string ExpectedPlatform(int q, int b, int s)
    {
        int total = q + b + s;
        if (total == 0) return "linghai";
        double qShare = (double)q / total;
        double bShare = (double)b / total;
        double sShare = (double)s / total;
        const double eps = 1e-9;

        if ((qShare >= 0.3 - eps && bShare >= 0.3 - eps && sShare >= 0.3 - eps) || (q >= 4 && b >= 4 && s >= 4))
            return "sanyuan";
        if (qShare >= 0.4 - eps && bShare >= 0.4 - eps)
            return "longhu";
        if (qShare >= 0.4 - eps && sShare >= 0.4 - eps)
            return "zifu";
        if (bShare >= 0.4 - eps && sShare >= 0.4 - eps)
            return "xingshen";

        int max = Math.Max(q, Math.Max(b, s));
        if (q == max && b != max && s != max) return "linghai";
        if (b == max && q != max && s != max) return "jingang";
        if (s == max && q != max && b != max) return "mingshen";
        return "TIE";
    }

    private static List<string> BuildStrokes(int q, int b, int s)
    {
        var list = new List<string>(q + b + s);
        for (int i = 0; i < q; i++) list.Add("qi");
        for (int i = 0; i < b; i++) list.Add("body");
        for (int i = 0; i < s; i++) list.Add("spirit");
        return list;
    }

    private static string SingleId(string kind) => kind switch
    {
        "body" => "jingang",
        "spirit" => "mingshen",
        _ => "linghai"
    };

    public static void VerifyFoundationPlatforms(JsonContentCatalog catalog, WorldSnapshot baseWorld, Action<bool, string> assert)
    {
        Console.WriteLine("\n=== [7] Foundation Platforms & Mark Distributions Verification ===");
        CultivationModelDefinition model = catalog.CultivationModel;
        MethodBookCatalogDefinition books = catalog.MethodBooks;

        // 1. Verify 7 platforms and halved trait rounding
        var expectedIds = new[] { "sanyuan", "longhu", "zifu", "xingshen", "linghai", "jingang", "mingshen" };
        assert(RealmCoreRules.Platforms.Count == 7, $"Expected 7 platforms, got {RealmCoreRules.Platforms.Count}");
        foreach (string id in expectedIds)
        {
            assert(RealmCoreRules.Platform(id) != null, $"Missing platform {id}");
        }

        foreach (PlatformKind p in RealmCoreRules.Platforms)
        {
            foreach (BreakthroughFormTier tier in model.BreakthroughForm.Tiers)
            {
                RealmTrait? trait = RealmTraitRules.PlatformTraitFor(p, tier, model);
                assert(trait != null, $"PlatformTraitFor null for {p.Id}/{tier.Name}");
                if (trait != null)
                {
                    assert(trait.Phrases.Count == p.Traits.Count, $"Trait count mismatch for {p.Id}/{tier.Name}");
                }
            }
        }

        var sanyuan = RealmCoreRules.Platform("sanyuan")!;
        var tierMid = model.BreakthroughForm.TierNamed("中")!;
        var tierTop = model.BreakthroughForm.TierNamed("顶")!;
        var sanyuanMid = RealmTraitRules.PlatformTraitFor(sanyuan, tierMid, model)!;
        var sanyuanTop = RealmTraitRules.PlatformTraitFor(sanyuan, tierTop, model)!;
        assert(sanyuanMid.Parts.Select(x => x.Value).SequenceEqual(new[] { 8, 15, 15 }),
            $"Expected sanyuan/中 traits [8, 15, 15], got [{string.Join(", ", sanyuanMid.Parts.Select(x => x.Value))}]");
        assert(sanyuanTop.Parts.Select(x => x.Value).SequenceEqual(new[] { 13, 25, 30 }),
            $"Expected sanyuan/顶 traits [13, 25, 30], got [{string.Join(", ", sanyuanTop.Parts.Select(x => x.Value))}]");

        // 2. Exhaustive mark distributions for n = 1..14 (679 triples) + tie-breaking
        int totalDistributions = 0;
        int tieDistributions = 0;
        for (int n = 1; n <= 14; n++)
        {
            for (int q = 0; q <= n; q++)
            {
                for (int b = 0; b <= n - q; b++)
                {
                    int s = n - q - b;
                    totalDistributions++;
                    string expected = ExpectedPlatform(q, b, s);
                    if (expected != "TIE")
                    {
                        var strokes = BuildStrokes(q, b, s);
                        string actual = RealmCoreRules.ResolvePlatform(strokes).Id;
                        assert(actual == expected, $"ResolvePlatform({q},{b},{s}) at n={n}: expected {expected}, got {actual}");
                    }
                    else
                    {
                        tieDistributions++;
                        int max = Math.Max(q, Math.Max(b, s));
                        var tied = new List<(string Kind, int Count)>();
                        if (q == max) tied.Add(("qi", q));
                        if (b == max) tied.Add(("body", b));
                        if (s == max) tied.Add(("spirit", s));

                        foreach (var (lastKind, _) in tied)
                        {
                            var list = new List<string>(n);
                            if (lastKind != "qi") list.AddRange(Enumerable.Repeat("qi", q));
                            if (lastKind != "body") list.AddRange(Enumerable.Repeat("body", b));
                            if (lastKind != "spirit") list.AddRange(Enumerable.Repeat("spirit", s));
                            int lastCount = lastKind == "qi" ? q : lastKind == "body" ? b : s;
                            list.AddRange(Enumerable.Repeat(lastKind, lastCount));

                            string actual = RealmCoreRules.ResolvePlatform(list).Id;
                            assert(actual == SingleId(lastKind),
                                $"Tie-break ({q},{b},{s}) ending with {lastKind}: expected {SingleId(lastKind)}, got {actual}");
                        }
                    }
                }
            }
        }

        // Explicit boundary assertions
        assert(RealmCoreRules.ResolvePlatform(BuildStrokes(4, 4, 6)).Id == "sanyuan", "4/4/6 at n=14 should be sanyuan (TrinityStrokes=4)");
        assert(RealmCoreRules.ResolvePlatform(BuildStrokes(6, 5, 3)).Id == "linghai", "6/5/3 at n=14 should be linghai");
        assert(RealmCoreRules.ResolvePlatform(BuildStrokes(6, 6, 2)).Id == "longhu", "6/6/2 at n=14 should be longhu");
        assert(RealmCoreRules.ResolvePlatform(BuildStrokes(6, 4, 0)).Id == "longhu", "6/4/0 at n=10 should be longhu");
        assert(RealmCoreRules.ResolvePlatform(BuildStrokes(7, 3, 0)).Id == "linghai", "7/3/0 at n=10 should be linghai");
        assert(RealmCoreRules.ResolvePlatform(BuildStrokes(4, 3, 3)).Id == "sanyuan", "4/3/3 at n=10 should be sanyuan");

        var qi16 = CleanCharacter(baseWorld.PlayerCharacter, "炼气", 16, 0, new[] { "root.fire" });
        assert(RealmCoreRules.SlotsNow(qi16) == 14, $"SlotsNow at Qi stage 16 should be 14, got {RealmCoreRules.SlotsNow(qi16)}");

        // 3. Unselected layers, Condense & Rootless (BodyIsRealm)
        assert(RealmCoreRules.ResolvePlatform(Array.Empty<string>()).Id == "linghai", "Empty strokes should resolve to linghai");
        assert(RealmCoreRules.ResolvePlatform(Enumerable.Repeat("", 10).ToArray()).Id == "linghai", "All-blank strokes should resolve to linghai");

        RealmDefinition foundationRealm = model.Realm("筑基")!;
        var rootedQi10 = CleanCharacter(baseWorld.PlayerCharacter, "炼气", 10, 0, new[] { "root.fire" });
        assert(RealmCoreRules.QiFill(rootedQi10) == "qi", "Rooted QiFill should be qi");
        var condensedDefault = RealmCoreRules.Condense(rootedQi10, foundationRealm, model, books, "中", 10, fillPending: true);
        assert(condensedDefault.RealmCore?.Platform == "linghai", "Default rooted Condense should yield linghai");

        var rootedAllMaxTracks = rootedQi10 with
        {
            BodyTrack = new TrackBar("炼气", 10, 999999),
            SpiritTrack = new TrackBar("炼气", 10, 999999)
        };
        var condensedInferred = RealmCoreRules.Condense(rootedAllMaxTracks, foundationRealm, model, books, "中", 10, fillPending: false);
        assert(condensedInferred.RealmCore?.Platform == "sanyuan",
            $"All-empty Condense with full Body/Spirit tracks should infer sanyuan, got {condensedInferred.RealmCore?.Platform}");

        var oneBodyPicked = rootedAllMaxTracks with
        {
            RealmCore = new RealmCoreRecord { QiStrokes = new[] { "body", "", "", "", "", "", "", "", "", "" } }
        };
        var condensedPartial = RealmCoreRules.Condense(oneBodyPicked, foundationRealm, model, books, "中", 10, fillPending: false);
        assert(condensedPartial.RealmCore?.Platform == "linghai",
            $"Partial QiStrokes with fillPending=false should fill blanks with qi -> linghai, got {condensedPartial.RealmCore?.Platform}");

        var rootlessQi10 = CleanCharacter(baseWorld.PlayerCharacter, "炼气", 10, 0, Array.Empty<string>());
        assert(TrackBarRules.BodyIsRealm(rootlessQi10), "Rootless should have BodyIsRealm == true");
        var rootlessOpts = RealmCoreRules.QiOptions(rootlessQi10, model, 0);
        assert(rootlessOpts.Count == 1 && rootlessOpts[0] == "body", "Rootless QiOptions should be [body]");
        assert(!RealmCoreRules.Asks(rootlessQi10, model, books, 0), "Rootless Asks should be false");
        assert(RealmCoreRules.QiFill(rootlessQi10) == "body", "Rootless QiFill should be body");
        var condensedRootless = RealmCoreRules.Condense(rootlessQi10, foundationRealm, model, books, "中", 10, fillPending: true);
        assert(condensedRootless.RealmCore?.Platform == "jingang", "Rootless Condense should yield jingang");

        // 4. Cultivation prerequisites: QiOptions vs Body/Spirit LayersOf == 0
        assert(RealmCoreRules.LayersOf(rootedQi10, "body", model) == 0, "Expected 0 body layers");
        assert(RealmCoreRules.LayersOf(rootedQi10, "spirit", model) == 0, "Expected 0 spirit layers");
        var rootedOpts = RealmCoreRules.QiOptions(rootedQi10, model, 0);
        assert(rootedOpts.Count == 3 && rootedOpts.Contains("qi") && rootedOpts.Contains("body") && rootedOpts.Contains("spirit"),
            "Rooted QiOptions should allow qi/body/spirit even at 0 body/spirit layers");
        RealmCoreRules.Choose(rootedQi10, model, books, 0, "body", out var rBody);
        RealmCoreRules.Choose(rootedQi10, model, books, 0, "spirit", out var rSpirit);
        assert(rBody == RealmStrokeRefusal.None, $"Expected None choosing body with 0 layers, got {rBody}");
        assert(rSpirit == RealmStrokeRefusal.None, $"Expected None choosing spirit with 0 layers, got {rSpirit}");

        // 5. Stat growth & quality scaling consistency
        int foundationReq = CultivationDemand.RequiredFor(foundationRealm, 10, rootedQi10);
        var qStrokes = Enumerable.Repeat("qi", 10).ToArray();
        var sanyuanFull = BuildCleanFoundation(rootedQi10, "sanyuan", "顶", 10, foundationReq, qStrokes);
        var linghaiFull = BuildCleanFoundation(rootedQi10, "linghai", "顶", 10, foundationReq, qStrokes);
        var jingangFull = BuildCleanFoundation(rootedQi10, "jingang", "顶", 10, foundationReq, qStrokes);
        var mingshenFull = BuildCleanFoundation(rootedQi10, "mingshen", "顶", 10, foundationReq, qStrokes);

        var pSanyuan = RealmShareRules.Of(sanyuanFull, model);
        var pLinghai = RealmShareRules.Of(linghaiFull, model);
        var pJingang = RealmShareRules.Of(jingangFull, model);
        var pMingshen = RealmShareRules.Of(mingshenFull, model);

        assert(pSanyuan.Vitality > pLinghai.Vitality && pSanyuan.Attack > pLinghai.Attack && pSanyuan.Spell > pLinghai.Spell && pSanyuan.Spirit > pLinghai.Spirit,
            "Sanyuan should exceed Linghai on all growth stats at same quality tier");
        assert(pJingang.Vitality > pLinghai.Vitality && pJingang.Attack > pLinghai.Attack && pJingang.Swiftness > pLinghai.Swiftness,
            "Jingang should exceed Linghai on Vitality/Attack/Swiftness");
        assert(pJingang.Spell < pLinghai.Spell && pJingang.Spirit < pLinghai.Spirit && pJingang.Focus < pLinghai.Focus,
            "Jingang should be lower than Linghai on Spell/Spirit/Focus");
        assert(pMingshen.Spell > pLinghai.Spell && pMingshen.Spirit > pLinghai.Spirit && pMingshen.Focus > pLinghai.Focus,
            "Mingshen should exceed Linghai on Spell/Spirit/Focus");

        double prevFactor = 0.0;
        foreach (BreakthroughFormTier tier in model.BreakthroughForm.Tiers.OrderBy(t => t.MinScore))
        {
            var f = BuildCleanFoundation(rootedQi10, "linghai", tier.Name, 10, foundationReq, qStrokes);
            double factor = RealmCoreRules.FormFactorOf(f, model.RealmRankOf("筑基"), model);
            assert(factor > prevFactor, $"FormFactorOf should strictly increase with tier ({tier.Name}: {factor} <= {prevFactor})");
            prevFactor = factor;
        }

        int slot2Mind = CombatLoadoutRules.SpiritGateOf(model, "筑基");
        int slot3Mind = CombatLoadoutRules.SpiritGateOf(model, "金丹");
        assert(slot2Mind > 0 && slot3Mind > slot2Mind, $"Expected 0 < SpiritGate(筑基) < SpiritGate(金丹), got {slot2Mind}, {slot3Mind}");

        Console.WriteLine($"  PASS: 7 platforms, {totalDistributions} mark distributions (n=1..14, {tieDistributions} tie cases), rootless/unselected Condense, prerequisites, quality scaling verified.");
    }

    private static WorldCharacter BuildCleanFoundation(WorldCharacter baseline, string platformId, string formTier, int stage, int points, IReadOnlyList<string> qiStrokes)
    {
        return baseline with
        {
            Realm = "筑基",
            RealmStage = stage,
            CultivationPoints = points,
            RealmCore = new RealmCoreRecord
            {
                Platform = platformId,
                QiStrokes = qiStrokes,
                Forms = new Dictionary<string, string>(StringComparer.Ordinal) { ["筑基"] = formTier }
            }
        };
    }

    public static void PrintFullReport(JsonContentCatalog catalog, WorldSnapshot baseWorld)
    {
        CultivationModelDefinition model = catalog.CultivationModel;
        var rootChar = CleanCharacter(baseWorld.PlayerCharacter, "炼气", 10, 0, new[] { "root.fire" });
        RealmDefinition qiRealm = model.Realm("炼气")!;
        RealmDefinition foundationRealm = model.Realm("筑基")!;
        RealmDefinition goldenRealm = model.Realm("金丹")!;
        int qiReq = CultivationDemand.RequiredFor(qiRealm, 10, rootChar);
        int fReq = CultivationDemand.RequiredFor(foundationRealm, 10, rootChar);
        var qStrokes = Enumerable.Repeat("qi", 10).ToArray();
        var qiPeakChar = rootChar with
        {
            RealmStage = 10,
            CultivationPoints = qiReq,
            RealmCore = new RealmCoreRecord { QiStrokes = qStrokes }
        };
        RealmPoints qiPeak = RealmShareRules.Of(qiPeakChar, model);

        Console.WriteLine("========================================================================");
        Console.WriteLine($"GUIXU PROGRESSION DUMP (content v{catalog.ContentVersion})");
        Console.WriteLine("========================================================================");

        Console.WriteLine("\n--- [A] Platform Overview, Stat Split & Traits (下/中/上/顶) ---");
        foreach (PlatformKind p in RealmCoreRules.Platforms)
        {
            string en = PlatformEnglishNames.GetValueOrDefault(p.Id, p.Id);
            string splitStr = string.Join(" + ", p.Split.Select(s => $"{s.Weight * 100:0.##}% {s.Group}"));
            var traitSummaries = new List<string>();
            foreach (BreakthroughFormTier tier in model.BreakthroughForm.Tiers.OrderBy(t => t.MinScore))
            {
                RealmTrait? tr = RealmTraitRules.PlatformTraitFor(p, tier, model);
                string vals = tr == null ? "-" : string.Join("/", tr.Phrases.Select(ph => ph.Value));
                traitSummaries.Add($"{tier.Name}({TierEnglishNames.GetValueOrDefault(tier.Name, tier.Name)}): {vals}");
            }
            string goldenLean = string.Join(" -> ", RealmCoreRules.GoldenLeanOf(p).Select(RealmCoreRules.GoldenName));
            Console.WriteLine($"* {p.Name} ({en}, id={p.Id}, halved={p.TraitsHalved})");
            Console.WriteLine($"  Split: {splitStr} | Gives: {p.Gives} | GoldenLean: [{goldenLean}]");
            Console.WriteLine($"  Traits: {string.Join(" | ", traitSummaries)}");
        }

        Console.WriteLine("\n--- [B] Breakthrough Form Tiers (筑基成色) ---");
        var root = model.BreakthroughForm.Root;
        foreach (BreakthroughFormTier tier in model.BreakthroughForm.Tiers.OrderBy(t => t.MinScore))
        {
            int lifeYrs = BreakthroughFormRules.LifespanYears(foundationRealm, tier);
            int prevPts = root.PreviousForm.GetValueOrDefault(tier.Name);
            int nextPct = root.NextChance.GetValueOrDefault(tier.Name);
            Console.WriteLine($"* {tier.Name} ({TierEnglishNames.GetValueOrDefault(tier.Name, tier.Name)}): MinScore={tier.MinScore}, Insight=+{tier.InsightPct}%, Lifespan=+{tier.LifespanPct}% (+{lifeYrs}y at Foundation), Candidates={tier.Candidates}, RealmShare=+{tier.RealmSharePct}%, CoreClass=+{tier.CoreClassPct}%, NextRootScore={prevPts:+#;-#;0}, NextChance={nextPct:+#;-#;0}%");
        }

        Console.WriteLine("\n--- [C] Exact Foundation Stat Deltas (vs Qi Stage 10 Peak baseline) ---");
        Console.WriteLine($"Baseline Qi Stage 10 Peak (10 qi strokes, 0 Body/Spirit tracks): HP={qiPeak.Vitality}, Might={qiPeak.Attack}, Dao={qiPeak.Spell}, Mind={qiPeak.Spirit}, Mana={qiPeak.Focus:0.##}, Swift={qiPeak.Swiftness:0.##}%");
        foreach (PlatformKind p in RealmCoreRules.Platforms)
        {
            Console.WriteLine($"\n[{p.Name} / {PlatformEnglishNames.GetValueOrDefault(p.Id, p.Id)}]");
            foreach (BreakthroughFormTier tier in model.BreakthroughForm.Tiers.OrderBy(t => t.MinScore))
            {
                var fEntry = BuildCleanFoundation(rootChar, p.Id, tier.Name, 1, 0, qStrokes);
                var fFull = BuildCleanFoundation(rootChar, p.Id, tier.Name, 10, fReq, qStrokes);
                RealmPoints dEntry = Delta(RealmShareRules.Of(fEntry, model), qiPeak);
                RealmPoints dFull = Delta(RealmShareRules.Of(fFull, model), qiPeak);
                Console.WriteLine($"  {tier.Name} (+{tier.RealmSharePct,2}%): Entry +[HP:{dEntry.Vitality,4}, Atk:{dEntry.Attack,4}, Dao:{dEntry.Spell,4}, Mind:{dEntry.Spirit,4}, Mana:{dEntry.Focus,5:0.#}, Swf:{dEntry.Swiftness,4:0.##}%] | Peak10 +[HP:{dFull.Vitality,4}, Atk:{dFull.Attack,4}, Dao:{dFull.Spell,4}, Mind:{dFull.Spirit,4}, Mana:{dFull.Focus,5:0.#}, Swf:{dFull.Swiftness,4:0.##}%]");
            }
        }

        Console.WriteLine("\n--- [D] Mark-Distribution Census (n = 1..14) ---");
        for (int n = 1; n <= 14; n++)
        {
            var counts = RealmCoreRules.Platforms.ToDictionary(p => p.Id, _ => 0, StringComparer.Ordinal);
            int ties = 0;
            for (int q = 0; q <= n; q++)
            {
                for (int b = 0; b <= n - q; b++)
                {
                    int s = n - q - b;
                    string exp = ExpectedPlatform(q, b, s);
                    if (exp == "TIE")
                    {
                        ties++;
                        string actual = RealmCoreRules.ResolvePlatform(BuildStrokes(q, b, s)).Id;
                        counts[actual]++;
                    }
                    else
                    {
                        counts[exp]++;
                    }
                }
            }
            string summary = string.Join(", ", RealmCoreRules.Platforms.Select(p => $"{p.Id}:{counts[p.Id]}"));
            Console.WriteLine($"  n={n,2}: total={(n + 1) * (n + 2) / 2,3}, ties={ties,2} | {summary}");
        }

        Console.WriteLine("\n--- [E] Core StatShares & Artifact Mind Gates ---");
        var ss = model.StatShares;
        Console.WriteLine($"  realmGrowthScale={ss.RealmGrowthScale}, vitalityScale={ss.VitalityScale}, focus={ss.Focus}, swiftness={ss.Swiftness}, crit={ss.Crit}, critDamage={ss.CritDamage}, lifesteal={ss.Lifesteal}, defense={ss.Defense}, statusResist={ss.StatusResist}");
        Console.WriteLine($"  trackBarShares={ss.TrackBarShares}, trackBarDefense={ss.TrackBarDefense}");
        Console.WriteLine($"  Artifact Slot 2 Mind Gate (Peak Qi Spirit): > {CombatLoadoutRules.SpiritGateOf(model, "筑基")}");
        Console.WriteLine($"  Artifact Slot 3 Mind Gate (Peak Foundation Spirit): > {CombatLoadoutRules.SpiritGateOf(model, "金丹")}");
        Console.WriteLine($"  Golden Core Entry Share={goldenRealm.Share}, Foundation Share={foundationRealm.Share}, Qi Share={qiRealm.Share}");
    }

    private static RealmPoints Delta(RealmPoints after, RealmPoints before)
    {
        return new RealmPoints(
            after.Vitality - before.Vitality,
            after.Attack - before.Attack,
            after.Spell - before.Spell,
            after.Spirit - before.Spirit,
            after.Focus - before.Focus,
            after.Swiftness - before.Swiftness,
            after.BodyDefense - before.BodyDefense,
            after.SpellDefense - before.SpellDefense);
    }
}

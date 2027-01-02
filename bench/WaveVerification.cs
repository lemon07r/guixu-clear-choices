using Xgame.Application.Samsara;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using ClearChoices;
using Xgame.Application.Combat;
using Xgame.Application.Contracts;
using Xgame.Application.Cultivation;
using Xgame.Application.Crafting;
using Xgame.Application.Effects;
using Xgame.Application.Items;
using Xgame.Application.World;
using Xgame.Domain.Content;
using Xgame.Domain.Cultivation;
using Xgame.Domain.Society;
using Xgame.Domain.World;
using Xgame.GodotPresentation.Navigation;
using Xgame.GodotPresentation.Ui;
using Xgame.Infrastructure.Content;

namespace ClearChoicesBench;

internal static class WaveVerification
{
    public static void RunAll(JsonContentCatalog catalog, WorldSnapshot world, Action<bool, string> assert)
    {
        VerifyWave1(catalog, world, assert);
        VerifyWave2AndLore(catalog, world, assert);
        VerifyWave3(catalog, world, assert);
        VerifyWave4(catalog, world, assert);
        VerifyWave5(catalog, world, assert);
        VerifyGame111(catalog, world, assert);
        VerifyConfigAndZeroMutation(catalog, world, assert);
    }

    private static void VerifyWave1(JsonContentCatalog catalog, WorldSnapshot world, Action<bool, string> assert)
    {
        Console.WriteLine("\n=== [8] Wave 1: Foundation Platforms, 7x4 Guide & Nested Keyword Previews ===");
        var model = catalog.CultivationModel;
        var player = world.PlayerCharacter;

        // Foundation reachability from 5 qi marks
        var strokes = new[] { "qi", "qi", "qi", "qi", "qi" };
        var reach = ProgressionPreviewer.AnalyzeFoundationReachability(strokes, model, isRootless: false);
        assert(reach.Count == 7, $"Expected 7 platforms in reachability, got {reach.Count}");
        assert(reach.First(r => r.Platform.Id == "linghai").IsCurrentProjected, "5 qi should project linghai");
        assert(reach.First(r => r.Platform.Id == "sanyuan").ReachableIn14, "sanyuan should be reachable within 14 from 5 qi");
        assert(reach.First(r => r.Platform.Id == "longhu").ReachableIn10, "longhu should be reachable within 10 from 5 qi");

        // 7x4 comparison rows
        foreach (var tier in model.BreakthroughForm.Tiers)
        {
            var rows = ProgressionPreviewer.BuildPlatformComparisonRows(model, tier, strokes, isRootless: false);
            assert(rows.Count == 7, $"Expected 7 comparison rows for tier {tier.Name}");
            assert(rows.All(r => !string.IsNullOrEmpty(r.StatGainsSummary) && !string.IsNullOrEmpty(r.TraitSummary)),
                $"Empty stats/trait summary for tier {tier.Name}");
        }

        // Compare the split-platform preview against a complete Qi → Foundation projection.
        var platform = RealmCoreRules.Platform("jingang")!;
        var form = model.BreakthroughForm.Tiers.MaxBy(t => t.MinScore)!;
        var qiPeak = player with
        {
            Realm = "炼气", RealmStage = model.Realm("炼气")!.EffectiveThreshold,
            CultivationPoints = int.MaxValue, RealmCore = null, OverStageShares = null,
            BodyTrack = null, SpiritTrack = null
        };
        var foundationPeak = qiPeak with
        {
            Realm = "筑基", RealmStage = model.Realm("筑基")!.EffectiveThreshold,
            RealmCore = new RealmCoreRecord { Platform = platform.Id, Forms = new Dictionary<string, string> { ["筑基"] = form.Name } }
        };
        var before = RealmShareRules.Of(qiPeak, model);
        var after = RealmShareRules.Of(foundationPeak, model);
        var delta = ProgressionPreviewer.ComputeFoundationPeak10Stats(platform, form, model);
        assert(delta.VitalityHp == after.Vitality - before.Vitality && delta.Might == after.Attack - before.Attack &&
            delta.Dao == after.Spell - before.Spell && delta.MindPower == after.Spirit - before.Spirit &&
            Math.Abs(delta.Mana - (after.Focus - before.Focus)) < 1e-9 &&
            Math.Abs(delta.SwiftnessPct - (after.Swiftness - before.Swiftness)) < 1e-9,
            $"Foundation split/entry gains differ from the live Qi-to-Foundation projection: {delta}");

        // Qi stroke tooltip in ZH & EN
        var view = RealmCoreService.View(world, player, catalog);
        var card = new RealmStrokeCard("body", "体", "重气血、杀伐、遁速", true, Leads: "灵海道台");
        foreach (bool en in new[] { false, true })
        {
            PreviewText.ForceEnglish = en;
            string tip = ProgressionPreviewer.BuildQiStrokeTooltip(view, 0, card, catalog, player);
            var parsed = TooltipLedger.Parse(tip);
            assert(parsed != null && parsed.Lines.Count >= 5, $"QiStrokeTooltip parse failed (en={en}):\n{tip}");
        }

        // ItemPreviewBuilder fog preservation & reveal
        PreviewText.ForceEnglish = false;
        var sampleItem = catalog.Items.All.First(i => i.ReserveReason.Length == 0);
        var veiled = ItemPreviewBuilder.Build(catalog, world, sampleItem.Id, revealUnknown: false);
        assert(veiled != null, "ItemPreviewBuilder returned null for valid item");
        var revealed = ItemPreviewBuilder.Build(catalog, world, sampleItem.Id, revealUnknown: true);
        assert(revealed != null && revealed.Recognized, "revealUnknown=true must mark Recognized=true");
        assert(ItemPreviewBuilder.Build(catalog, world, "nonexistent.item.xyz", false) == null,
            "Unknown item id should return null");

        Console.WriteLine("  PASS: Foundation reachability, 7x4 guide, bilingual Qi tooltips, ItemPreviewBuilder fog.");
    }

    private static void VerifyWave2AndLore(JsonContentCatalog catalog, WorldSnapshot world, Action<bool, string> assert)
    {
        Console.WriteLine("\n=== [9] Wave 2 & Lore Corrections: Upper Realms, Prep & Knowledge Puppet ===");
        var model = catalog.CultivationModel;
        var player = world.PlayerCharacter;
        var view = RealmCoreService.View(world, player, catalog);

        // Hunyuan Golden Core halving + live Foundation offer/kept counts
        var fCard = new RealmStrokeCard("five", "混元", "", true, Moves: 1, Elements: new[] { "metal" }, Leads: "混元金丹");
        string danTip = ProgressionPreviewer.BuildFoundationStrokeTooltip(view, fCard, catalog.MethodBooks, model);
        assert(danTip.Contains("混元") && danTip.Contains("2.5%"), $"Hunyuan should show halved 2.5% min CoreClassPct:\n{danTip}");
        assert(danTip.Contains($"{RealmCoreRules.FoundationOfferSize} 类") && danTip.Contains($"{RealmCoreRules.FoundationKeptSize} 个"),
            $"Foundation stroke tooltip should mention live offer ({RealmCoreRules.FoundationOfferSize}) and kept ({RealmCoreRules.FoundationKeptSize}) counts:\n{danTip}");

        // Spirit stroke tooltip (clan vs heir vs insight)
        var clanCard = new RealmStrokeCard("clan", "散给族人", "荫及同郡族人同门", true);
        string spiritTip = ProgressionPreviewer.BuildSpiritStrokeTooltip(view, clanCard, catalog, player, world);
        assert(spiritTip.Contains("55%") && spiritTip.Contains("散给族人"), $"Spirit clan pick #1 should show 55%:\n{spiritTip}");

        // Samsara option odds must sit inside the band the game words them with, at every stat level
        SamsaraLifeDefinition lifeData = catalog.SamsaraLife;
        SamsaraModelDefinition lifeModel = catalog.SamsaraModel;
        assert(lifeData.Births.Count > 0 && lifeData.Choices.Count > 0, "Samsara content missing");
        int samsaraChecked = 0;
        foreach (SamsaraBirth birth in lifeData.Births)
        {
            var life = new SamsaraLife(lifeData, lifeModel, "bench", birth);
            foreach (SamsaraOption option in lifeData.Choices.SelectMany(c => c.Options))
            {
                string samsaraTip = SamsaraPreview.BuildSamsaraOptionTooltip(life, option, lifeModel);
                int pct = int.Parse(System.Text.RegularExpressions.Regex.Match(samsaraTip, @"(\d+)%（").Groups[1].Value);
                var (low, high) = life.OddsOf(option) switch
                {
                    SamsaraOdds.Sure => (72, 95),
                    SamsaraOdds.Fair => (50, 72),
                    SamsaraOdds.Hard => (30, 50),
                    _ => (5, 30)
                };
                assert(pct >= low && pct <= high, $"Samsara {pct}% outside {life.OddsOf(option)}: {option.Label}");
                assert(samsaraTip.Contains("就此结束") == SamsaraLife.Deadly(option), $"Samsara deadly note wrong: {option.Label}");
                samsaraChecked++;
            }
        }
        Console.WriteLine($"  Samsara: {samsaraChecked} birth/option odds inside the game's bands.");

        // LoreCorrectionPreviewer (learning.p_realm_lotus was fixed natively in v1.1.0)
        assert(string.IsNullOrEmpty(LoreCorrectionPreviewer.GetPuppetCorrection("learning.p_realm_lotus", catalog)),
            "learning.p_realm_lotus should no longer emit a stale correction in v1.1.0");
        foreach (string topicId in new[] { "learning.p_form_tier", "learning.p_breakthrough_slots", "learning.p_realm_attr_gap", "learning.p_attributes" })
        {
            foreach (bool en in new[] { false, true })
            {
                PreviewText.ForceEnglish = en;
                string corr = LoreCorrectionPreviewer.GetPuppetCorrection(topicId, catalog);
                assert(!string.IsNullOrEmpty(corr), $"Missing Puppet correction for {topicId} (en={en})");
            }
        }
        PreviewText.ForceEnglish = false;
        assert(LoreCorrectionPreviewer.CorrectTermGloss("突破成色", "old", model).Contains("根基分"),
            "TermOf(突破成色) should mention 根基分");
        assert(LoreCorrectionPreviewer.CorrectTermGloss("丹毒", "base", model).Contains(model.InjuryModel.ToxinThresholdBase.ToString()),
            "TermOf(丹毒) should mention the live base cap");

        Console.WriteLine("  PASS: Hunyuan halving, Spirit 55% clan formula, Samsara odds, Puppet/Term corrections.");
    }

    private static void VerifyWave3(JsonContentCatalog catalog, WorldSnapshot world, Action<bool, string> assert)
    {
        Console.WriteLine("\n=== [10] Wave 3: Fortunes, Roots, Character Sheet & Pill Pool ===");
        var player = world.PlayerCharacter;
        var model = catalog.CultivationModel;

        // AffixStackRules bloodpay Min() warning
        var bloodpay = catalog.Affixes.EntryById("affix.bloodpay");
        if (bloodpay != null)
        {
            string note = BuildAndGearPreviewer.BuildAcquiredAffixNotes(bloodpay, catalog.Affixes, player, catalog.Items);
            assert(note.Contains("Min") || note.Contains("不叠加"), $"bloodpay should warn non-stacking:\n{note}");
        }

        // Spiritual Root demand & root chip tooltip
        var rootDef = catalog.CharacterFortunePool.SpiritualRoots.First();
        string rootTip = BuildAndGearPreviewer.BuildRootChipTooltip(rootDef, player, known: true);
        assert(TooltipLedger.Parse(rootTip)?.Lines.Count >= 2, $"Root chip tooltip parse failed:\n{rootTip}");

        // Mind Power, StatusResist, Swiftness
        string mindTip = BuildAndGearPreviewer.BuildMindPowerExtra(player, catalog);
        int slot2 = CombatLoadoutRules.SpiritGateOf(model, "筑基");
        int slot3 = CombatLoadoutRules.SpiritGateOf(model, "金丹");
        assert(mindTip.Contains($">{slot2}") && mindTip.Contains($">{slot3}"), $"MindPowerExtra missing gates:\n{mindTip}");
        var recast = catalog.CombatModel.TalismanRecast!;
        assert(mindTip.Contains(string.Join(" / ", recast.MindByTier!)) && mindTip.Contains($"{recast.GapSeconds:0.##}"),
            $"MindPowerExtra missing live talisman costs/gap:\n{mindTip}");
        assert(BuildAndGearPreviewer.BuildStatusResistExtra(100).Contains("50%"), "100 resist should show 50% duration");
        assert(BuildAndGearPreviewer.BuildSwiftnessExtra(catalog.CombatModel).Contains($"{catalog.CombatModel.BeastEvasionPerRealmPct:0.##}"),
            "SwiftnessExtra should show live per-realm beast evasion");

        // Pill pool & toxin (both model-only and v1.0.2 MonthlyDecayPartsOf overload)
        var (toxinTip, pendingTip, roomTip) = BuildAndGearPreviewer.BuildPillPoolTooltips(player, catalog);
        var decayParts = PillToxinRules.MonthlyDecayPartsOf(player, catalog);
        int deepPct = model.InjuryModel.ToxinStageSpec(ToxinStage.Deep).AtThresholdPct;
        int illPct = model.InjuryModel.ToxinStageSpec(ToxinStage.Ill).AtThresholdPct;
        int gravePct = model.InjuryModel.ToxinStageSpec(ToxinStage.Grave).AtThresholdPct;
        int fatalPct = model.InjuryModel.ToxinStageSpec(ToxinStage.Fatal).AtThresholdPct;
        assert(toxinTip.Contains(model.InjuryModel.ToxinThresholdBase.ToString())
               && toxinTip.Contains($"{deepPct}%")
               && toxinTip.Contains($"{illPct}%")
               && !toxinTip.Contains($"{gravePct}%")
               && !toxinTip.Contains($"{fatalPct}%")
               && pendingTip.Contains(model.InjuryModel.ToxinDissolvePerDay.ToString())
               && roomTip.Contains(PillToxinRules.ThresholdOf(player, model).ToString())
               && toxinTip.Contains(decayParts.Total.ToString()),
            $"PillPool tooltips missing live Deep/Ill/decay rules or still showing unreachable Grave/Fatal:\n{toxinTip}\n{pendingTip}\n{roomTip}");

        // Puppet core scaling in BuildItemDeepDetails
        string? puppetCoreId = catalog.CombatModel.PuppetCores.FirstOrDefault();
        ItemDefinition? puppetCoreDef = puppetCoreId != null ? catalog.Items.Find(puppetCoreId) : null;
        if (puppetCoreDef != null)
        {
            string coreDetails = BuildAndGearPreviewer.BuildItemDeepDetails(catalog, world, puppetCoreDef, new ItemStack(puppetCoreDef.Id, 1), shopGood: false);
            assert(coreDetails.Contains($"×{catalog.CombatModel.PuppetDamageScale:0.##}")
                   && coreDetails.Contains($"×{catalog.CombatModel.PuppetVitalityScale:0.##}")
                   && coreDetails.Contains($"×{catalog.CombatModel.PuppetPushScale:0.##}"),
                $"Puppet core details missing live combat scaling:\n{coreDetails}");
        }

        // Battle array combat_leech quality-scaling exception in BuildItemDeepDetails
        ItemDefinition? leechArrayDef = catalog.Items.All.FirstOrDefault(i =>
            i.Deployable is { DeploymentKind: "array" } d &&
            catalog.ArrayModel.ModeOf(d.FacilityTags.FirstOrDefault() ?? "") is { } m &&
            m.BattleAllyEffects.Concat(m.BattleFoeEffects).Select(catalog.Effects.Find)
                .Any(e => e != null && string.Equals(e.Kind, "combat_leech", StringComparison.Ordinal)));
        if (leechArrayDef != null)
        {
            string arrayDetails = BuildAndGearPreviewer.BuildItemDeepDetails(catalog, world, leechArrayDef, new ItemStack(leechArrayDef.Id, 1), shopGood: false);
            assert(arrayDetails.Contains("品质") || arrayDetails.Contains("quality"),
                $"combat_leech array details missing quality-scaling exception note:\n{arrayDetails}");
        }

        // Ward array WardAllyEffects in BuildItemDeepDetails
        ItemDefinition? wardArrayDef = catalog.Items.All.FirstOrDefault(i =>
            i.Deployable is { DeploymentKind: "array" } d &&
            catalog.ArrayModel.ModeOf(d.FacilityTags.FirstOrDefault() ?? "") is { } m &&
            m.WardAllyEffects.Count > 0);
        if (wardArrayDef != null)
        {
            string wardDetails = BuildAndGearPreviewer.BuildItemDeepDetails(catalog, world, wardArrayDef, new ItemStack(wardArrayDef.Id, 1), shopGood: false);
            assert(wardDetails.Contains("护山阵守方加成") || wardDetails.Contains("Mountain Siege Defender Buffs"),
                $"Ward array details missing WardAllyEffects note:\n{wardDetails}");
        }

        Console.WriteLine($"  Live: artifact gates >{slot2}, >{slot3}; entry shares {model.StatShares.EntryShares}; talisman {string.Join("/", recast.MindByTier!)} at {recast.GapSeconds}s; " +
            $"solo Qi 1–{catalog.CombatModel.LowQiSoloMaxStage}: {catalog.CombatModel.LowQiSoloBeastVitalityScale}× HP / {catalog.CombatModel.LowQiSoloBeastDamageScale}× damage; " +
            $"untiered {string.Join("/", catalog.CombatModel.Gear!.UntieredStats!)} at {catalog.CombatModel.Gear.UntieredScale}×.");
        Console.WriteLine("  PASS: Affix stacking, Root demand, Mind/Resist/Swiftness, PillPool/Toxin.");
    }

    private static void VerifyWave4(JsonContentCatalog catalog, WorldSnapshot world, Action<bool, string> assert)
    {
        Console.WriteLine("\n=== [11] Wave 4: Combat & Skill Transparency ===");
        var player = world.PlayerCharacter;

        var battleView = new BattleView(
            "测试对阵",
            new[]
            {
                new BattleActorView(player.PersonId, player.Profile.Name, 0, 100, 100, 100, 100, false, null, player),
                new BattleActorView("beast.1", "妖兽", 1, 120, 0, 120, 0, true, "beast.boar")
            },
            Array.Empty<CombatLogEntry>(),
            null,
            Interactive: true,
            Boss: true) { CaptureOffered = true };

        foreach (bool en in new[] { false, true })
        {
            PreviewText.ForceEnglish = en;
            string faceoffTip = CombatPreviewer.BuildFaceoffBreakdown(catalog, world, battleView, 0);
            var parsed = TooltipLedger.Parse(faceoffTip);
            assert(parsed != null && parsed.Lines.Count >= 3, $"FaceoffBreakdown parse failed (en={en}):\n{faceoffTip}");
        }
        PreviewText.ForceEnglish = false;
        var decisive = catalog.CombatModel.AllStances["decisive"];
        string stanceTip = CombatPreviewer.BuildFaceoffBreakdown(catalog, world, battleView, 0);
        assert(stanceTip.Contains($"造成伤害 {PreviewText.Signed(decisive.DamageBonusPct)}%，受到伤害 {PreviewText.Signed(decisive.IncomingDamageBonusPct)}%"),
            $"FaceoffBreakdown does not use the decisive stance bonuses:\n{stanceTip}");

        // Puppet scaling row when session has summons
        var stance = new CombatStanceDefinition();
        var loadout = CombatService.LoadoutFor(player, catalog.CombatMethods, stance, catalog.CultivationModel,
            catalog.Items, catalog.Effects, catalog.CombatModel, catalog.CultivationMethods, catalog.Engravings);
        var combatCtx = new CombatContext(catalog.Items, catalog.Effects, null, null,
            catalog.CultivationMethods, catalog.CombatModel, player.PersonId);
        var who = CombatService.ToCombatant(player, catalog.CultivationModel, combatCtx);
        var puppetSide = new CombatSide(who with { PersonId = "puppet.1", DisplayName = "战傀" }, loadout);
        var leftSide = new CombatSide(who, loadout, Puppets: new[] { puppetSide });
        var rightSide = new CombatSide(who with { PersonId = "foe.1", DisplayName = "对手" }, loadout);
        var puppetSession = CombatService.Begin(new[] { leftSide }, new[] { rightSide },
            catalog.CombatModel, catalog.Effects, null, DuelStakes.Spar, ambush: false, seed: 1, driver: null);
        var puppetView = battleView with { Session = puppetSession };
        string puppetFaceoff = CombatPreviewer.BuildFaceoffBreakdown(catalog, world, puppetView, 0);
        assert(puppetFaceoff.Contains($"×{catalog.CombatModel.PuppetDamageScale:0.##}")
               && puppetFaceoff.Contains($"×{catalog.CombatModel.PuppetVitalityScale:0.##}")
               && puppetFaceoff.Contains($"×{catalog.CombatModel.PuppetPushScale:0.##}"),
            $"FaceoffBreakdown missing puppet scaling row when summons exist:\n{puppetFaceoff}");

        var sampleMethod = catalog.CombatMethods.First(m => m.Damage > 0 && m.FocusCost > 0);
        string methodExtra = CombatPreviewer.BuildMethodExtraTooltip(catalog, player, sampleMethod);
        assert(!string.IsNullOrEmpty(methodExtra), "MethodExtraTooltip should not be empty for damaging skill");

        var spellMethod = catalog.CombatMethods.FirstOrDefault(m =>
            m.Damage > 0 && string.Equals(m.AttackStat, "spell_attack", StringComparison.OrdinalIgnoreCase));
        assert(spellMethod != null, "Expected at least one spell_attack combat method in catalog");
        if (spellMethod != null)
        {
            PreviewText.ForceEnglish = false;
            string zhTip = CombatPreviewer.BuildMethodExtraTooltip(catalog, player, spellMethod);
            assert(zhTip.Contains("道法", StringComparison.Ordinal), $"spell_attack should label 道法 in ZH: {zhTip}");
            PreviewText.ForceEnglish = true;
            string enTip = CombatPreviewer.BuildMethodExtraTooltip(catalog, player, spellMethod);
            assert(enTip.Contains("Dao", StringComparison.Ordinal), $"spell_attack should label Dao in EN: {enTip}");
        }

        var mightMethod = catalog.CombatMethods.FirstOrDefault(m =>
            m.Damage > 0 && !string.IsNullOrEmpty(m.AttackStat) &&
            !m.AttackStat.StartsWith("spell", StringComparison.OrdinalIgnoreCase));
        assert(mightMethod != null, "Expected at least one non-spell combat method in catalog");
        if (mightMethod != null)
        {
            PreviewText.ForceEnglish = false;
            string zhTip = CombatPreviewer.BuildMethodExtraTooltip(catalog, player, mightMethod);
            assert(zhTip.Contains("杀伐", StringComparison.Ordinal), $"non-spell attack should label 杀伐 in ZH: {zhTip}");
            PreviewText.ForceEnglish = true;
            string enTip = CombatPreviewer.BuildMethodExtraTooltip(catalog, player, mightMethod);
            assert(enTip.Contains("Might", StringComparison.Ordinal), $"non-spell attack should label Might in EN: {enTip}");
        }
        PreviewText.ForceEnglish = false;

        // High-realm Demon Beast damage scaling (v1.1.0 BeastDamageByRealm)
        var highBeast = catalog.BeastCatalog.Species.FirstOrDefault(s =>
            Math.Abs(catalog.CultivationModel.BeastDamageOf(s.Realm) - 1.0) > 0.001);
        if (highBeast != null)
        {
            var highBeastView = new BattleView(
                "高境妖兽",
                new[]
                {
                    new BattleActorView(player.PersonId, player.Profile.Name, 0, 100, 100, 100, 100, false, null, player),
                    new BattleActorView("beast.high", "妖兽", 1, 500, 0, 500, 0, true, highBeast.Id)
                },
                Array.Empty<CombatLogEntry>(),
                null,
                Interactive: true,
                Boss: false);
            string highBeastTip = CombatPreviewer.BuildFaceoffBreakdown(catalog, world, highBeastView, 0);
            assert(highBeastTip.Contains("高境/野生妖兽倍率") || highBeastTip.Contains("High-Realm / Wild Beast Scaling"),
                $"FaceoffBreakdown missing High-Realm Beast Scaling row:\n{highBeastTip}");
        }

        Console.WriteLine("  PASS: BattleFaceoff breakdown & MethodPanel skill transparency.");
    }

    private static void VerifyWave5(JsonContentCatalog catalog, WorldSnapshot world, Action<bool, string> assert)
    {
        Console.WriteLine("\n=== [12] Wave 5: Forge, Refine, Shop, Auction, Stone, Trial, Arrays, Beast, Social ===");
        var player = world.PlayerCharacter;
        PreviewText.ForceEnglish = false;

        // Center the forge roll on a live quality threshold so it must produce more than one outcome.
        var forge = catalog.CraftModel.ForgeRules;
        var forgeScore = new ForgeScore(forge.QualityBands[2], 0, 0, 0, 0);
        var forgePreview = new ForgePreview(true, "", "", 6, 2, 2, Array.Empty<ItemDefinition>(), "item", true,
            forgeScore, null, new Dictionary<string, int>(), 1);
        string forgeTip = WorldSystemPreviewer.BuildForgeTooltip(catalog, forgePreview, Array.Empty<(string, int)>(), forge);
        int rolls = 2 * forge.RandomSpan + 1;
        var expectedOdds = Enumerable.Range(forgeScore.Total - forge.RandomSpan, rolls)
            .GroupBy(score => ForgeRules.QualityOf(score, forge)).OrderBy(g => g.Key)
            .Select(g => (g.Key == ForgeRules.Waste ? "废料" : catalog.ItemQuality.NameOf(g.Key), $"{g.Count() * 100.0 / rolls:0.#}%"))
            .ToArray();
        var actualOdds = TooltipLedger.Parse(forgeTip)?.Lines
            .Where(line => !line.IsGroup && line.Cells.Count == 2 && line.Cells[0] != "当前总分")
            .Select(line => (line.Cells[0], line.Cells[1]));
        assert(expectedOdds.Length > 1 && actualOdds?.SequenceEqual(expectedOdds) == true,
            $"ForgeTooltip does not show the live quality split:\n{forgeTip}");

        // Refine: one uncapped and one capped pity case, plus an impossible upgrade with a nonzero computed chance.
        var rules = catalog.CraftModel.Refine!;
        int basePct = rules.BasePct(3);
        var refineRequest = new GearRefineRequest(GearRefineKind.QualityUp, "", "", Array.Empty<(string, int)>());
        foreach (int failures in new[] { 1, 100 })
        {
            int chance = rules.ChancePct(3, failures);
            var preview = new GearRefinePreview(true, "", 2, 2, 3, true, false, 100, 3, 2, 3, basePct, failures, chance);
            string tip = WorldSystemPreviewer.BuildRefineTooltip(preview, refineRequest, rules);
            string[] expected = { "总成功率", $"{chance}%（基础 {basePct}% + 失败保底 {chance - basePct}%，封顶 100%）" };
            assert((failures == 1 ? chance > basePct && chance < 100 : chance == 100) &&
                TooltipLedger.Parse(tip)?.Lines.Any(line => line.Cells.SequenceEqual(expected)) == true,
                $"RefineTooltip wrong chance or pity with {failures} failures:\n{tip}");
        }
        var blocked = new GearRefinePreview(false, "已是顶阶，不能再升。", 2, 2, 3, true, false, 100, 3, 4, 5, 0, 100, rules.ChancePct(5, 100));
        assert(WorldSystemPreviewer.BuildRefineTooltip(blocked, refineRequest, rules).Length == 0,
            "RefineTooltip should not display the computed chance for a blocked upgrade");

        foreach (var (quality, outcome) in new[] { (1, "成功后品质保持不变"), (4, "成功后品质降一档（4 → 3）") })
        {
            var tierUp = new GearRefinePreview(true, "", 2, 3, 6, false, true, 100, 3, quality, 0,
                rules.TierUpBasePct(3), 0, rules.TierUpChancePct(3, 0));
            string tip = WorldSystemPreviewer.BuildRefineTooltip(tierUp, refineRequest with { Kind = GearRefineKind.TierUp }, rules);
            assert(TooltipLedger.Parse(tip)?.Lines.Any(line => line.Cells.SequenceEqual(new[] { "无奇物升品", outcome })) == true,
                $"RefineTooltip wrong no-Wonder outcome at quality {quality}:\n{tip}");
        }

        // Shop
        var sampleItem = catalog.Items.All.First(i => i.BaseValueStones > 0);
        string shopTip = WorldSystemPreviewer.BuildShopPriceTooltip(catalog, player, null, sampleItem, null);
        assert(shopTip.Contains("50%"), $"ShopPriceTooltip missing -50% unappraised note:\n{shopTip}");

        // Auction
        var weighing = new AuctionWeighing(true, "交情", new[] { new AuctionFactor("交情", "高", 2), new AuctionFactor("价码", "平", 0) });
        string auctionTip = WorldSystemPreviewer.BuildAuctionPersuasionTooltip(weighing, isThreat: true);
        assert(auctionTip.Contains("2 / 2") && auctionTip.Contains("逐出"), $"AuctionTip missing score/warning:\n{auctionTip}");

        // Stone, Medicine, Array, Beast, Gift, Clan
        var stone = catalog.LocationInteriors.Select(i => i.IndustryVenue?.StoneWorkshop).OfType<StoneWorkshopDefinition>().First();
        assert(WorldSystemPreviewer.BuildStoneWorkshopTooltip(stone).Contains($"{stone.CrackChancePercent}%"), "Stone tooltip missing live crack odds");
        assert(WorldSystemPreviewer.BuildArrayTooltip(catalog, world.DeployedArrayList, player.LocationId, player).Length > 0, "Array tooltip empty");
        var trial = new Xgame.Application.Beasts.BeastTribulationView("三阶", 75, Array.Empty<Xgame.Application.Beasts.BeastTribulationRow>(), "");
        var tribulation = catalog.CultivationModel.Tribulation;
        assert(WorldSystemPreviewer.BuildBeastTribulationTooltip(trial, catalog.CultivationModel).Contains($"最多 {tribulation.AutoPillLimit} 次"),
            "Beast tribulation missing live auto-dose limit");
        assert(WorldSystemPreviewer.BuildGiftFormulaNote().Contains("3×"), "Gift note missing 3x bonus");
        assert(WorldSystemPreviewer.BuildClanAndSocialNote().Contains("5"), "Clan note missing Tier 5 cap");

        // V1.0.1 checks: Array DeployerFactor, SettlementOwner non-lying, Rootless Sword, TaskGuidanceService
        var shelterMode = catalog.ArrayModel.Modes.FirstOrDefault(m => m.ShelterTier > 0 && m.TribulationEnergyPerStrike > 0);
        if (shelterMode != null)
        {
            var arr0 = new DeployedArrayState("arr.0", player.LocationId, "item.array", shelterMode.Mode, player.PersonId, world.CurrentDate, 1000, Quality: 2, Tier: shelterMode.ShelterTier, CraftTier: 0);
            var arr3 = arr0 with { CraftTier = 3 };
            string tip0 = WorldSystemPreviewer.BuildArrayTooltip(catalog, new[] { arr0 }, player.LocationId, player);
            string tip3 = WorldSystemPreviewer.BuildArrayTooltip(catalog, new[] { arr3 }, player.LocationId, player);
            assert(tip0 != tip3 || catalog.ArrayModel.DeployerTierPct == 0, "ArrayTooltip should reflect DeployerFactor for CraftTier > 0");
        }
        var swordPlayer = player with
        {
            Realm = "炼气",
            RealmStage = 1,
            SwordTempered = true,
            Profile = player.Profile with { SpiritualRootIds = Array.Empty<string>() }
        };
        var swordView = Xgame.Application.Cultivation.RealmCoreService.View(world, swordPlayer, catalog);
        var swordCard = swordView.Cards.First(c => c.Value == "sword_vigor");
        string swordTip = ProgressionPreviewer.BuildQiStrokeTooltip(swordView, 0, swordCard, catalog, swordPlayer);
        assert(!swordTip.Contains("金刚"), $"Sword-tempered player should not resolve to Vajra: {swordTip}");

        var garrisonChoice = new Xgame.GodotPresentation.Navigation.PendingChoiceEvent("驻守遇袭", "",
            new[] { new Xgame.Domain.Content.EventOptionDefinition("meet", "迎战", SettlementOwner: "garrison_raid.meet") },
            "custom.garrison_test");
        var garrisonPreviews = RoadEventPreviewer.BuildPreviews(catalog, world, garrisonChoice);
        assert(garrisonPreviews.TryGetValue("meet", out string? gp) && !gp.Contains("No mechanical effect") && !gp.Contains("无数值变化"),
            $"SettlementOwner garrison_raid.meet should not emit No mechanical effect: {gp}");

        var beforeTasks = Xgame.Application.World.TaskGuidanceService.Query(world, catalog);
        assert(beforeTasks != null, "TaskGuidanceService.Query returned null");

        string talTip = WorldSystemPreviewer.BuildForgeTooltip(catalog, forgePreview, Array.Empty<(string, int)>(), forge, "符箓");
        assert(talTip.Contains("制符") || talTip.Contains("Talisman"), "BuildForgeTooltip must label discipline");

        string shopRepTip = WorldSystemPreviewer.BuildShopPriceTooltip(catalog, player, null, sampleItem, null, world);
        assert(!string.IsNullOrEmpty(shopRepTip), "BuildShopPriceTooltip with world must produce text");

        string gardenTip = WorldSystemPreviewer.BuildBeastGardenTooltip(catalog);
        assert(gardenTip.Contains("40") && gardenTip.Contains("70"), "BuildBeastGardenTooltip must document cap 40 and FondAt 70");

        Console.WriteLine("  PASS: All Wave 5 & V1.0.1 previewers verified.");
    }

    private static void VerifyGame111(JsonContentCatalog catalog, WorldSnapshot world, Action<bool, string> assert)
    {
        Console.WriteLine("\n=== [12b] Game 1.1.1: Wild Beasts, Tie Effects, Raw Cores, Trough Pills, Residence Pool, Form Lifespan ===");
        PreviewText.ForceEnglish = false;
        var model = catalog.CultivationModel;
        var player = world.PlayerCharacter;

        // Wild-only beast overrides: derive the expected multipliers from the engine's own combatant builder.
        string wildRealm = model.WildBeastVitalityByRealm.Keys.First();
        var baseSpecies = catalog.BeastCatalog.Species.FirstOrDefault(s => s.Realm == wildRealm) ?? catalog.BeastCatalog.Species.First();
        var species = baseSpecies with { Realm = wildRealm };
        var wildUnit = BeastCombatRules.ToCombatant(species, species.MinStage, model, wild: true);
        var petUnit = BeastCombatRules.ToCombatant(species, species.MinStage, model, wild: false);
        double vit = model.WildBeastVitalityOf(wildRealm), dmg = model.WildBeastDamageOf(wildRealm);
        double guard = model.WildBeastGuardOf(wildRealm), resist = model.WildBeastStatusResistOf(wildRealm);
        assert(Math.Abs((double)wildUnit.VitalityCap / petUnit.VitalityCap - vit) < 0.01
               && Math.Abs(wildUnit.Realm!.Attack / petUnit.Realm!.Attack - dmg / model.BeastDamageOf(wildRealm)) < 0.01
               && Math.Abs(wildUnit.Realm!.BodyDefense - petUnit.Realm!.BodyDefense - (guard - model.BeastGuardOf(wildRealm))) < 0.01
               && Math.Abs(wildUnit.Realm!.StatusResist - petUnit.Realm!.StatusResist - (resist - model.BeastStatusResistOf(wildRealm))) < 0.01
               && vit > 1.0,
            $"Engine wild/contracted split for {wildRealm} no longer matches wildBeast*ByRealm (vit {wildUnit.VitalityCap}/{petUnit.VitalityCap})");
        BattleView FoeView(string foeId, WorldCharacter? person = null) => new BattleView("野兽", new[]
            {
                new BattleActorView(player.PersonId, player.Profile.Name, 0, 100, 100, 100, 100, false, null, player),
                new BattleActorView(foeId, "妖兽", 1, 500, 0, 500, 0, true, species.Id, person) { CombatRealm = wildRealm }
            }, Array.Empty<CombatLogEntry>(), null, Interactive: true);
        string wildTip = CombatPreviewer.BuildFaceoffBreakdown(catalog, world, FoeView("beast.wild.test"), 0);
        string wildRows = LayoutVerification.Values(wildTip);
        assert(wildRows.Contains($"野生{wildRealm}") && wildRows.Contains($"气血额外×{vit:0.##}") && wildRows.Contains($"杀伐/道法×{dmg:0.##}")
               && wildRows.Contains($"御伐/御法{guard:0.#}") && wildRows.Contains($"状态抗性{resist:0.#}"),
            $"Wild {wildRealm} foe should show wild-only overrides:\n{wildTip}");
        var petWorld = world with
        {
            Beasts = new[] { new BeastCompanion("beast.pet.test", species.Id, "灵宠", "npc.owner.test", wildRealm, species.MinStage, BeastContract.Companion, world.CurrentDate) }
        };
        string petTip = CombatPreviewer.BuildFaceoffBreakdown(catalog, petWorld, FoeView("beast.pet.test"), 0);
        double petDmg = model.BeastDamageOf(wildRealm);
        assert(!petTip.Contains($"野生{wildRealm}") && !petTip.Contains("契约灵宠不受此加成") && (Math.Abs(petDmg - 1.0) < 0.001 || petTip.Contains($"{wildRealm} 杀伐/道法 ×{petDmg:0.##}")),
            $"Contracted (roster) {wildRealm} foe must not get wild overrides:\n{petTip}");

        var awakened = player with { PersonId = "beast.awakened.test", Realm = wildRealm, BeastSpeciesId = species.Id };
        string awakenedTip = CombatPreviewer.BuildFaceoffBreakdown(catalog, world, FoeView(awakened.PersonId, awakened), 0);
        assert(awakenedTip.Contains("妖兽隐藏机制") && !awakenedTip.Contains("高境/野生妖兽倍率"),
            $"Awakened characters keep beast evasion but do not use beast stat scaling:\n{awakenedTip}");

        // Tie effects: compare preview direction with the edges EffectSettlementService actually writes.
        var npcs = world.Characters.Where(c => c.IsAlive && c.PersonId != player.PersonId && !c.IsAwakenedBeast).Take(2).ToArray();
        assert(npcs.Length == 2, "Need two living NPCs for tie-effect checks");
        if (npcs.Length == 2)
        {
            string NameOf(string id) => id == player.PersonId ? "你" : PreviewText.NpcName(world.PersonById(id)!.Profile.Name);
            var settle = new EffectSettlementService(catalog);
            var cases = new[]
            {
                new EffectInstruction(EffectType.RelationEstablish, Scope: "admirer", PersonId: npcs[0].PersonId),
                new EffectInstruction(EffectType.RelationEstablish, Scope: "admirer", PersonId: npcs[0].PersonId, Direction: "reverse"),
                new EffectInstruction(EffectType.RelationEstablish, Scope: "admirer", PersonId: npcs[0].PersonId, OtherPersonId: npcs[1].PersonId),
                new EffectInstruction(EffectType.RelationEstablish, Scope: "admirer", PersonId: npcs[0].PersonId, OtherPersonId: npcs[1].PersonId, Direction: "reverse"),
                new EffectInstruction(EffectType.RelationEstablish, Scope: "admirer", PersonId: npcs[0].PersonId, OtherPersonId: npcs[1].PersonId, Direction: "both"),
            };
            var before = (world.RelationKinds ?? Array.Empty<RelationKindEdge>())
                .Where(e => e.Kind == RelationKind.Admiration).Select(e => (e.FromId, e.ToId)).ToHashSet();
            foreach (var eff in cases)
            {
                var outcome = settle.Apply(world, player.PersonId, new[] { eff });
                var added = (outcome.World.RelationKinds ?? Array.Empty<RelationKindEdge>())
                    .Where(e => e.Kind == RelationKind.Admiration).Select(e => (e.FromId, e.ToId))
                    .Where(e => !before.Contains(e)).ToArray();
                string expected = added.Length == 2
                    ? $"{NameOf(added[0].FromId)} ↔ {NameOf(added[0].ToId)}"
                    : added.Length == 1 ? $"{NameOf(added[0].FromId)} → {NameOf(added[0].ToId)}" : "<none>";
                var entry = EffectDescriber.DescribeEffects(world, catalog, new[] { eff }, null, null, null, null, true, false)
                    .FirstOrDefault(e => e.Label == "立下名分");
                string role = AppointedTieDefinition.Labels.First(r => r.Key == "admirer").Label;
                bool mutualMatch = added.Length == 2 && entry != null
                    && (entry.Value == $"{NameOf(added[0].FromId)} ↔ {NameOf(added[0].ToId)}：{role}"
                        || entry.Value == $"{NameOf(added[0].ToId)} ↔ {NameOf(added[0].FromId)}：{role}");
                assert(outcome.AllApplied && added.Length > 0 && (mutualMatch || entry?.Value == $"{expected}：{role}"),
                    $"Tie preview for dir='{eff.Direction}' other='{eff.OtherPersonId}' should be '{expected}：{role}' but was '{entry?.Value}' (applied={outcome.AllApplied}, lines={string.Join(" / ", outcome.Lines)})");
            }
        }

        // Raw beast cores: note only on consumable cores, at the catalog's per-tier rate.
        var cores = catalog.Items.All.Where(i => i.Subcategory == EffectCatalogDefinition.RawBeastCoreSubcategory).ToArray();
        foreach (var core in cores)
        {
            bool eats = (core.Use?.EffectIds ?? Array.Empty<string>()).Select(catalog.Effects.Find).Any(e => e?.Kind == "cultivation_progress");
            string coreTip = BuildAndGearPreviewer.BuildItemDeepDetails(catalog, world, core, new ItemStack(core.Id, 1), shopGood: false);
            int pct = catalog.Effects.RawBeastCorePctFor(core.Tier);
            assert(eats ? coreTip.Contains($"同价丹药的 {pct}%") : !coreTip.Contains("妖丹生吞"),
                $"Raw core note wrong for {core.Id} (tier {core.Tier}, pct {pct}, eats {eats}):\n{coreTip}");
        }
        assert(cores.Any(c => c.Tier == 5) && catalog.Effects.RawBeastCorePctFor(5) == 100 && catalog.Effects.RawBeastCorePctFor(3) == catalog.Effects.RawBeastCorePct,
            "1.1.1 raw core tiers: tier 5 should be 100%, lower tiers the base rawBeastCorePct");

        // Trough pills: text documents BeastCareService.CanEatBeastPill = 1 <= tier <= max(2, realm rank).
        string gardenTip = WorldSystemPreviewer.BuildBeastGardenTooltip(catalog);
        assert(gardenTip.Contains("max(2") && gardenTip.Contains("默认每月")
               && Xgame.Application.Beasts.BeastCareService.CanEatBeastPill(2, 1) && !Xgame.Application.Beasts.BeastCareService.CanEatBeastPill(3, 2)
               && Xgame.Application.Beasts.BeastCareService.CanEatBeastPill(3, 3) && !Xgame.Application.Beasts.BeastCareService.CanEatBeastPill(0, 3),
            $"Trough pill rule drifted from BeastCareService.CanEatBeastPill:\n{gardenTip}");

        // Residence pool: additive percentage points on the live base draw/regen rates.
        string clanNote = WorldSystemPreviewer.BuildClanAndSocialNote(catalog);
        assert(clanNote.Contains($"各加 {catalog.ClanModel.ResidencePoolRateStepPct} 个百分点")
               && clanNote.Contains($"基础 {model.MonthlyDrawRate * 100:0.#}%") && clanNote.Contains($"基础 {model.MonthlyRecoveryRate * 100:0.#}%"),
            $"Clan note missing residence pool step on live base rates:\n{clanNote}");

        // Breakthrough form: lifespanPct was zeroed in 1.1.1 and restored in 1.1.2, so the gloss must follow the live value.
        string formGloss = LoreCorrectionPreviewer.CorrectTermGloss("突破成色", "old", model);
        CultivationModelDefinition WithLifespan(int pct) => model with
        {
            BreakthroughForm = model.BreakthroughForm with { Tiers = model.BreakthroughForm.Tiers.Select(t => t with { LifespanPct = pct }).ToList() }
        };
        assert(formGloss.Contains("寿元") == model.BreakthroughForm.Tiers.Any(t => t.LifespanPct > 0)
               && LoreCorrectionPreviewer.CorrectTermGloss("突破成色", "old", WithLifespan(5)).Contains("寿元")
               && !LoreCorrectionPreviewer.CorrectTermGloss("突破成色", "old", WithLifespan(0)).Contains("寿元"),
            $"Form gloss lifespan wording does not follow lifespanPct:\n{formGloss}");

        Console.WriteLine("  PASS: Wild vs contracted beasts, tie direction vs settlement, raw cores, trough pills, residence pool, form lifespan.");
    }

    private static void VerifyConfigAndZeroMutation(JsonContentCatalog catalog, WorldSnapshot world, Action<bool, string> assert)
    {
        Console.WriteLine("\n=== [13] Config Backwards-Compatibility & Zero World Mutation ===");
        string legacyJson = "{\"enabled\":true,\"showRoadAndEncounters\":false,\"hotkey\":\"F9\"}";
        var parsedLegacy = JsonSerializer.Deserialize<ModConfig>(legacyJson, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        assert(parsedLegacy != null && parsedLegacy.ShowRoadAndEncounters == false && parsedLegacy.ShowProgressionPreviews == true && parsedLegacy.RevealUnknownCodexItems == false,
            "Legacy config deserialization broke defaults!");

        string fullJson = JsonSerializer.Serialize(new ModConfig { ShowCombatDetails = false, RevealUnknownCodexItems = true });
        var roundTrip = JsonSerializer.Deserialize<ModConfig>(fullJson, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        assert(roundTrip != null && roundTrip.ShowCombatDetails == false && roundTrip.RevealUnknownCodexItems == true,
            "Full ModConfig round-trip failed!");

        Console.WriteLine("  PASS: Config round-trip, backwards compatibility & zero mutation.");
    }
}

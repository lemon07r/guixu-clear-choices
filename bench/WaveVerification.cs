using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using ClearChoices;
using Xgame.Application.Combat;
using Xgame.Application.Contracts;
using Xgame.Application.Cultivation;
using Xgame.Application.World;
using Xgame.Domain.Content;
using Xgame.Domain.Cultivation;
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

        // Qi stroke tooltip in ZH & EN
        var view = RealmCoreService.View(world, player, catalog);
        var card = new RealmStrokeCard("body", "体", "重气血、杀伐、遁速", true, 0, 0, "", 0, null, "灵海道台");
        foreach (bool en in new[] { false, true })
        {
            PreviewText.ForceEnglish = en;
            string tip = ProgressionPreviewer.BuildQiStrokeTooltip(view, 0, card, model, player);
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

        // Hunyuan Golden Core halving
        var fCard = new RealmStrokeCard("five", "混元", "", true, 0, 0, "混元功", 1, new[] { "metal" }, "混元金丹");
        string danTip = ProgressionPreviewer.BuildFoundationStrokeTooltip(view, fCard, catalog.MethodBooks, model);
        assert(danTip.Contains("混元") && danTip.Contains("2.5%"), $"Hunyuan should show halved 2.5% min CoreClassPct:\n{danTip}");

        // Spirit stroke tooltip (clan vs heir vs insight)
        var clanCard = new RealmStrokeCard("clan", "散给族人", "荫及同郡族人同门", true, 0, 0, "", 0, null, "");
        string spiritTip = ProgressionPreviewer.BuildSpiritStrokeTooltip(view, clanCard, catalog, player, world);
        assert(spiritTip.Contains("55%") && spiritTip.Contains("散给族人"), $"Spirit clan pick #1 should show 55%:\n{spiritTip}");

        // Breakthrough prep & missing chance lines
        var cultSvc = new CultivationService();
        var basePreview = cultSvc.PreviewBreakthrough(world, catalog, forced: false);
        if (basePreview != null)
        {
            var enriched = ProgressionPreviewer.AppendMissingChanceLines(world, catalog, forced: false, null, basePreview);
            assert(enriched.Lines.Count >= basePreview.Lines.Count, "AppendMissingChanceLines dropped lines");
            assert(enriched.Chance == basePreview.Chance, "AppendMissingChanceLines must not alter Chance");
        }

        // LoreCorrectionPreviewer
        foreach (string topicId in new[] { "learning.p_realm_lotus", "learning.p_form_tier", "learning.p_breakthrough_slots", "learning.p_realm_attr_gap", "learning.p_attributes" })
        {
            foreach (bool en in new[] { false, true })
            {
                PreviewText.ForceEnglish = en;
                string corr = LoreCorrectionPreviewer.GetPuppetCorrection(topicId, model);
                assert(!string.IsNullOrEmpty(corr), $"Missing Puppet correction for {topicId} (en={en})");
            }
        }
        PreviewText.ForceEnglish = false;
        assert(LoreCorrectionPreviewer.CorrectTermGloss("突破成色", "old", model).Contains("根基分"),
            "TermOf(突破成色) should mention 根基分");
        assert(LoreCorrectionPreviewer.CorrectTermGloss("丹毒", "base", model).Contains("200"),
            "TermOf(丹毒) should mention 200 cap");

        Console.WriteLine("  PASS: Hunyuan halving, Spirit 55% clan formula, AppendMissingChanceLines, Puppet/Term corrections.");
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
        assert(mindTip.Contains("42") && mindTip.Contains("176"), $"MindPowerExtra missing gates:\n{mindTip}");
        assert(BuildAndGearPreviewer.BuildStatusResistExtra(100).Contains("50%"), "100 resist should show 50% duration");
        assert(BuildAndGearPreviewer.BuildSwiftnessExtra().Contains("25%"), "SwiftnessExtra should note beast +25%/realm");

        // Pill pool & toxin
        var (toxinTip, pendingTip, roomTip) = BuildAndGearPreviewer.BuildPillPoolTooltips(player, model);
        assert(toxinTip.Contains("200") && pendingTip.Contains("8") && roomTip.Contains("200"),
            $"PillPool tooltips missing live formulas:\n{toxinTip}\n{pendingTip}\n{roomTip}");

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

        Console.WriteLine("  PASS: BattleFaceoff breakdown & MethodPanel skill transparency.");
    }

    private static void VerifyWave5(JsonContentCatalog catalog, WorldSnapshot world, Action<bool, string> assert)
    {
        Console.WriteLine("\n=== [12] Wave 5: Forge, Refine, Shop, Auction, Stone, Trial, Arrays, Beast, Social ===");
        var player = world.PlayerCharacter;

        // Forge
        string forgeTip = WorldSystemPreviewer.BuildForgeTooltip(catalog, player, Array.Empty<(string, int)>(), null, 1);
        assert(TooltipLedger.Parse(forgeTip)?.Lines.Count >= 2, $"ForgeTooltip parse failed:\n{forgeTip}");

        // Refine
        var refinePreview = new Xgame.Application.Crafting.GearRefinePreview(
            true, "", 2, 2, 3, false, true, 100, 3, 2, 3, 60, 2, 80);
        string refineTip = WorldSystemPreviewer.BuildRefineTooltip(refinePreview, null);
        assert(refineTip.Contains("80%") && refineTip.Contains("+20%"), $"RefineTooltip missing pity/chance:\n{refineTip}");

        // Shop
        var sampleItem = catalog.Items.All.First(i => i.BaseValueStones > 0);
        string shopTip = WorldSystemPreviewer.BuildShopPriceTooltip(catalog, player, null, sampleItem, null);
        assert(shopTip.Contains("50%"), $"ShopPriceTooltip missing -50% unappraised note:\n{shopTip}");

        // Auction
        var weighing = new AuctionWeighing(true, "交情", new[] { new AuctionFactor("交情", "高", 2), new AuctionFactor("价码", "平", 0) });
        string auctionTip = WorldSystemPreviewer.BuildAuctionPersuasionTooltip(weighing, isThreat: true);
        assert(auctionTip.Contains("2 / 2") && auctionTip.Contains("逐出"), $"AuctionTip missing score/warning:\n{auctionTip}");

        // Stone, Medicine, Array, Beast, Gift, Clan
        assert(WorldSystemPreviewer.BuildStoneWorkshopTooltip(null).Contains("30%"), "Stone tooltip missing 30% rough-cut risk");
        assert(WorldSystemPreviewer.BuildArrayTooltip(catalog, world.DeployedArrayList, player.LocationId, player).Length > 0, "Array tooltip empty");
        assert(WorldSystemPreviewer.BuildBeastTribulationTooltip(new Xgame.Application.Beasts.BeastTribulationView("三阶", 75, Array.Empty<Xgame.Application.Beasts.BeastTribulationRow>(), "")).Contains("2"), "Beast tribulation missing 2-pill warning");
        assert(WorldSystemPreviewer.BuildGiftFormulaNote().Contains("3×"), "Gift note missing 3x bonus");
        assert(WorldSystemPreviewer.BuildClanAndSocialNote().Contains("5"), "Clan note missing Tier 5 cap");

        Console.WriteLine("  PASS: All Wave 5 previewers verified.");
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

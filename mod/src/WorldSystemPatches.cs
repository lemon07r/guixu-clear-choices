using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Reflection;
using Godot;
using HarmonyLib;
using Xgame.Application.Beasts;
using Xgame.Application.Contracts;
using Xgame.Application.Crafting;
using Xgame.Application.Society;
using Xgame.Application.World;
using Xgame.Domain.Content;
using Xgame.Domain.Society;
using Xgame.Domain.World;
using Xgame.GodotPresentation.Navigation;
using Xgame.GodotPresentation.Ui;

namespace ClearChoices;

internal static class WorldSystemPatches
{
    private static readonly AccessTools.FieldRef<BuildingRoomScene, ScreenContext>? RoomContextRef =
        PatchUtil.SafeFieldRef<BuildingRoomScene, ScreenContext>("_context");
    private static readonly MethodInfo? RoomForgeRequest = AccessTools.Method(typeof(BuildingRoomScene), "ForgeRequest");
    private static readonly MethodInfo? RoomRefineRequest = AccessTools.Method(typeof(BuildingRoomScene), "RefineRequest");

    private static readonly AccessTools.FieldRef<AuctionHall, ScreenContext>? AuctionContextRef =
        PatchUtil.SafeFieldRef<AuctionHall, ScreenContext>("_context");
    private static readonly AccessTools.FieldRef<AuctionHall, string>? AuctionTargetRef =
        PatchUtil.SafeFieldRef<AuctionHall, string>("_target");
    private static readonly AccessTools.FieldRef<AuctionHall, Button?>? AuctionPleaBtnRef =
        PatchUtil.SafeFieldRef<AuctionHall, Button?>("_cardPlea");
    private static readonly AccessTools.FieldRef<AuctionHall, Button?>? AuctionThreatBtnRef =
        PatchUtil.SafeFieldRef<AuctionHall, Button?>("_cardThreat");

    private static readonly AccessTools.FieldRef<StoneWorkshopPanel, ScreenContext>? StoneContextRef =
        PatchUtil.SafeFieldRef<StoneWorkshopPanel, ScreenContext>("_context");
    private static readonly AccessTools.FieldRef<StoneWorkshopPanel, string>? StoneSiteRef =
        PatchUtil.SafeFieldRef<StoneWorkshopPanel, string>("_site");
    private static readonly AccessTools.FieldRef<VenuePost, VenueTradePanel>? StonePostPanelRef =
        PatchUtil.SafeFieldRef<VenuePost, VenueTradePanel>("_panel");

    private static readonly AccessTools.FieldRef<MedicineTrialPanel, ScreenContext>? MedContextRef =
        PatchUtil.SafeFieldRef<MedicineTrialPanel, ScreenContext>("_context");
    private static readonly AccessTools.FieldRef<MedicineTrialPanel, VBoxContainer>? MedContentsRef =
        PatchUtil.SafeFieldRef<MedicineTrialPanel, VBoxContainer>("_contents");

    private static readonly AccessTools.FieldRef<BeastAwakeningPanel, Label>? BeastChanceRef =
        PatchUtil.SafeFieldRef<BeastAwakeningPanel, Label>("_trialChance");
    private static readonly AccessTools.FieldRef<BeastAwakeningPanel, ScreenContext>? BeastContextRef =
        PatchUtil.SafeFieldRef<BeastAwakeningPanel, ScreenContext>("_context");

    private static readonly AccessTools.FieldRef<FactionPanel, VBoxContainer>? FactionOverviewRef =
        PatchUtil.SafeFieldRef<FactionPanel, VBoxContainer>("_overview");
    private static readonly AccessTools.FieldRef<InteractionPanel, ScreenContext>? InteractionContextRef =
        PatchUtil.SafeFieldRef<InteractionPanel, ScreenContext>("_context");
    private static readonly MethodInfo? GiftHealRow = AccessTools.Method(typeof(InteractionPanel), "IsHealRow");
    private static readonly AccessTools.FieldRef<FactionPanel, ScreenContext>? FactionContextRef =
        PatchUtil.SafeFieldRef<FactionPanel, ScreenContext>("_context");

    public static void Apply(Harmony harmony)
    {
        PatchUtil.TryPatch(harmony, AccessTools.Method(typeof(BuildingRoomScene), "BuildForgeWorkspace"),
            typeof(WorldSystemPatches), postfix: nameof(AfterBuildForge));

        PatchUtil.TryPatch(harmony, AccessTools.Method(typeof(BuildingRoomScene), "BuildRefineWorkspace"),
            typeof(WorldSystemPatches), postfix: nameof(AfterBuildRefine));

        PatchUtil.TryPatch(harmony, AccessTools.Method(typeof(BuildingRoomScene), "BuildArrayHub"),
            typeof(WorldSystemPatches), postfix: nameof(AfterBuildArrayHub));

        PatchUtil.TryPatch(harmony, AccessTools.Method(typeof(BuildingRoomScene), "BuildBeastGarden"),
            typeof(WorldSystemPatches), postfix: nameof(AfterBuildBeastGarden));

        PatchUtil.TryPatch(harmony, AccessTools.Method(typeof(AuctionHall), "RefreshCard"),
            typeof(WorldSystemPatches), postfix: nameof(AfterAuctionRefreshCard));

        PatchUtil.TryPatch(harmony, AccessTools.Method(typeof(StoneWorkshopPanel), "Refresh"),
            typeof(WorldSystemPatches), postfix: nameof(AfterStoneRefresh));

        PatchUtil.TryPatch(harmony, AccessTools.Method(typeof(StoneWorkshopPanel), "FillPost"),
            typeof(WorldSystemPatches), postfix: nameof(AfterStoneFillPost));

        PatchUtil.TryPatch(harmony, AccessTools.Method(typeof(MedicineTrialPanel), "BuildPills"),
            typeof(WorldSystemPatches), postfix: nameof(AfterMedBuildPills));

        PatchUtil.TryPatch(harmony, AccessTools.Method(typeof(BeastAwakeningPanel), "ShowTribulation"),
            typeof(WorldSystemPatches), postfix: nameof(AfterBeastShowTribulation));

        PatchUtil.TryPatch(harmony, AccessTools.Method(typeof(InteractionPanel), "BuildGiftBag"),
            typeof(WorldSystemPatches), postfix: nameof(AfterBuildGiftBag));

        PatchUtil.TryPatch(harmony, AccessTools.Method(typeof(FactionPanel), "PresentOrganization"),
            typeof(WorldSystemPatches), postfix: nameof(AfterPresentOrganization));

        PatchUtil.TryPatch(harmony, AccessTools.Method(typeof(ItemTooltip), "DetailsOf"),
            typeof(WorldSystemPatches), postfix: nameof(AfterShopItemDetails));
        PatchUtil.TryPatch(harmony, AccessTools.Method(typeof(TradeWindow), "EnsureBuilt"),
            typeof(WorldSystemPatches), postfix: nameof(AfterTradeBuilt));
        PatchUtil.TryPatch(harmony, AccessTools.Method(typeof(ItemTooltip), nameof(ItemTooltip.PresentItem)),
            typeof(WorldSystemPatches), prefix: nameof(BeforePresentItem), postfix: nameof(AfterPresentItem));
    }

    private static void AfterBuildForge(BuildingRoomScene __instance, WorldSnapshot world)
    {
        if (!ModConfig.Current.Enabled || !ModConfig.Current.ShowCraftAndTradeDetails) return;
        if (PreviewText.DisableGodotIcalls || RoomContextRef == null || RoomForgeRequest == null) return;
        try
        {
            Control? ws = FindByName(__instance, "RoomCraftWorkspace");
            Control? note = ws != null ? FindByName(ws, "RoomWorkNote") : null;
            if (note == null || RoomForgeRequest.Invoke(__instance, null) is not WorkshopCraftRequest req) return;
            ScreenContext ctx = RoomContextRef(__instance);
            CraftingRecipeDefinition? recipe = ctx.Content.CraftingRecipes.Find(req.RecipeId);
            if (recipe == null) return;
            var placed = req.Inputs.Select(i => (i.ItemId, i.Quantity)).ToArray();
            var preview = new CraftingService(ctx.Content).PreviewForge(world, world.PlayerPersonId,
                req.SlotId, recipe.ForgeClass, placed, req.Commissioned, req.Pick, req.Tool);
            var forge = ctx.Content.CraftModel.ForgeOf(recipe.CraftDiscipline) ?? ctx.Content.CraftModel.ForgeRules;
            string tip = WorldSystemPreviewer.BuildForgeTooltip(ctx.Content, preview, placed, forge, recipe.CraftDiscipline, world.PlayerCharacter, req.Commissioned);
            if (tip.Length > 0)
            {
                string title = recipe.CraftDiscipline switch
                {
                    "符箓" => PreviewText.L("制符成色概率", "Talisman Odds"),
                    "阵法" => PreviewText.L("阵法成色概率", "Array Odds"),
                    _ => PreviewText.L("炼器成色概率", "Forge Odds")
                };
                note.MouseFilter = Control.MouseFilterEnum.Stop;
                PatchUtil.SetTooltip(note, title, tip, append: true);
            }
        }
        catch { }
    }

    private static void AfterBuildRefine(BuildingRoomScene __instance, WorldSnapshot world)
    {
        if (!ModConfig.Current.Enabled || !ModConfig.Current.ShowCraftAndTradeDetails) return;
        if (PreviewText.DisableGodotIcalls || RoomContextRef == null || RoomRefineRequest == null) return;
        try
        {
            // The equipment slot shows the item card on hover and never its TooltipText, so this goes on the note below it.
            Control? ws = FindByName(__instance, "RoomRefineWorkspace");
            Control? note = ws != null ? FindByName(ws, "RoomWorkNote") : null;
            if (note == null || RoomRefineRequest.Invoke(__instance, null) is not GearRefineRequest { Kind: GearRefineKind.TierUp } req) return;
            string tip = WorldSystemPreviewer.BuildTierUpWearNote(RoomContextRef(__instance).Content, world.PlayerCharacter, req.EntryId);
            PatchUtil.SetTooltip(note, "", tip, append: true);
        }
        catch { }
    }

    private static void AfterBuildArrayHub(BuildingRoomScene __instance, WorldSnapshot world, string site)
    {
        if (!ModConfig.Current.Enabled || !ModConfig.Current.ShowSocialAndWorldDetails) return;
        if (RoomContextRef == null) return;
        try
        {
            var arrayButtons = new List<Button>();
            CollectButtonsByPrefix(__instance, "EstateArray_", arrayButtons);
            if (arrayButtons.Count == 0) return;

            ScreenContext ctx = RoomContextRef(__instance);
            string tip = WorldSystemPreviewer.BuildArrayTooltip(ctx.Content, world.DeployedArrayList, site, world.PlayerCharacter);
            if (string.IsNullOrEmpty(tip)) return;
            foreach (Button btn in arrayButtons)
            {
                if (GodotObject.IsInstanceValid(btn))
                {
                    PatchUtil.SetTooltip(btn, PreviewText.L("阵法明细", "Array Mechanics"), tip, append: true);
                }
            }
        }
        catch { }
    }

    private static void AfterBuildBeastGarden(BuildingRoomScene __instance, WorldSnapshot world)
    {
        if (!ModConfig.Current.Enabled || !ModConfig.Current.ShowSocialAndWorldDetails) return;
        if (PreviewText.DisableGodotIcalls || RoomContextRef == null) return;
        try
        {
            ScreenContext ctx = RoomContextRef(__instance);
            string tip = WorldSystemPreviewer.BuildBeastGardenTooltip(ctx.Content);
            if (string.IsNullOrEmpty(tip)) return;
            foreach (string name in new[] { "BeastGardenRosterOpen", "BeastGardenBasketOpen" })
            {
                Control? ctrl = FindByName(__instance, name);
                if (ctrl != null && GodotObject.IsInstanceValid(ctrl))
                {
                    PatchUtil.SetTooltip(ctrl, PreviewText.L("灵兽园机制", "Beast Garden Rules"), tip, append: true);
                }
            }
        }
        catch { }
    }

    private static void AfterAuctionRefreshCard(AuctionHall __instance, WorldSnapshot world, LiveAuctionSession s)
    {
        if (!ModConfig.Current.Enabled || !ModConfig.Current.ShowCraftAndTradeDetails) return;
        if (AuctionContextRef == null || AuctionTargetRef == null || AuctionPleaBtnRef == null || AuctionThreatBtnRef == null) return;
        try
        {
            ScreenContext ctx = AuctionContextRef(__instance);
            string targetId = AuctionTargetRef(__instance);
            WorldCharacter? target = world.PersonById(targetId);
            if (target == null) return;

            var rels = RelationLedger.FromSnapshot(world.Relations);
            var kinds = RelationKindGraph.Shared(world.RelationKinds);

            Button? pleaBtn = AuctionPleaBtnRef(__instance);
            if (pleaBtn != null && GodotObject.IsInstanceValid(pleaBtn))
            {
                var w = AuctionPersuasion.Plea(world, target, null, s.Price, 0, rels, kinds, ctx.Content);
                PatchUtil.SetTooltip(pleaBtn, PreviewText.L("相让判定", "Persuasion"),
                    WorldSystemPreviewer.BuildAuctionPersuasionTooltip(w, isThreat: false), append: false);
            }

            Button? threatBtn = AuctionThreatBtnRef(__instance);
            if (threatBtn != null && GodotObject.IsInstanceValid(threatBtn))
            {
                var w = AuctionPersuasion.Threat(world, target, null, rels, kinds, ctx.Content);
                PatchUtil.SetTooltip(threatBtn, PreviewText.L("威胁判定", "Threat"),
                    WorldSystemPreviewer.BuildAuctionPersuasionTooltip(w, isThreat: true), append: false);
            }
        }
        catch { }
    }

    private static void AfterStoneRefresh(StoneWorkshopPanel __instance)
    {
        if (!ModConfig.Current.Enabled || !ModConfig.Current.ShowSocialAndWorldDetails) return;
        if (PreviewText.DisableGodotIcalls || StoneContextRef == null) return;
        try
        {
            string tip = WorldSystemPreviewer.BuildStoneWorkshopTooltip(StoneRules(__instance));
            Control? openBtn = FindByName(__instance, "OpenStonePost");
            if (openBtn != null)
            {
                PatchUtil.SetTooltip(openBtn, PreviewText.L("赌石规则", "Stone Gambling"), tip, append: true);
            }
            Control? slab = FindByName(__instance, "StoneOnSlab");
            if (slab != null)
            {
                PatchUtil.SetTooltip(slab, PreviewText.L("赌石规则", "Stone Gambling"), tip, append: true);
            }
        }
        catch { }
    }

    private static void AfterStoneFillPost(StoneWorkshopPanel __instance, VenuePost sheet)
    {
        if (!ModConfig.Current.Enabled || !ModConfig.Current.ShowSocialAndWorldDetails) return;
        if (PreviewText.DisableGodotIcalls || StonePostPanelRef == null) return;
        try
        {
            VenueTradePanel sheetNode = StonePostPanelRef(sheet);
            if (!GodotObject.IsInstanceValid(sheetNode)) return;
            string tip = WorldSystemPreviewer.BuildStoneWorkshopTooltip(StoneRules(__instance));
            foreach (string name in new[] { "StoneAction_Probe", "StoneAction_RoughCut", "StoneAction_CarefulCut" })
            {
                Control? btn = FindByName(sheetNode, name);
                if (btn != null)
                {
                    PatchUtil.SetTooltip(btn, PreviewText.L("赌石规则", "Stone Gambling"), tip, append: true);
                }
            }
        }
        catch { }
    }

    private static StoneWorkshopDefinition? StoneRules(StoneWorkshopPanel panel)
    {
        if (StoneContextRef == null || StoneSiteRef == null) return null;
        string site = StoneSiteRef(panel);
        return StoneContextRef(panel).Content.LocationInteriors.FirstOrDefault(i => i.LocationId == site)?.IndustryVenue?.StoneWorkshop;
    }

    private static void AfterMedBuildPills(MedicineTrialPanel __instance, MedicineTrialView view)
    {
        if (!ModConfig.Current.Enabled || !ModConfig.Current.ShowSocialAndWorldDetails) return;
        if (MedContentsRef == null) return;
        try
        {
            VBoxContainer contents = MedContentsRef(__instance);
            if (!GodotObject.IsInstanceValid(contents)) return;
            for (int i = 0; i < view.Pills.Count; i++)
            {
                Control? btn = FindByName(contents, "TrialPill_" + (i + 1));
                if (btn != null)
                {
                    string tip = WorldSystemPreviewer.BuildMedicineTrialTooltip(view, view.Pills[i]);
                    PatchUtil.SetTooltip(btn, PreviewText.T(view.Pills[i].Name), tip, append: true);
                }
            }
        }
        catch { }
    }

    private static void AfterBeastShowTribulation(BeastAwakeningPanel __instance, BeastTribulationView trial)
    {
        if (!ModConfig.Current.Enabled || !ModConfig.Current.ShowSocialAndWorldDetails) return;
        if (PreviewText.DisableGodotIcalls || BeastChanceRef == null || BeastContextRef == null) return;
        try
        {
            Label lbl = BeastChanceRef(__instance);
            if (GodotObject.IsInstanceValid(lbl))
            {
                PatchUtil.SetTooltip(lbl, PreviewText.L("灵兽渡劫", "Beast Tribulation"),
                    WorldSystemPreviewer.BuildBeastTribulationTooltip(trial, BeastContextRef(__instance).Content.CultivationModel), append: false);
            }
        }
        catch { }
    }

    // The same bag serves healing pills, which earn no gift affinity, and taking supplies from someone.
    private static void AfterBuildGiftBag(InteractionPanel __instance, object row, bool supplies)
    {
        if (!ModConfig.Current.Enabled || !ModConfig.Current.ShowSocialAndWorldDetails) return;
        try
        {
            if (supplies || InteractionContextRef == null || GiftHealRow == null || GiftHealRow.Invoke(null, new[] { row }) is true) return;
            Control? bag = FindByName(__instance, "GiftBag") ?? FindByName(__instance, "InteractionGift");
            // Compensation to someone with a grudge settles for a fixed amount instead.
            if (bag != null && FindByName(bag, "ApologyHeader") == null)
            {
                PatchUtil.SetTooltip(bag, PreviewText.L("赠礼机制", "Gift Mechanics"),
                    WorldSystemPreviewer.BuildGiftFormulaNote(InteractionContextRef(__instance).Content), append: true);
            }
        }
        catch { }
    }

    private static void AfterPresentOrganization(FactionPanel __instance)
    {
        if (!ModConfig.Current.Enabled || !ModConfig.Current.ShowSocialAndWorldDetails) return;
        if (FactionOverviewRef == null) return;
        try
        {
            VBoxContainer ov = FactionOverviewRef(__instance);
            if (GodotObject.IsInstanceValid(ov))
            {
                PatchUtil.SetTooltip(ov, PreviewText.L("宗门与家族", "Clan & Social"),
                    WorldSystemPreviewer.BuildClanAndSocialNote(FactionContextRef?.Invoke(__instance)?.Content), append: true);
            }
        }
        catch { }
    }

    private static readonly ConditionalWeakTable<ItemTooltip, TradeWindow> TradeTooltips = new();
    private static readonly AccessTools.FieldRef<TradeWindow, ItemTooltip?>? TradeTooltipRef = PatchUtil.SafeFieldRef<TradeWindow, ItemTooltip?>("_tooltip");
    private static readonly AccessTools.FieldRef<TradeWindow, LocationSlotDefinition?>? TradeSlotRef = PatchUtil.SafeFieldRef<TradeWindow, LocationSlotDefinition?>("_slot");
    private static readonly AccessTools.FieldRef<TradeWindow, string?>? TradePersonRef = PatchUtil.SafeFieldRef<TradeWindow, string?>("_personId");
    private static readonly AccessTools.FieldRef<TradeWindow, bool>? TradeSummaryRef = PatchUtil.SafeFieldRef<TradeWindow, bool>("_localSummary");
    private static LocationSlotDefinition? _townShop;

    internal static void AfterTradeBuilt(TradeWindow __instance)
    {
        if (TradeTooltipRef?.Invoke(__instance) is { } tooltip) TradeTooltips.AddOrUpdate(tooltip, __instance);
    }

    // Auction lots, barter and barge goods are "shop goods" too, but only a trade window open at a shop sells at town prices.
    internal static void BeforePresentItem(ItemTooltip __instance) => _townShop =
        TradeTooltips.TryGetValue(__instance, out TradeWindow? window) && TradePersonRef?.Invoke(window) == null && TradeSummaryRef?.Invoke(window) != true
            ? TradeSlotRef?.Invoke(window) : null;

    internal static void AfterPresentItem() => _townShop = null;

    internal static void AfterShopItemDetails(ScreenContext context, WorldSnapshot world, ItemDefinition definition, bool shopGood, ref string __result)
    {
        if (!ModConfig.Current.Enabled || !ModConfig.Current.ShowCraftAndTradeDetails || !shopGood || _townShop is not { } shop) return;
        try
        {
            if (world.ShopStocks == null || MarketRules.ShelfEntry(world.ShopStocks, shop, definition.Id) == null) return;
            string tip = WorldSystemPreviewer.BuildShopPriceTooltip(context.Content, world.PlayerCharacter, shop, definition, world.ShopStocks, world);
            if (!string.IsNullOrEmpty(tip))
            {
                __result = PatchUtil.MergeTooltip(__result, tip);
            }
        }
        catch { }
    }

    private static void CollectButtonsByPrefix(Node root, string prefix, List<Button> results)
    {
        if (root is Button b && b.Name.ToString().StartsWith(prefix, StringComparison.Ordinal))
        {
            results.Add(b);
        }
        foreach (Node child in root.GetChildren())
        {
            CollectButtonsByPrefix(child, prefix, results);
        }
    }

    private static Control? FindByName(Node root, string name)
    {
        if (root is Control c && c.Name == name) return c;
        foreach (Node child in root.GetChildren())
        {
            Control? found = FindByName(child, name);
            if (found != null) return found;
        }
        return null;
    }
}

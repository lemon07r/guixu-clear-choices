using System;
using System.Collections.Generic;
using System.Linq;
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
    private static readonly AccessTools.FieldRef<BuildingRoomScene, string>? RoomRefineEquipRef =
        PatchUtil.SafeFieldRef<BuildingRoomScene, string>("_refineEquipment");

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

    private static readonly AccessTools.FieldRef<MedicineTrialPanel, ScreenContext>? MedContextRef =
        PatchUtil.SafeFieldRef<MedicineTrialPanel, ScreenContext>("_context");
    private static readonly AccessTools.FieldRef<MedicineTrialPanel, VBoxContainer>? MedContentsRef =
        PatchUtil.SafeFieldRef<MedicineTrialPanel, VBoxContainer>("_contents");

    private static readonly AccessTools.FieldRef<BeastAwakeningPanel, Label>? BeastChanceRef =
        PatchUtil.SafeFieldRef<BeastAwakeningPanel, Label>("_trialChance");

    private static readonly AccessTools.FieldRef<FactionPanel, VBoxContainer>? FactionOverviewRef =
        PatchUtil.SafeFieldRef<FactionPanel, VBoxContainer>("_overview");

    public static void Apply(Harmony harmony)
    {
        PatchUtil.TryPatch(harmony, AccessTools.Method(typeof(BuildingRoomScene), "BuildForgeWorkspace"),
            typeof(WorldSystemPatches), postfix: nameof(AfterBuildForge));

        PatchUtil.TryPatch(harmony, AccessTools.Method(typeof(BuildingRoomScene), "BuildRefineWorkspace"),
            typeof(WorldSystemPatches), postfix: nameof(AfterBuildRefine));

        PatchUtil.TryPatch(harmony, AccessTools.Method(typeof(BuildingRoomScene), "BuildArrayHub"),
            typeof(WorldSystemPatches), postfix: nameof(AfterBuildArrayHub));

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
    }

    private static void AfterBuildForge(BuildingRoomScene __instance, WorldSnapshot world)
    {
        if (!ModConfig.Current.Enabled || !ModConfig.Current.ShowCraftAndTradeDetails) return;
        if (RoomContextRef == null) return;
        try
        {
            Control? ws = FindByName(__instance, "RoomForgeWorkspace");
            if (ws == null) return;
            ScreenContext ctx = RoomContextRef(__instance);
            string tip = WorldSystemPreviewer.BuildForgeTooltip(ctx.Content, world.PlayerCharacter,
                Array.Empty<(string, int)>(), null, 1);
            PatchUtil.SetTooltip(ws, PreviewText.L("炼器成色概率", "Forge Odds"), tip, append: false);
        }
        catch { }
    }

    private static void AfterBuildRefine(BuildingRoomScene __instance, WorldSnapshot world)
    {
        if (!ModConfig.Current.Enabled || !ModConfig.Current.ShowCraftAndTradeDetails) return;
        if (RoomContextRef == null || RoomRefineEquipRef == null) return;
        try
        {
            Control? slotBtn = FindByName(__instance, "RoomRefineEquipment");
            if (slotBtn == null) return;
            ScreenContext ctx = RoomContextRef(__instance);
            string entryId = RoomRefineEquipRef(__instance);
            ItemStack? stack = world.PlayerCharacter?.Items.FirstOrDefault(i => i.EntryId == entryId);
            if (stack == null) return;

            var req = new GearRefineRequest(GearRefineKind.QualityUp, "", entryId, Array.Empty<(string, int)>());
            var preview = GearRefineService.Preview(world, ctx.Content, world.PlayerPersonId, req);
            string tip = WorldSystemPreviewer.BuildRefineTooltip(preview, stack);
            PatchUtil.SetTooltip(slotBtn, PreviewText.L("重炼机制", "Refine Mechanics"), tip, append: true);
        }
        catch { }
    }

    private static void AfterBuildArrayHub(BuildingRoomScene __instance, WorldSnapshot world, string site)
    {
        if (!ModConfig.Current.Enabled || !ModConfig.Current.ShowSocialAndWorldDetails) return;
        if (RoomContextRef == null) return;
        try
        {
            Control? hub = FindByName(__instance, "RoomArrayHub") ?? __instance;
            ScreenContext ctx = RoomContextRef(__instance);
            string tip = WorldSystemPreviewer.BuildArrayTooltip(ctx.Content, world.DeployedArrayList, site, world.PlayerCharacter);
            PatchUtil.SetTooltip(hub, PreviewText.L("阵法明细", "Array Mechanics"), tip, append: true);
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
        if (StoneContextRef == null) return;
        try
        {
            string tip = WorldSystemPreviewer.BuildStoneWorkshopTooltip(null);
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

    private static void AfterStoneFillPost(object sheet)
    {
        if (!ModConfig.Current.Enabled || !ModConfig.Current.ShowSocialAndWorldDetails) return;
        if (sheet is not Node sheetNode || !GodotObject.IsInstanceValid(sheetNode)) return;
        try
        {
            string tip = WorldSystemPreviewer.BuildStoneWorkshopTooltip(null);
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
        if (BeastChanceRef == null) return;
        try
        {
            Label lbl = BeastChanceRef(__instance);
            if (GodotObject.IsInstanceValid(lbl))
            {
                PatchUtil.SetTooltip(lbl, PreviewText.L("灵兽渡劫", "Beast Tribulation"),
                    WorldSystemPreviewer.BuildBeastTribulationTooltip(trial), append: false);
            }
        }
        catch { }
    }

    private static void AfterBuildGiftBag(InteractionPanel __instance)
    {
        if (!ModConfig.Current.Enabled || !ModConfig.Current.ShowSocialAndWorldDetails) return;
        try
        {
            Control? bag = FindByName(__instance, "GiftBag") ?? FindByName(__instance, "InteractionGift");
            if (bag != null)
            {
                PatchUtil.SetTooltip(bag, PreviewText.L("赠礼机制", "Gift Mechanics"),
                    WorldSystemPreviewer.BuildGiftFormulaNote(), append: true);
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
                    WorldSystemPreviewer.BuildClanAndSocialNote(), append: true);
            }
        }
        catch { }
    }

    private static void AfterShopItemDetails(ScreenContext context, WorldSnapshot world, ItemDefinition definition, ItemStack stack, bool shopGood, ref string __result)
    {
        if (!ModConfig.Current.Enabled || !ModConfig.Current.ShowCraftAndTradeDetails || !shopGood) return;
        try
        {
            string tip = WorldSystemPreviewer.BuildShopPriceTooltip(context.Content, world.PlayerCharacter, null, definition, null);
            if (!string.IsNullOrEmpty(tip))
            {
                __result = PatchUtil.MergeTooltip(__result, tip);
            }
        }
        catch { }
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

using System;
using System.Collections.Generic;
using System.Linq;
using Xgame.Application.Beasts;
using Xgame.Application.Combat;
using Xgame.Application.Effects;
using Xgame.Application.World;
using Xgame.Domain.Characters;
using Xgame.Domain.Combat;
using Xgame.Domain.Content;
using Xgame.Application.Contracts;
using Xgame.Domain.World;
using Xgame.GodotPresentation.Ui;

namespace ClearChoices;

// What the game has already decided for choices settled outside the story code. Off unless the player asks for it in F7.
// Each roll repeats the game's own stream, so the bench compares every one with what the game then does.
internal static class RealRolls
{
    public static bool On => ModConfig.Current.ShowRealRolls;

    public static string Title => PreviewText.L("真实结果", "Real Result");

    public static string Note => PreviewText.L(
        "已按真实随机数推算：现在就选便是如此；先做别的事或过些日子，结果可能改变。",
        "Uses the game's real roll: this is what you get if you choose now. Doing something else first or letting days pass can change it.");

    public static int BeastStage(WorldSnapshot world, TravelEncounter encounter, IContentCatalog content) =>
        EncounterService.PreviewTravelOpponent(world.PlayerCharacter, encounter, content, world.CurrentDate, world.WorldSeed).RealmStage;

    // Mirrors EncounterService.ResolveTravelAvoid up to the point where it starts a fight.
    public static bool Escapes(WorldSnapshot world, TravelEncounter encounter, IContentCatalog content, Combatant me, double chance)
    {
        WorldCharacter player = world.PlayerCharacter;
        Random stream = DeterministicRng.CreateStream(world.WorldSeed, "travel-encounter", player.PersonId, "avoid", (int)world.CurrentDate.TotalDays);
        BeastCombatRules.RollStage(encounter.FightingSpecies, stream);
        Combatant beast = EncounterService.PreviewTravelOpponent(player, encounter, content, world.CurrentDate, world.WorldSeed);
        return EngagementRules.Advantage(me, beast) > 0 || stream.NextDouble() < chance;
    }

    public static bool Tames(WorldSnapshot world, TravelEncounter encounter, IContentCatalog content) =>
        new BeastTamingService().TryTame(world, encounter.Species, content, world.CurrentDate).Succeeded;

    public static bool WinsContest(WorldSnapshot world, IContentCatalog content, EventTemplateDefinition template, EventOptionDefinition option, WorldCharacter? cast)
    {
        // Told apart by a marker, because both sides of a contest may carry the same effects.
        const string lost = "clear.choices.lost";
        EventOptionDefinition marked = option with { Contest = option.Contest! with { FailHint = lost } };
        return RoadEventRules.ResolveContest(world, content, template, marked, cast?.PersonId).Hint != lost;
    }

    // Null when the event leaves no container, such as when the player can't pay for it, or when it can't be tried safely.
    public static LootContainerState? Pouch(WorldSnapshot world, IContentCatalog content, EventTemplateDefinition template, EventOptionDefinition option, WorldCharacter? cast)
    {
        if (!QuietScope.Hooked) return null;
        WorldSnapshot before = RoadEventPending.Answered(world);
        option = RoadEventRules.BearHiddenCosts(option, before.PlayerCharacter, content, out _);
        WorldSnapshot after = RoadEventRules.Settle(before, content, new EffectSettlementService(content), template,
            option with { Contest = null }, cast?.PersonId, before.PlayerCharacter.LocationId).Outcome.World;
        var known = before.LootContainerList.Select(c => c.Id).ToHashSet(StringComparer.Ordinal);
        return after.LootContainerList.FirstOrDefault(c => !known.Contains(c.Id));
    }

    public static IEnumerable<(string Label, string Value)> Contents(LootContainerState bag, IContentCatalog content)
    {
        if (bag.Stones > 0) yield return (PreviewText.L("灵石", "Spirit Stones"), $"+{bag.Stones}");
        foreach (var item in bag.Items.GroupBy(i => i.ItemId, StringComparer.Ordinal))
        {
            yield return (PreviewText.ItemName(content, item.Key), $"+×{item.Sum(i => i.Quantity)}");
        }
    }
}

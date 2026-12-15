# Changelog

## v0.3.3 (game 1.0.1)

- **V1.0.1 Item Source Labels**: Added missing `ItemSourceKind` bilingual labels (`Explore`, `Monster`, `ExploreChest`, `BeastGarden`, `HomeCrafting`).
- **Live Shop Pricing & Reputation Discount**: `AfterShopItemDetails` now passes the active shop slot and `world` to `BuildShopPriceTooltip`, displaying live reputation/faction buyer discount (`LocalBuyFactor`) and real marginal shop price alongside unappraised sell notes (with null guards on `ShopStocks` and `ActionList`).
- **Discipline-Labeled Forge/Talisman/Array Headers**: `AfterBuildForge` now displays `Talisman Odds` (`制符成色概率`) or `Array Odds` (`阵法成色概率`) instead of always showing `Forge Odds`.
- **Live Pre-Battle Capture % & Lethal Pet Stakes**: `BattleFaceoff` preview now computes live capture probability via `UnitStart.Capture.ChanceAt` (showing contract type) and notes when allied Spirit Beasts face lethal stakes (`PetSparing.Knows`).
- **Beast Garden Bond & Care Tooltip**: Wired `BuildBeastGardenTooltip` into `BuildingRoomScene.BuildBeastGarden` (`BeastGardenRosterOpen` / `BeastGardenBasketOpen`), reading live `BeastGardenModel` parameters (`PetGain`, `AccompanyGain`, `MonthlyGain`, `StarvingLoss`, `CloseAt`, `FondAt`, `BasketCap`).

## v0.3.2 (game 1.0.1)

- Verified for V1.0.1 (including Rootless Sword path & Array deployer craft-tier scaling), nested keyword tooltips, Foundation 7×4 guide, and zero-mutation verification suite.

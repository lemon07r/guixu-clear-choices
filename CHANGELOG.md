# Changelog

## v0.5.2 (game 2.3.0, `bugbeta` branch)

- **Fortune offers**: when your gear already has the same affix, the offer shows its real combined value now and after the pick, such as `5% → 16%`. It used to show made-up multipliers such as `50× → 51×`. The tooltip is also titled with the Fortune's name instead of `说明`. The line no longer appears on Fortunes already held on a character sheet.
- **Gear above your realm**: item tooltips, including goods on sale, say whether you can wear it: at once because you made it yourself, after 10 days of refining its seal, only with enough Arrays skill, or not yet. Forging and tier upgrades say the same about the result when you point at the note beside the start button. The old refine tooltip on the equipment slot never appeared, and the game already shows its chance and quality details, so it is gone.
- **Gifts**: the note now gives the game's real values: base affinity by gift tier, ×3 for any finished goods (bought ones too, not only your own work), rare and wonder bonuses, and ×0.6 for each gift that raised their affinity in the last 30 days. Disliked gifts cost affinity once per delivery. The note no longer appears when giving healing pills or compensation for a grudge.
- **Wrong or outdated text removed**:
  - Spiritual roots: all five are needed only to leave Soul Formation, not from Golden Core on.
  - Innate traits: Innate Dao Body now explains its quality bonus. Longevity no longer claims a flat +10 years, and Body and Spirit traits no longer describe a training bonus they don't give.
  - Soul Formation cards: the game's own text is back, and the mod adds only the insight conditions. Notes about vanilla mistakes the game has since fixed are gone.
  - The "10 close ties" insight counts only spouses, children and disciples, including those who have died.
  - Combat moves no longer mention a five-element chain that doesn't exist.
- Tooling: these displays are checked against results played through the game's own code, and a seventh paired run compares worlds, rolls and results with and without hovering them.

## v0.5.1 (game 2.3.0, `bugbeta` branch)

- **Show Real Roll Results (new in `F7`, off by default)**: the game decides its "random" results in advance, and this option shows them before you choose:
  - **Story choices**: the exact result, such as what is inside a pouch on sale. v0.4.1 did this without saying so, and v0.5.0 removed it.
  - **Road events**: whether a skill check succeeds, and what is inside a pouch.
  - **Beast encounters**: the beast's real stage, whether you get away, and whether it accepts your contract.
  - **Samsara**: the success chance with this life's hidden luck, and what the choice will lead to.
- The tooltip marks these as the real result. Doing something else first or letting days pass can change one.
- You can switch the option while a choice is open. Hover the choice again to see the change. With it off, previews work as in v0.5.0.

## v0.5.0 (game 2.3.0, `bugbeta` branch)

- **Upcoming rolls stay hidden**: story previews could show the exact result of a roll before you chose, such as what is inside a pouch on sale. The mod now tries such a choice only under several made-up rolls, never the real one, lists the lines they all share, and notes that chance is involved. This is a sample, so a rare result can still differ from what is listed.
- **Beast encounters**: a 100% escape is claimed only if it holds for every stage the beast may have, so it no longer hints at a hidden stage.
- **Visitors at the door**: paying a debt shows your stones before and after, and refusing warns that a creditor of at least your realm may attack. Loan repayments show the thank-you gift and what happens if the visitor can't pay. Public-enemy squads show the price, how long a pause can last, and what counts as beating a squad. A ransom no longer says you pay: you receive it.
- **Faster dialogues**: an ordinary dialogue choice is worked out when you first hover its button, not while the dialogue opens.
- **No more guesses**: a choice the mod can't work out now says "Not previewed". Options you can't pick show only the game's own reason.
- **Long rows**: a long value, such as a quest's name with its goal, no longer pushes the labels out of the tooltip. It continues on the next line.
- **Move books**: shows study progress as a percentage, including progress carried over from older saves, and warns when a book on sale duplicates an unread copy you own. Events that teach a set list the moves you would learn.
- **Shop tooltip**: town price rules appear only on a town shop's own goods, no longer on barge, auction and barter goods.
- **Cleaner method books**: the trade-off line no longer repeats what the game now shows.
- One choice that can't be previewed no longer removes the tooltips of the others, and previews no longer interrupt the game's own event reporting.
- Tooling: a report that replays every tested story option under 80 other rolls, a check that rows fit the tooltip, paired runs with and without previews, a check against older game builds, and tests for errors, cancellation and re-entry.

## v0.4.1 (game 2.2.4, `bugbeta` branch)

- **Older game versions**: the mod stopped loading partway on versions without Samsara. It now loads there, without the Samsara preview. Checked against 1.1.2 game code; only the latest `bugbeta` branch is supported.
- **Older game notice**: if your game is older than the mod is made for, the main menu says so and explains how to switch to the newest branch. It disappears once the game catches up.

## v0.4.0 (game 2.2.3, `bugbeta` branch)

- **Samsara**: hover a life choice to see its base success chance and the experience gained on success or failure. Fatal options are marked. The life's hidden luck stays hidden.
- **Fortune offers**: event previews name the fortunes on offer.
- **2.2.3 rules**: gear text follows the new small per-tier growth, and breakthrough form text shows its lifespan effect again.
- Removed breakthrough rows that the game now lists itself.
- **Safer settings and hooks**: an unreadable `config.json` is kept as `config.json.bad`, and one failed hook no longer stops the others.
- Tooling: strict loader check, `tools/verify.sh`, and wider option coverage in the bench.

## v0.3.8 (game 1.1.1)

- **Discoverable Titles**: Renamed the mod to `奇遇选项效果预览、剧情选择与筑基对比｜明示抉择 / Clear Choices: Event & Quest Outcomes` (Chinese first), shortened the `F7` settings header to `明示抉择 · 选项效果预览 / Clear Choices · Outcomes`, and rewrote the Workshop intro to lead with concrete features. No gameplay changes.

## v0.3.7 (game 1.1.1)

- **v1.1.1 Compatibility**: Rebuilt against game **v1.1.1** and bumped `gameVersion` to `1.1.1`.
- **Wild vs Contracted Beasts**: `BattleFaceoff` now separates wild foes from roster (contracted) beasts the way `BeastCombatRules.ToCombatant` does, and lists the new wild-only `wildBeast*ByRealm` overrides (e.g. wild Primordial Spirit beasts: HP extra ×1.4, Might & Dao ×1.4, Phys/Spell Def 120, Status Resist 160); contracted pets keep the normal `BeastDamageByRealm` row. Uses the actor's live `CombatRealm`.
- **Tie Effect Previews**: New `RelationEstablish` / `RelationRelease` event effects show who holds which tie toward whom (`A → B: Master`, `A ↔ B` for mutual one-way ties), matching `EffectSettlementService` actor and `forward` / `reverse` / `both` direction rules.
- **Raw Beast Cores**: Consumable beast cores note their `rawBeastCorePctByTier` rate versus an equal-value pill (v1.1.1: Primordial Spirit cores now 100%, others 50%).
- **Beast Trough Pills**: Beast Garden tooltip documents v1.1.1 monthly auto-feeding (on by default, per-beast toggle, highest tier ≤ max(2, realm rank), lower-tier pills yield at their own tier's rate, capped by remaining stage cultivation).
- **Ancestral Residence Pool**: Clan note shows the residence bonus (+5 percentage points per level) on the live base spirit-pool draw and regen rates.
- **Breakthrough Form Lifespan**: `突破成色` gloss and lifespan fortune notes no longer claim form tiers raise lifespan (v1.1.1 set every tier's `lifespanPct` to 0); the gloss restores the wording automatically if content re-enables it.

## v0.3.6 (game 1.1.0)

- **Method Trade-off Previews**: Added `MethodTrade` / `PracticeTradeRules` details to cultivation method book tooltips (yield modifier, `AnyField` realm-matched virtual pool, 360-day lifespan / Mood / indelible Karma tolls, and cumulative seclusion days).
- **Exact Karma Tribulation Scaling**: Surfaced exact permille Karma lightning aggravation (`CultivationService.KarmaWeightAheadPermille` + demonic reduction) in `BuildBreakthroughPrepNotes`.
- **Live Array Falloff**: Replaced the hardcoded `-30%` realm falloff in Mountain Siege ward tooltips with live `ArrayModel.Battle.RealmFalloffPct`.

## v0.3.5 (game 1.1.0)

- **v1.1.0 Compatibility & Rebuild**: Rebuilt against game **v1.1.0** (`WorldCharacter` constructor ABI update) and bumped `gameVersion` to `1.1.0`.
- **Shared `SkillTooltip.Bind` Patching**: Switched `CombatPatches` from `MethodPanel.BindSkillTooltip` to v1.1.0's shared `SkillTooltip.Bind` (extending scaling/cost/summon/reaction details to `PartyPanel` move slots while keeping the read-only privacy guard).
- **v1.1.0 Hidden Mechanics Surfaced**:
  - Added High-Realm Demon Beast damage scaling (`CultivationModelDefinition.BeastDamageByRealm`, e.g., Golden Core+ `×1.15` Might & Dao) to `BattleFaceoff` breakdown.
  - Added Mountain Siege defender ward combat buffs (`ArrayModeDefinition.WardAllyEffects`) to `array.cave_ward` item details and local array tooltips.
  - Updated `BuildClanAndSocialNote` for v1.1.0 Sect & Clan ward tier scaling and `OrgWarDefinition.WardOffscreenEdge` (`+20%`), and added v1.1.0 Medicine Trial failed-batch odds progression to `BuildMedicineTrialTooltip`.
- **Stale Lore Correction Removed**: Removed the `learning.p_realm_lotus` puppet correction now that vanilla v1.1.0 fixed that answer directly.

## v0.3.4 (game 1.0.2)

- **v1.0.2 Pill Toxin Purge Breakdown**: Updated `BuildPillPoolTooltips` and `ToxinRuleText` (via `PillToxinRules.MonthlyDecayPartsOf`) to include `toxin_purge` from cultivation methods and gear alongside Body base decay and Spirit realm decay.
- **Responsive Modals & Reliable Dismissal (`F7` Settings & `7×4` Foundation Guide)**:
  - Upgraded `ClearChoicesPanel` and `FoundationComparePanel` to viewport-anchored modals with dimmed backdrop (click outside to close), `ScrollMode.Auto`, wrapping `HFlowContainer` tier bar on the Foundation Guide, `Escape` / `RightClickBack` closing, and auto-hide on `ScreenRouter.Navigate`.

## v0.3.3 (game 1.0.1)

- **V1.0.1 Item Source Labels**: Added missing `ItemSourceKind` bilingual labels (`Explore`, `Monster`, `ExploreChest`, `BeastGarden`, `HomeCrafting`).
- **Live Shop Pricing & Reputation Discount**: `AfterShopItemDetails` now passes the active shop slot and `world` to `BuildShopPriceTooltip`, displaying live reputation/faction buyer discount (`LocalBuyFactor`) and real marginal shop price alongside unappraised sell notes (with null guards on `ShopStocks` and `ActionList`).
- **Discipline-Labeled Forge/Talisman/Array Headers**: `AfterBuildForge` now displays `Talisman Odds` (`制符成色概率`) or `Array Odds` (`阵法成色概率`) instead of always showing `Forge Odds`.
- **Live Pre-Battle Capture % & Lethal Pet Stakes**: `BattleFaceoff` preview now computes live capture probability via `UnitStart.Capture.ChanceAt` (showing contract type) and notes when allied Spirit Beasts face lethal stakes (`PetSparing.Knows`).
- **Beast Garden Bond & Care Tooltip**: Wired `BuildBeastGardenTooltip` into `BuildingRoomScene.BuildBeastGarden` (`BeastGardenRosterOpen` / `BeastGardenBasketOpen`), reading live `BeastGardenModel` parameters (`PetGain`, `AccompanyGain`, `MonthlyGain`, `StarvingLoss`, `CloseAt`, `FondAt`, `BasketCap`).

## v0.3.2 (game 1.0.1)

- Verified for V1.0.1 (including Rootless Sword path & Array deployer craft-tier scaling), nested keyword tooltips, Foundation 7×4 guide, and zero-mutation verification suite.

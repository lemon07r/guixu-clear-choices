> **Historical.** Written for game 0.15.10 to 0.16.3 and not maintained. See `AGENTS.md`, `README.md` and `CHANGELOG.md` for the current state.

# Clear Choices (`clear.choices`) — Mechanical Transparency Roadmap

Verified against **Guixu Cultivation: Mortal Realm v0.15.10** (`Xgame.Domain.dll`, `Xgame.Application.dll`, `Xgame.dll`, `Guixu.Stage.Core.dll`, `GuixuMortalRealm.pck`). v0.3.0 re-audited every displayed rule against **v0.16.1** and replaced most hardcoded numbers (artifact gates, refine pity, scarcity, talisman recasts, beast evasion, toxin, array falloff, stone cracks, stakes) with live reads from game content; v0.3.1 updated for **v0.16.3** (live Foundation 5-class offer rule, `Deep`/`Ill` Pill Pool thresholds, puppet combat scaling, `combat_leech` array exception, `SwordGrowCards` hook, `EstateArray_*` tooltip fix); the v0.15.10 notes below are kept as history.

---

## 1. Vision & Design Principles

Clear Choices aims to be a non-cheating mechanical transparency and information accessibility mod for Guixu: wherever the vanilla UI gives incomplete, ambiguous, misleading, or untranslated mechanical information, surface the live truth directly in native UI.

- **Contextual over extra menus**: Enhance native hover tooltips (`InformationTooltipHost` / `ItemTooltip`), decision cards, and existing panels instead of adding clutter or separate encyclopedias.
- **Authoritative live data**: Compute numbers from the game's live rules (`RealmCoreRules`, `RealmShareRules`, `RealmTraitRules`, `CultivationService`, `ForgeRules`, `MarketRules`, etc.) rather than hardcoded tables.
- **Explicit epistemology**: Clearly distinguish guaranteed outcomes, conditional effects, probabilities, and estimates.
- **Explain impact, not just numbers**: Show what a stat actually governs (e.g., Mind Power unlocking Artifact Slots 2–3 and fueling Talisman recasts; Swiftness governing both Move Speed and Evasion/Escape).
- **Preserve gameplay fog by default**: Respect `ItemCodex.Recognizes`, `SpiritSense`, and narrative mystery by default; keep revealing/spoiler options strictly opt-in via the `F7` settings modal.
- **Zero mutation & graceful degradation**: Never mutate `WorldSnapshot` or RNG, suppress ledger/diagnostic callbacks during dry-runs, support EN/ZH natively, organize into independent `ModConfig` feature groups, and catch/degrade cleanly if game updates change signatures.

---

## 2. Verified Phase 1 Discrepancies & Vanilla Bugs

All items below were verified directly against `v0.15.10` assemblies and PCK data (Clear Choices surfaces accurate readouts without altering underlying gameplay):

1. **Knowledge Puppet `learning.p_realm_lotus` vs `RealmCoreRules.QiOptions`**: Puppet text states Body/Spirit mark picks cannot exceed completed Body/Spirit layers, whereas `QiOptions` in v0.15.10 allows any rooted character to pick `qi`, `body`, or `spirit` freely regardless of Body/Spirit layers (`LayersOf == 0` succeeds with `RealmStrokeRefusal.None`).
2. **Knowledge Puppet `learning.p_form_tier` / `p_breakthrough_slots` & `ItemTooltip.TermOf("突破成色")`**: Still describe the legacy treasure-count system (`minItems` 0/1/3/6) instead of the 7-group Root Score (`0–4 / 5–8 / 9–14 / 15+`).
3. **Knowledge Puppet `learning.p_realm_attr_gap` vs `statShares.trackBarShares`**: Claims Body/Spirit tracks give 1 share per realm, whereas `cultivation_model.json` gives **`1.5` shares** + **`20` Physical/Spell Defense** per realm (and Qi Refining includes Mortal's share).
4. **Knowledge Puppet `learning.p_attributes`**: Omits that Swiftness (`遁速`) also drives Combat Evasion (`defender - attacker`, capped at `60%`) and Flee nimbleness.
5. **Foundation / Realm UI Bugs (`RealmPanel`, `RealmStrokePicker`, `CultivationService.Preview`)**:
   - `RealmPanel.FormSealTip` displays unhalved `CoreClassPct` (`+5/12/22/35%`) for `hunyuan` Golden Core even though `ClassDamagePct` halves it (`2.5/6/11/17.5%`).
   - `RealmStrokePicker.UpperTip` displays unhalved ranges when `Leads` is a multi-trait Nascent Soul.
   - `FormSealTip` / `UpperTip` claim 化神 grows per stage ("化神十重逐重长满"), whereas `SoulGrowthOf` actually scales solely by `clan` stroke count (`0.5 + 0.5 * clan/10`).
   - `RealmPanel.GroupRow` collapsed hint hardcodes `+1` even on lines worth `+2/+3/+4`.
   - `CultivationService.Preview` omits 4 live chance modifiers from `BreakthroughPreview.Lines`: `CoreForm` (`±10%`), `Fortune`, `Difficulty` (`+10` to `-20%`), and `Soul` (`+0` to `+10%`).
6. **Affix Stacking & Beast Contract Threshold Bugs**:
   - `AffixStackRules.CombinedFactor` + `CombatService.Counted` double-dips `stacking="count"` affixes (summing strength *and* multiplying trigger counts), while `affix.bloodpay` (`lowerIsBetter=true, stacking="sum"`) resolves via `Min()` so duplicates do not stack.
   - `BeastTamingRules.ContractFor` checks `companionAptitude: 65` and `bargainAptitude: 40` against a `10–29` aptitude scale, making `Companion` (灵兽) and `Bargain` (凶兽) unreachable via normal aptitudes.

---

## 3. Implementation Status & Roadmap (Waves 1–5 — Implemented in v0.2.0)

| Wave | Status | Scope & Features | Usefulness | Opacity | Feasibility | Target UI / Hooks | Config Group |
|---|---|---|---|---:|---:|---|---|
| **Wave 1 (Phase 2)** | **Done (v0.2.0)** | **Foundation Platforms & Nested Keyword Tooltips**: Live platform resolution preview, remaining requirements, tie/threshold rules, 7-platform × 4-tier comparison modal (`FoundationComparePanel`), Mind Power artifact gates, plus hover previews on `[url=item:...]` / tooltip keywords (respecting `ItemCodex.Recognizes`). | High | High | Easy | `RealmStrokePicker` (`Card`, `LeadsTip`, `Rebuild`), `RealmPanel` (`BuildCore`, `FormSealTip`), `ItemLinks.Bind` | `ShowProgressionPreviews`, `ShowNestedKeywordTooltips` |
| **Wave 2** | **Done (v0.2.0)** | **Upper Realm Core, Breakthrough Prep & Lore Corrections**: Golden Core (4-class culling, fixed `hunyuan` halving), Nascent Soul (fixed multi-trait halving), Primordial Spirit (7 Insight conditions, fixed `clan` formula `0.5 + 0.5 * clan/10`), Breakthrough Prep (missing `CoreForm`/`Fortune`/`Difficulty`/`Soul` chance lines, wasted-treasure & `金丹→元婴` min-2 trap), plus Knowledge Puppet & `ItemTooltip.TermOf("突破成色")` corrections. | High | High | Easy–Med | `RealmStrokePicker`, `RealmPanel` (`BuildCore`, `GroupRow`, `FormSealTip`), `CultivationService.PreviewBreakthrough`, `CommsPanel.PuppetTopicAnswer`, `ItemTooltip.TermOf` | `ShowProgressionPreviews` |
| **Wave 3** | **Done (v0.2.0)** | **Build, Gear & Character Transparency**: Innate/Acquired Fortunes (`AffixStackRules` live stacking, `延年` flat-freeze note, craft aptitude 100 cap), Spiritual Roots (irreversible `+0.5×` demand warning on `spirit_root_grant` items, `CharacterSheet.BuildRoots` tooltip), Character Sheet (`BuildAttributes`, `BuildSpiritSense` Mind gates & Swiftness evasion), and `PillPoolPopup` / `Toxin` formulas (`200+10*body`, `8/16/day` dissolve, `16+10*spirit/mo` decay, `50%`/`100%` penalties). | High | High | Easy | `FortuneTip`, `FortuneChoiceView`, `CharacterSheet`, `ItemTooltip`, `PillPoolPopup` | `ShowBuildAndGearDetails`, `ShowProgressionPreviews` |
| **Wave 4** | **Done (v0.2.0)** | **Combat Transparency**: Pre-battle `BattleFaceoff` breakdown (stakes defeat HP, solo/boss multipliers, beast hidden evasion, Decisive stance, live capture % & 10s hold) and `MethodPanel` skill tooltip (`Might` vs `Dao` via `spell_attack`, flat/sealed no-crit/lifesteal rule, live `FocusCost` discount with 90% cap, elemental reactions). | Very High | Extreme | High | `BattleFaceoff.Build`, `MethodPanel.BindSkillTooltip` | `ShowCombatDetails` |
| **Wave 5** | **Done (v0.2.0)** | **Crafting, Economy, Social & World Systems**: Forge exact quality/waste % (`ForgeScore ± 20`), GearRefine pity (`+10%`/fail) & tier-up Wonder note; Shop `-50%` unappraised & `±30%` scarcity/repute; Auction persuasion/threat exact score (`YieldAt=2`); Gift formula (`3×` crafted, realm decay) & Organization array/rank rules; Stone Gambling Sense & `RoughCut` 30% rare-loss warning, Medicine Trial odds, Array low-energy falloff, Beast Tribulation 2-pill warning. | High | High | Easy–Med | `BuildingRoomScene`, `AuctionHall`, `StoneWorkshopPanel`, `MedicineTrialPanel`, `BeastAwakeningPanel`, `InteractionPanel`, `FactionPanel`, `ItemTooltip.DetailsOf` | `ShowCraftAndTradeDetails`, `ShowSocialAndWorldDetails` |

### Future Expansion Ideas (Post-v0.2.0)
- Live in-combat `BattleScreen` reaction-chain & cooldown overlay HUD.
- `CharacterCreationScreen` interactive root/fortune marginal impact comparison.
- `GearCompareCard` side-by-side marginal stat diff preview on equip hover.
- Additional Knowledge Puppet entries as future game patches add or revise mechanics.

---

## 4. Mod Positioning & Workshop Naming

Keep `mod/mod.json` `id: "clear.choices"` and Steam Workshop ID `3852208722` unchanged to preserve existing subscriptions and saves. Once Wave 1 (Phase 2) is verified and ready to publish, update the Workshop title/project framing to reflect the broadened scope, e.g.:
- EN: `Clear Choices — Mechanical Transparency & Outcome Previews`
- ZH: `明示抉择 — 机制透明与后果预览`
And cross-link **Smarter Auto Combat (+ Auto-Tame)** (`3850344539`) in both Workshop descriptions.

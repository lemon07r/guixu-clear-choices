# 奇遇选项效果预览、剧情选择与筑基对比｜明示抉择 / Clear Choices: Event & Quest Outcomes (latest bugbeta)

A zero-mutation Harmony code mod for **Guixu Cultivation: Mortal Realm** (*归墟行*, AppID `5264930`, only the latest `bugbeta` branch is supported, now 2.3.0) that surfaces accurate, live mechanical transparency and outcome previews directly inside the game's native hover tooltips (`TooltipLedger` / `ItemTooltip`) and screens.

---

## Features (v0.5.2)

- **Live Gear, Fortune & Gift Rules (v0.5.2):** Item, forge and tier-upgrade tooltips say whether you can wear gear above your realm (your own work at once, otherwise after refining its seal, with enough Arrays skill, or not yet). Fortune offers show the combined value with your gear before and after the pick. The gift note lists the game's real base values, bonuses and repeat penalty.
- **Show Real Roll Results (v0.5.1, off by default):** the game decides its "random" results in advance. Switch this on in `F7` to see them before choosing: rolled story results, road-event skill checks and pouches, a beast's real stage, escape and taming, and Samsara outcomes with the hidden luck. Each is the result if you choose now; doing something else first can change it.
- **2.3.0 Mechanics (v0.5.0):** Debt, loan, ransom and public-enemy choices show what the game will take or give. Move books show study progress and duplicate copies. Choices that involve a roll list only what several trial runs agree on and say that rare results may differ. Choices the mod can't work out say so.
- **2.2.3 Mechanics (v0.4.0):** Samsara choices show the base success chance and the experience for success or failure, and mark fatal options (hidden luck stays hidden unless real rolls are on). Event previews name offered fortunes. Gear tier scaling and breakthrough lifespan text follow the game's live data.
- **V1.1.1 Mechanics (v0.3.7):** Wild vs contracted beast scaling in `BattleFaceoff` (wild-only `wildBeast*ByRealm` HP/damage/defense/resist overrides), `RelationEstablish` / `RelationRelease` tie previews with both parties and direction, raw beast core rate by tier, Beast Garden trough pill auto-feeding rules, Ancestral Residence spirit-pool bonus, and removal of the stale breakthrough-form lifespan claim.
- **V1.1.0 Mechanics & Shared Skill Tooltips (v0.3.5):** Rebuilt for **V1.1.0**; patches shared `SkillTooltip.Bind` (covering both `MethodPanel` and `PartyPanel` move slots), surfaces High-Realm Demon Beast damage scaling (`BeastDamageByRealm`) and Mountain Siege defender ward buffs (`WardAllyEffects`), updates Clan/Sect ward and Medicine Trial notes, and retires the `learning.p_realm_lotus` correction fixed natively in V1.1.0.

- **V1.0.2 Pill Toxin Purge & Responsive Modals (v0.3.4):** Live Pill Pool tooltips include `toxin_purge` (`PillToxinRules.MonthlyDecayPartsOf`) alongside Body and Spirit monthly decay; `F7` Settings and the `7×4` Foundation Guide use viewport-anchored modals with click-outside / `Escape` / right-click-back dismissal.
- **Choice Outcome Previews**:
  - **Road Events (`road.*`)**: Exact Spirit Stones, items (with realm-tier scaling & pack-full warnings), vitality loss (`%` & exact HP), mood (after composure reduction), days spent, karma, lifespan, practice progress, permanent/timed effects, Qiyu clues, and relationship ripples (circle size & enmity risk).
  - **Uncertain Situations & Contests**: Respects Spirit Sense (`SeesThrough`). Merges mechanically identical branches with exact normalized `%` odds; shows exact success `%` and both success/failure outcomes for skill/trait contests.
  - **Beast Encounters (`travel_encounter`)**: Exact escape probability (`100%` if you outclass it at any stage it may have, otherwise exact capped `%`) and ambush/spoil risks.
  - **Mainline, Side-Story, Qiyu & Recollection (`MainlineDialoguePanel` / `SwordGrowCards` / `recall:*`)**: Side-effect-isolated, zero-mutation dry-run (`MainlineService.Act` / `RootlessMainlineService.Act` + `WorldSnapshot` diff) that automatically adapts to new chapters and Rootless mode, run when you first hover a dialogue button. `rl.sword.grow` cards are described directly from the trait on offer, without a dry-run.
  - **Door & Visitor Choices (`InteractionPanel`)**: Previews debt, loan, ransom, vendetta and public-enemy consequences; other visitor choices say they aren't previewed.
- **Progression & Breakthrough Transparency**:
  - **Foundation Platforms & 7×4 Guide**: Live mark-allocation projection (`RealmCoreRules.ResolvePlatform`), remaining requirements, tie/threshold rules, live artifact-slot Control Capacity gates, Foundation stat gains computed by the game's own `RealmShareRules` (including the 2-share realm entry added in 0.16.1), and an in-game 7×4 platform comparison modal (`FoundationComparePanel`) with live reachability badges.
  - **Upper Realms & Breakthrough Prep**: Golden Core (class offers, per-stage growth, accurate halved `hunyuan` bonus), Nascent Soul (accurate multi-trait halving), Primordial Spirit (7 Insight conditions), and Breakthrough Prep (live `CoreForm`, `Fortune`, `Difficulty`, and `Soul` modifiers, wasted-treasure warnings, and `金丹→元婴` min-2 trap).
- **Nested Keyword Hover Tooltips**: Hover `[url=item:...]` links inside `ItemTooltip` to display a compact secondary preview card without leaving or clicking away; respects `ItemCodex.Recognizes` discovery fog by default.
- **Lore & Knowledge Puppet Accuracy Corrections**: Clarifies outdated or inaccurate vanilla explanations in `CommsPanel.PuppetTopicAnswer` and `ItemTooltip.TermOf("突破成色")` without altering underlying gameplay.
- **Build, Gear, Roots & Pill Pool**: Live combined affix values (`AffixStackRules`), wear rules for gear above your realm (`OvertierGearRules`), `+0.5×` spiritual root cultivation demand shift, live artifact slot 2/3 Control Capacity gates, Status Resist/Swiftness evasion mechanics, untiered gear stat scaling (0.16.1), puppet core combat scaling (0.16.3), battle array `combat_leech` quality-scaling exception, and live Pill Pool / Toxin thresholds (`Deep` 50%, `Ill` 100%, Safe/Full auto cutoffs, and dissolve/decay formulas).
- **Combat, Crafting, Economy, Social & World Mechanics**:
  - Pre-battle `BattleFaceoff` stakes/multipliers/live capture % (`UnitStart.Capture.ChanceAt`)/lethal pet stakes (`PetSparing.Knows`)/puppet-scaling rules (including the 0.16.1 rule that early-Qi solo beasts get no buff and 0.16.3 puppet combat multipliers) and `MethodPanel` scaling (`Might` vs `Dao`), flat-damage non-crit/lifesteal rule, live Mana cost with discounts (`90%` cap), and puppet summon cap.
  - Discipline-labeled Forge/Talisman/Array quality & waste odds for the live tray, GearRefine pity for the selected operation & tier-up Wonder note, live Shop pricing + `LocalBuyFactor` discount & unappraised/scarcity modifiers, Auction persuasion/threat scores, Stone Gambling Sense/cut rules, Medicine Trial odds, Array energy falloff, Beast Garden bond/care rules, Beast Tribulation healing rules, and Gift/Organization formulas (plus full V1.0.1 `ItemSourceKind` labels).
- **Zero State or RNG Mutation**: Never mutates `WorldSnapshot`, never advances RNG state, and suppresses `CashLedger.Sink` and diagnostic callbacks during dry-runs.
- **Bilingual (EN / ZH) & Runtime Config (`F7`)**: Automatically follows the game's active locale. Press **F7** in-game (customizable via `hotkey` in `mod/config.json`) to toggle all 13 settings across feature groups; options that reveal hidden information (`RevealHiddenSituations`, `RevealUnknownCodexItems`, `ShowRealRolls`) default to **off**.

---

## Companion Mods

- **[自动战斗AI与隐藏宝箱常显 / Smarter Combat AI & QoL (F8)](https://steamcommunity.com/sharedfiles/filedetails/?id=3850344539)** — upgrades player-side auto-combat AI across all 14 schools and allied Spirit Beast AI, with optional Cave Auto-Petting & Pet Care, Auto-Chat, Economy Mode, Auto-Tame, and Comms Gifts while leaving enemy AI and skill numbers untouched.
- **[炼丹炼器一键配料｜炼制筹算 / Crafting Optimizer (F6 / F9)](https://steamcommunity.com/sharedfiles/filedetails/?id=3856119153)** — cost-efficient mixed-grade auto-fill, affix & regional prefix targeting, guaranteed vs. random previews, material protection, and shop/gather sourcing.

---

## Installation

1. **Steam Workshop (Recommended)**: Subscribe to [Clear Choices on Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3852208722), then enable in **Mods → Installed** and click **Apply & Restart**.
2. **From Source**:
   ```bash
   dotnet build mod/src/clear.choices.csproj -c Release
   ```
   Copy `mod/mod.json`, `mod/preview.png`, and `mod/code/clear.choices.dll` into `<GameDir>/mods/clear.choices/`.

---

## Headless Verification

`bench/` runs against the game's real `GuixuMortalRealm.pck` and assemblies to verify preview accuracy, `TooltipLedger` formatting, `ModCode.Load` compatibility, and zero state/RNG/sink mutation:

```bash
dotnet build bench/ClearChoicesBench.csproj -c Release
GAME_DIR="$HOME/.local/share/Steam/steamapps/common/GuixuMortalRealm"
"$GAME_DIR/dotnet/dotnet" --roll-forward Major bench/bin/Release/net8.0/ClearChoicesBench.dll
"$GAME_DIR/dotnet/dotnet" --roll-forward Major bench/bin/Release/net8.0/ClearChoicesBench.dll --verify-loader
"$GAME_DIR/dotnet/dotnet" --roll-forward Major bench/bin/Release/net8.0/ClearChoicesBench.dll --purity
"$GAME_DIR/dotnet/dotnet" --roll-forward Major bench/bin/Release/net8.0/ClearChoicesBench.dll --variance
"$GAME_DIR/dotnet/dotnet" --roll-forward Major bench/bin/Release/net8.0/ClearChoicesBench.dll --dump-progression
```

---

## License

MIT License — see [LICENSE](LICENSE).

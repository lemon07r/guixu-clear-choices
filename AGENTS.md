# AGENTS.md — Clear Choices (`clear.choices`)

Concise guide for coding agents working in this repository.

## Project Structure

- `mod/mod.json` — Mod manifest (`id: "clear.choices"`).
- `mod/src/clear.choices.csproj` — Targets `net8.0`, outputs `mod/code/clear.choices.dll`, references game DLLs with `<Private>false</Private>`.
- `mod/src/`:
  - `ClearChoicesMod.cs` — `[ModInitializer]` entry point, Harmony setup, `F7` hotkey (configurable via `config.json`).
  - `ModConfig.cs` — Persists `mod/config.json` (13 backwards-compatible toggles across feature groups).
  - `ClearChoicesPanel.cs` — `F7` scrollable InkSkin settings modal (`CanvasLayer` 142).
  - `PatchUtil.cs` & `LiveContext.cs` — Safe Harmony patch/field-ref helpers, tooltip merging, and live `ScreenContext` / `WorldSnapshot` lookup.
  - `PreviewText.cs` — Safe bilingual ZH/EN helpers (`DisableGodotIcalls` for headless bench) and `LedgerBuilder` (`TooltipLedger` wrapper).
  - `LedgerFit.cs` — Wraps rows too wide for the game's tooltip, which never wraps them itself. Its glyph widths and limit come from the game's font and `ItemTooltip` layout; recheck both if they change.
  - `EffectDescriber.cs` — Pure read-only interpreter for all 31 `EffectType` values (including establishing and releasing ties), `LootContainerDefinition`, and `SettlementOwner`.
  - `SettlementPreviewer.cs` — Facts for options the game settles in its own code (debts, loans, ransom, public enemy). Anything unread says "Not previewed"; never guess.
  - `Luck.cs` — Counts seed reads (`DeterministicRng.DeriveSeed`) on the previewing thread, never changing what the game gets. `Luck.Agreed` runs a choice only under fixed trial seeds, never the real one, and keeps the lines they share, with a note if it rolls, or null if it can't tell. With `ShowRealRolls` on it runs the real world instead.
  - `RealRolls.cs` — Opt-in real results for beasts, road contests and pouches. Each repeats one of the game's own streams, so `bench/RealRollVerification.cs` compares it with the game's settlement. Recheck after every game patch.
  - `QuietScope.cs` — Makes the game's global observers read as unset on the previewing thread. Wrap every dry-run in it; never assign those delegates. If `QuietScope.Hooked` is false, run nothing that could reach an observer.
  - `RoadEventPreviewer.cs` — Pure previewer for `PendingChoiceEvent` (`road.*`, `travel_encounter`, `realm_form`, door/visitor choices).
  - `MainlinePreviewer.cs` — Pure previewer for `recall:*` and guarded zero-mutation dry-run (`MainlineService.Act` / `RootlessMainlineService.Act` + `WorldSnapshot` diff).
  - `ChoiceTooltipPatches.cs` — Harmony postfixes on `EventPromptFactory.Choice`, `EventScrollPanel.Fill`, `MainlineDialoguePanel.Continue`, `InteractionPanel.ShowDoor`.
  - `ProgressionPreviewer.cs`, `FoundationComparePanel.cs` (`CanvasLayer` 141) & `ProgressionPatches.cs` — Foundation 7×4 guide, live platform reachability, Golden Core / Nascent Soul / Primordial Spirit rules, Breakthrough Prep modifiers, and Samsara option odds (hidden luck and wild outcomes only with `ShowRealRolls`).
  - `ItemPreviewBuilder.cs` & `NestedKeywordTooltip.cs` (`CanvasLayer` 150) — Non-stealing hover preview cards for `[url=item:...]` tooltip links (respects `ItemCodex.Recognizes` by default).
  - `LoreCorrectionPreviewer.cs` & `LoreCorrectionPatches.cs` — Knowledge Puppet & `ItemTooltip.TermOf` accuracy clarifications.
  - `BuildAndGearPreviewer.cs` & `BuildAndGearPatches.cs` — Fortunes, affix stacking, Spiritual Root demand shifts, Character Sheet stats/Spirit Sense, and Pill Pool / Toxin rules.
  - `CombatPreviewer.cs` & `CombatPatches.cs` — `BattleFaceoff` stakes/multipliers/capture breakdown and `MethodPanel` scaling/cost rules.
  - `WorldSystemPreviewer.cs` & `WorldSystemPatches.cs` — Forge, GearRefine, Shop, Auction, Stone Workshop, Medicine Trial, Arrays, Beast Tribulation, and Social/Faction transparency.
- `bench/` — Headless verification suite (`Program.cs`, `ProgressionDump.cs`, `WaveVerification.cs`, `UpgradeVerification.cs`; `PurityVerification.cs` plays the same seed with and without previews in separate processes; `VarianceReport.cs` lists which story options depend on luck) against real `GuixuMortalRealm.pck` + game DLLs.

## Build and verify

```bash
tools/verify.sh                                  # build, tests, loader check
tools/verify.sh ../better-auto/mod ../crafting-optimizer/mod   # and all three mods together
```

- Benches run on the game's bundled .NET 10 (`$GAME_DIR/dotnet/dotnet`). System .NET 11 breaks Harmony 2.4.2.
- Steam updates `data_Xgame_windows_x86_64/`. The Linux data folder can be several versions old, so never build against it.
- Only the latest `bugbeta` branch is supported; older branches are best effort. `GameCompat.cs` wraps the game members they lack. `OldGameNotice.cs` is the same file in all three mods and reads `gameVersion` from `mod.json`, so set that to the tested version on each release. Running better-auto's `verify.sh` with this mod's folder checks every game member it uses.
- `mod/config.json` is git-ignored but ships in the package. Keep it byte-identical to the last release; players edit that same file. `verify.sh` checks the hash.
- A control with the `ink_tooltip_bound` meta (any item slot or tile) shows the item card and never its `TooltipText`. Put extra text on another control.
- The headless checks cannot see a UI hook that binds but finds no node to attach to. After UI changes or a game patch, run `../better-auto/tools/ui-smoke/run.sh zh <mod-dir>...` (then `en`) and look at the screenshots.
- After a game patch, read `$GAME_DIR/modding/changes/`, run `verify.sh`, then fix whatever the loader check reports. A hook that binds can still be semantically wrong, so check the decompiled method too.

## Rules

- Mod ID, Workshop ID, hotkeys and opt-in defaults are fixed. Workshop titles are Chinese first.
- All player text is bilingual.
- The game rolls from `WorldSeed`, so a dry-run of the real world already contains the coming result, and even filtering it by other seeds leaks the roll. Unless the player turned on `ShowRealRolls`, never show one without `Luck.Agreed`. Cheat-like information is welcome, but off by default. It compares a sample of seeds, so never call its result certain.
- One failed hook must disable only its own feature.
- Commits carry no AI attribution. Release with `better-auto/tools/workshop-uploader` and always update the existing Workshop item.
- Never mutate `WorldSnapshot`, invoke `CashLedger.Sink`, or trigger Godot icalls without guarding for headless runs.
- Always set `button.SetMeta("tooltip_title", label)` on custom-label choice buttons so `InformationTooltipHost` does not fall back to `"说明"` or drop the tooltip.

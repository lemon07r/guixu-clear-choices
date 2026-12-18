# AGENTS.md — Clear Choices (`clear.choices`)

Concise guide for coding agents working in this repository.

## Project Structure

- `mod/mod.json` — Mod manifest (`id: "clear.choices"`).
- `mod/src/clear.choices.csproj` — Targets `net8.0`, outputs `mod/code/clear.choices.dll`, references game DLLs with `<Private>false</Private>`.
- `mod/src/`:
  - `ClearChoicesMod.cs` — `[ModInitializer]` entry point, Harmony setup, `F7` hotkey (configurable via `config.json`).
  - `ModConfig.cs` — Persists `mod/config.json` (11 backwards-compatible toggles across feature groups).
  - `ClearChoicesPanel.cs` — `F7` scrollable InkSkin settings modal (`CanvasLayer` 142).
  - `PatchUtil.cs` & `LiveContext.cs` — Safe Harmony patch/field-ref helpers, tooltip merging, and live `ScreenContext` / `WorldSnapshot` lookup.
  - `PreviewText.cs` — Safe bilingual ZH/EN helpers (`DisableGodotIcalls` for headless bench) and `LedgerBuilder` (`TooltipLedger` wrapper).
  - `EffectDescriber.cs` — Pure read-only interpreter for all 31 `EffectType` values (including establishing and releasing ties), `LootContainerDefinition`, and `SettlementOwner`.
  - `RoadEventPreviewer.cs` — Pure previewer for `PendingChoiceEvent` (`road.*`, `travel_encounter`, `realm_form`, door/visitor choices).
  - `MainlinePreviewer.cs` — Pure previewer for `recall:*` and guarded zero-mutation dry-run (`MainlineService.Act` / `RootlessMainlineService.Act` + `WorldSnapshot` diff).
  - `ChoiceTooltipPatches.cs` — Harmony postfixes on `EventPromptFactory.Choice`, `EventScrollPanel.Fill`, `MainlineDialoguePanel.Continue`, `InteractionPanel.ShowDoor`.
  - `ProgressionPreviewer.cs`, `FoundationComparePanel.cs` (`CanvasLayer` 141) & `ProgressionPatches.cs` — Foundation 7×4 guide, live platform reachability, Golden Core / Nascent Soul / Primordial Spirit rules, and Breakthrough Prep modifiers.
  - `ItemPreviewBuilder.cs` & `NestedKeywordTooltip.cs` (`CanvasLayer` 150) — Non-stealing hover preview cards for `[url=item:...]` tooltip links (respects `ItemCodex.Recognizes` by default).
  - `LoreCorrectionPreviewer.cs` & `LoreCorrectionPatches.cs` — Knowledge Puppet & `ItemTooltip.TermOf` accuracy clarifications.
  - `BuildAndGearPreviewer.cs` & `BuildAndGearPatches.cs` — Fortunes, affix stacking, Spiritual Root demand shifts, Character Sheet stats/Spirit Sense, and Pill Pool / Toxin rules.
  - `CombatPreviewer.cs` & `CombatPatches.cs` — `BattleFaceoff` stakes/multipliers/capture breakdown and `MethodPanel` scaling/cost rules.
  - `WorldSystemPreviewer.cs` & `WorldSystemPatches.cs` — Forge, GearRefine, Shop, Auction, Stone Workshop, Medicine Trial, Arrays, Beast Tribulation, and Social/Faction transparency.
- `bench/` — Headless verification suite (`Program.cs`, `ProgressionDump.cs`, `WaveVerification.cs`) against real `GuixuMortalRealm.pck` + game DLLs.

## Build & Verify

```bash
dotnet build mod/src/clear.choices.csproj -c Release
dotnet build bench/ClearChoicesBench.csproj -c Release
GAME_DIR="$HOME/.local/share/Steam/steamapps/common/GuixuMortalRealm"
"$GAME_DIR/dotnet/dotnet" --roll-forward Major bench/bin/Release/net8.0/ClearChoicesBench.dll
"$GAME_DIR/dotnet/dotnet" --roll-forward Major bench/bin/Release/net8.0/ClearChoicesBench.dll --verify-loader
```

- Always use `$GAME_DIR/dotnet/dotnet --roll-forward Major` when running `bench` (Harmony 2.4.2 does not support .NET 11).
- Never mutate `WorldSnapshot`, invoke `CashLedger.Sink`, or trigger Godot icalls without guarding for headless runs.
- Always set `button.SetMeta("tooltip_title", label)` on custom-label choice buttons so `InformationTooltipHost` does not fall back to `"说明"` or drop the tooltip.

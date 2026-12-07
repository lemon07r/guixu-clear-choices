# AGENTS.md — Clear Choices (`clear.choices`)

Concise guide for coding agents working in this repository.

## Project Structure

- `mod/mod.json` — Mod manifest (`id: "clear.choices"`).
- `mod/src/clear.choices.csproj` — Targets `net8.0`, outputs `mod/code/clear.choices.dll`, references game DLLs with `<Private>false</Private>`.
- `mod/src/`:
  - `ClearChoicesMod.cs` — `[ModInitializer]` entry point, Harmony setup, `F7` hotkey (configurable via `config.json`).
  - `ModConfig.cs` — Persists `mod/config.json`.
  - `ClearChoicesPanel.cs` — `F7` InkSkin settings modal (`CanvasLayer` 142).
  - `PreviewText.cs` — Safe bilingual ZH/EN helpers (`DisableGodotIcalls` for headless bench) and `LedgerBuilder` (`TooltipLedger` wrapper).
  - `EffectDescriber.cs` — Pure read-only interpreter for all 29 `EffectType` values, `LootContainerDefinition`, and `SettlementOwner`.
  - `RoadEventPreviewer.cs` — Pure previewer for `PendingChoiceEvent` (`road.*`, `travel_encounter`, `realm_form`, door/visitor choices).
  - `MainlinePreviewer.cs` — Pure previewer for `recall:*` and guarded zero-mutation dry-run (`MainlineService.Act` / `RootlessMainlineService.Act` + `WorldSnapshot` diff).
  - `ChoiceTooltipPatches.cs` — Harmony postfixes on `EventPromptFactory.Choice`, `EventScrollPanel.Fill`, `MainlineDialoguePanel.Continue`, `InteractionPanel.ShowDoor`.
- `bench/` — Headless verification suite against real `GuixuMortalRealm.pck` + game DLLs.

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

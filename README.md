# Clear Choices / 明示抉择 — Guixu: Mortal Realm (0.15.10)

A lightweight, zero-mutation Harmony code mod for **Guixu Cultivation: Mortal Realm** (*归墟行*, AppID `5264930`, targeting `0.15.10`) that dynamically previews the actual mechanical consequences of event, encounter, visitor, and dialogue choices inside the game's native hover tooltips (`TooltipLedger` / `ItemTooltip`).

---

## Features

- **Native Tooltip Integration**: Renders color-coded gains, losses, and notes directly inside the game's built-in `ItemTooltip` ledger when hovering over choice buttons.
- **Broad Coverage**:
  - **Road Events (`road.*`)**: Exact Spirit Stones, items (with realm-tier scaling & pack-full warnings), vitality loss (both `%` and exact HP), mood (after composure reduction), days spent, karma, lifespan, practice progress, permanent/timed effects, Qiyu clues, and relationship ripples (including circle size & enmity risk).
  - **Uncertain Situations & Contests**: Respects Spirit Sense (`SeesThrough`). When a situation is not yet seen through, merges mechanically identical branches and displays exact normalized `%` odds; for skill/trait contests (`bluff`, `face`, `persuade`, `grab`, etc.), shows exact success `%` and both success and failure outcomes.
  - **Beast Encounters (`travel_encounter`)**: Displays exact escape probability (`100%` if outmatched, otherwise exact capped `%`) and ambush/spoil details.
  - **Mainline, Side-Story, Qiyu & Recollection (`MainlineDialoguePanel` / `recall:*`)**: Uses a side-effect-isolated, zero-mutation dry-run (`MainlineService.Act` / `RootlessMainlineService.Act` + `WorldSnapshot` diff) so new chapters and future updates work automatically without hardcoded descriptions.
  - **Door & Visitor Choices (`InteractionPanel`)**: Previews visitor, debt, loan, vendetta, and seclusion choice consequences.
- **Zero State or RNG Mutation**: Never mutates `WorldSnapshot`, never advances RNG state, and suppresses `CashLedger.Sink` and diagnostic hooks during dry-runs.
- **Bilingual (EN / ZH)**: Automatically follows the game's active locale.
- **Runtime Config (`F7`)**: Toggle `Enabled`, `ShowRoadAndEncounters`, `ShowMainlineDialogues`, `ShowHiddenDetails`, and `RevealHiddenSituations` in-game; persisted to `mod/config.json` (customize `hotkey` there if desired, e.g. `"F7"`, `"Shift+F9"`, `"Ctrl+Shift+C"`).

---

## Installation

1. **Steam Workshop (Recommended)**: Subscribe to [Clear Choices on Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3852208722), then enable in **Mods → Installed** and click **Apply & Restart**.
2. **From Source**:
   ```bash
   dotnet build mod/src/clear.choices.csproj -c Release
   ```
   Copy `mod/` into `<GameDir>/mods/clear.choices/` (or pack a `.zip` and install from file).

---

## Headless Verification

`bench/` runs against the game's real `GuixuMortalRealm.pck` and assemblies to verify preview accuracy, `TooltipLedger` formatting, `ModCode.Load` compatibility, and zero state/RNG/sink mutation:

```bash
dotnet build bench/ClearChoicesBench.csproj -c Release
GAME_DIR="$HOME/.local/share/Steam/steamapps/common/GuixuMortalRealm"
"$GAME_DIR/dotnet/dotnet" --roll-forward Major bench/bin/Release/net8.0/ClearChoicesBench.dll
"$GAME_DIR/dotnet/dotnet" --roll-forward Major bench/bin/Release/net8.0/ClearChoicesBench.dll --verify-loader
```

---

## License

MIT License — see [LICENSE](LICENSE).

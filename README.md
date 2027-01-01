# Custom Balance: Revert Collection

[简体中文](README.zh-CN.md) | English

A single, configurable **Slay the Spire 2** mod that merges eight independent "revert" mods into one. It patches vanilla cards and relics **in place**, runs either **standalone** or as a **seamless companion patch** to [Custom Card Balance](https://steamcommunity.com/sharedfiles/filedetails/?id=3748762011), and lets you toggle every revert individually with immediate effect — no restart required.

- Game: Slay the Spire 2 (`>= 0.115.0`)
- Target framework: .NET 10 / Harmony
- Mod ID: `CustomBalance`
- No PCK / no new card IDs / no hard framework dependency

---

## Included reverts

| # | Card / Relic | Reverted behavior | Toggle key |
|---|---|---|---|
| 1 | Beautiful Bracelet (华美手镯) | Choose 4 cards to enchant with Swift 2 (vanilla: 4 random cards) | `RevertBeautifulBracelet` |
| 2 | Signet Ring (图章戒指) | Gain 999 Gold on pickup (vanilla: 888) | `RevertSignetRing` |
| 3 | Regalite (君王矿石) | Gain 2 Block whenever you create a card (vanilla: first card each turn for 4 Block) | `RevertRegalite` |
| 4 | Brilliant Scarf (艳丽围巾) | 5th card played from hand each turn is free (vanilla: 6th) | `RevertBrilliantScarf` |
| 5 | Meat Cleaver / Cook (切肉刀·烹饪) | Remove 2 cards and gain 9 Max HP (vanilla: 5) | `RevertMeatCleaver` |
| 6 | Null (空值) | Apply 2 Weak, upgraded 3 Weak (vanilla: 1 / 2) | `RevertNull` |
| 7 | Synchronize (同步) | Selectable historical callback version (see below) | `RevertSynchronize` |
| 8 | Wah Symphony (哇 交响乐) | Damage counts Wah / Cho / Ki cards again | `RevertWahSymphony` |
| 9 | Repeat Shot (重复射击) | 15 damage, upgraded 20 (vanilla: 13 / 16) | `RevertRepeatShot` |
| 10 | Melodic Shot (旋律射击) | Upgrade: +1 damage (12 → 13) and 0 cost (vanilla: 14 damage / 1 cost) | `RevertMelodicShot` |

`SynchronizeCallbackVersion` (only used when `RevertSynchronize` is on):

- `V0_110` (default) — 2 (3 upgraded) Focus per unique Orb, no Exhaust
- `V0_104` — 2 Focus per unique Orb, Exhaust; upgrade removes Exhaust
- `Vanilla` — 1 (2 upgraded) Focus per unique Orb, no Exhaust

All ten toggles default to **on**, matching the behavior of subscribing to all eight upstream mods.

---

## Seamless Custom Card Balance integration

At startup the mod checks whether `CustomCardBalance` is loaded:

- **Companion mode (Custom Card Balance present):** adds a third **「回调选项」 (Revert Options)** tab inside CCB's shared **「平衡调整」** panel, using the same colors, fonts, layout and workflow. Clicking **「取消」** or **「保存并退出」** closes the shared panel and returns to the main menu. No extra config window to hunt for.
- **Standalone mode (CCB absent):** the identical settings panel is opened from the main-menu **「回调选项」** button or the Settings screen row.
- This mod **does not register any keyboard shortcuts**; vanilla F2 (Feedback) and Custom Card Balance's F1/F3 shortcuts remain untouched.

When a multiplayer run is in progress, editing is locked with a visible notice, because `affects_gameplay` is `true`.

### Settings file

```
%AppData%/SlayTheSpire2/mod_configs/CustomBalance.cfg
```

Stored as a BaseLib-compatible `Dictionary<string, string>` JSON object so the in-game UI and manual edits share the same file (refreshed at most every 250 ms). On first launch, switches and the `CallbackVersion` from legacy `FoolRevert.cfg` / `SynchronizeRevert.cfg` are imported automatically.

---

## Why in-place patches?

Every revert modifies the existing vanilla `CardModel` / `RelicModel` via Harmony, dynamic variables, and keyword sources. No duplicate cards are added and no vanilla content is disabled, so saves, compendium, statistics and achievement tracking stay intact. Reverted text in all **17 game languages** is embedded in `src/Descriptions.g.cs` and applied by a toggle-aware `LocTable.GetRawText` postfix patch (never skipping other mods' prefixes); turning a switch off instantly restores vanilla text without needing a localization PCK.

---

## Install

1. Subscribe on the Steam Workshop: <https://steamcommunity.com/sharedfiles/filedetails/?id=3867090335>, **or**
2. Build from source (below) and copy `CustomBalance.dll` + `CustomBalance.json` into:
   ```
   <Slay the Spire 2>/mods/CustomBalance/
   ```

It works both with and without Custom Card Balance; no required Workshop dependency is declared. Harmony patch chains and in-place dynamic variables are preserved so relic stat/tracking mods (StatTheRelics, RelicLedger, RelicTracker, RelicCues, RandomForeseer) observe the reverted values without losing their own hooks.

---

## Build from source

`build.py` compiles with Roslyn against the game's own assemblies (`sts2.dll`, `0Harmony.dll`, `GodotSharp.dll`) and .NET 10 reference assemblies, downloading the toolchain automatically on first run.

```bash
# Set STS2_GAME_DIR if your game is installed elsewhere
python build.py --no-install                 # compile only
python build.py                              # compile + install into mods/CustomBalance
python build.py --stage-workshop             # also refresh workshop/content/
```

To regenerate the 17-language description table from upstream:

```bash
python tools/generate_descriptions.py --repos-dir <dir-with-8-upstream-repos>
```

### Static verification

`work/run_verify.py` (development helper, not shipped in the Workshop item) checks every Harmony target type/method/field and patch parameter signature against the real game DLL and the installed `CustomCardBalance.dll`.

---

## Upstream sync

The eight upstream repositories are the source of truth for balance constants and localized descriptions:

- [beautiful-bracelet-revert](https://github.com/tylvn/beautiful-bracelet-revert)
- [signet-ring-revert](https://github.com/tylvn/signet-ring-revert)
- [regalite-revert](https://github.com/tylvn/regalite-revert)
- [brilliant-scarf-revert](https://github.com/tylvn/brilliant-scarf-revert)
- [meat-cleaver-revert](https://github.com/tylvn/meat-cleaver-revert)
- [null-revert](https://github.com/tylvn/null-revert)
- [synchronize-revert](https://github.com/tylvn/synchronize-revert)
- [fool-revert](https://github.com/tylvn/fool-revert)

`tools/upstream.json` maps each upstream constant / description source to its counterpart in this repository. `tools/sync_upstream.py` resolves the latest upstream commit SHAs, clones or reads the upstream sources, extracts the mapped values, regenerates `src/Descriptions.g.cs`, applies safe numeric constant updates, and writes `.upstream-state.json` plus a drift report. In GitHub Actions (`.github/workflows/sync-upstream.yml`) this runs daily and opens a pull request whenever an upstream change is detected; `.github/workflows/validate.yml` verifies manifest consistency on every push and PR.

Run locally:

```bash
python tools/sync_upstream.py --check    # report drift, exit 1 if out of sync
python tools/sync_upstream.py --apply    # update constants, descriptions and state file
```

---

## Repository layout

```
CustomBalance.json                  # game mod manifest
build.py                            # Roslyn build / install / workshop staging
src/
  ModEntry.cs                       # mod initializer + installation
  Config.cs                         # unified config + optional BaseLib bridge
  RevertIds.cs                      # toggle keys, UI metadata, Synchronize versions
  Descriptions.g.cs                 # auto-generated 17-language reverted text
  LocalizationGuard.cs              # toggle-aware LocTable.GetRawText patch
  MelodyTokenBridge.cs              # Fool Melody Replacer localization compatibility
  Reverts/                          # 8 upstream revert implementations
  UI/                               # shared panel, CCB tab bridge, standalone bridge
tools/
  generate_descriptions.py          # description table generator
  sync_upstream.py                  # upstream drift detection & sync
  upstream.json                     # upstream → local mapping manifest
.github/workflows/                  # upstream sync + validation
workshop/                           # Steam Workshop uploader workspace
```

---

## Credits & license

Merged from the eight `tylvn/*-revert` repositories listed above. Custom Card Balance integration is based on the publicly distributed `CustomCardBalance.dll` API surface. Released for personal / community use; upstream authors retain credit for their respective reverts.

# Re-Fenced

A Fence rework for SPT 4.1. Fence becomes a junk dealer worth checking: every player has their own stock, what he sells and how good your player Scav is both scale with your Fence rep, and rep is earned mostly by playing Scav raids.

The full spec, with the reasoning behind each number, is in [docs/design.md](docs/design.md).

## What it changes

**Fence's stock**
- **Your own stock.** Each player has a separate stock, saved between server restarts. In Fika, players no longer see each other's purchases or sales.
- **Size and restocks by rep:**

  | Rep | −7 | 0 | 6 | 15 |
  |---|---|---|---|---|
  | Offers | 25 | 50 | 100 | 150 |
  | Restock every | 15 min | 10 min | 5 min | 3 min |

  Each restock replaces 20% of the offers and refills anything bought out. If you've been away, up to 10 missed restocks are caught up when you next open Fence.
- **Tiers.** Items are ranked Common, Uncommon, Rare, Epic or Legendary by value (ammo by penetration). Higher rep shifts the odds toward the rarer tiers.
- **Condition.** Weapons and armour come worn, with parts and plates missing; better rep means better condition. Legendary items are always complete and in full condition.
- **Extras.** Some offers are found in raid (priced 20% higher), some are deals at 10–35% off (rarely 50–60%), and some weapons and armour carry a free repair-style enhancement.
- **Items you sell to Fence** join your own stock, without found-in-raid status.

**Rep**
- **Earning it:** surviving a Scav raid +0.01, each PMC killed as a Scav +0.01, the vanilla gains for helping Scavs and bosses, car and co-op extracts (less each time you reuse an extract), and "Sell all" after a Scav raid (+0.01 to +0.05 depending on what Fence pays).
- **Limits:** gains are capped at +0.15 per raid. Above rep 6 they shrink: ×0.5 at 10 and ×0.25 at 15. Penalties are never capped.
- **Levels 7–15.** Fence's levels now go up to 15. Exits offered, buy-back prices, Scav Case time, extract prices, BTR space and the Scav cooldown keep improving past 6.
- **Kill penalties from level 6 up.** An unprovoked Scav kill costs the normal penalty plus everything above your current whole level; killing a friendly boss drops you just below it. Vanilla does this only at the top level.

**Player Scav**
- **Gear scales with rep.** Below 0 your Scav is worse than an AI Scav and at 0 it matches one. Above 0 it gets more armour, helmets, backpacks, attachments, meds, grenades and loot, with better items, and draws more and more from PMC gear (25% at rep 6, 50% at 15).
- **Bonus items** above rep 0: a rising chance of a Labs access card, a red flare and the rusted bloody key.
- **Labs** opens to Scavs from rep 4, with no keycard.
- **Reroll.** A "Reroll Scav" button on the PMC / Scav choice screen gives you a new Scav. It costs 50,000 RUB at rep 0, 25,000 at 6 and 10,000 at 15, doubling for each further reroll before your next Scav raid. The first click shows the price and a second click confirms. There's a 10-minute wait between rerolls, and the Scav cooldown is unaffected.

**Seeing your rep**
- **In raid:** a short message each time your rep changes, with the running total for the raid.
- **After the raid:** the Fence section of the Statistics page shows what Re-Fenced actually applied.
- **"Sell all":** a message shows the rep the sale earned.
- **Milestones:** Fence messages you the first time you reach a level that unlocks something, and the first time you drop below one.

## Milestones

| Level | What changes |
|---|---|
| −7 to −6 | AI Scavs shoot you on sight and the BTR refuses service (vanilla). Reaching −5 ends this. |
| 0 | Your player Scav matches an AI Scav. Below 0 it's worse. |
| 4 | Scav runs into the Labs, no keycard needed. |
| 6 | Friendly bosses and Scav backup (vanilla). Kill penalties now drop you to your level's floor. |

Above 6 everything keeps improving, but nothing new switches on.

## Install

Extract the release zip into your SPT folder (the one with `EscapeFromTarkov.exe` and `SPT_Runtime`). It has two parts:

| Part | Goes to | Who needs it |
|---|---|---|
| Server | `SPT_Runtime\user\mods\ThePi1-ReFenced\` | the server |
| Client | `BepInEx\plugins\ReFenced\` | every player, including Fika clients and the headless |

The server part works on its own, but without the client part there's no reroll button, no rep messages, no corrected Statistics page, and kill penalties above level 6 stay vanilla.

**Existing profiles:** the first time Re-Fenced sees a profile, every milestone at or below its current rep counts as already reached, so you aren't sent old news.

## Settings

The server writes `SPT_Runtime\user\mods\ThePi1-ReFenced\config\config.json` with every default on first start. Edit it with the server stopped. Properties you remove go back to their defaults.

- Each curve is a list of rep → value points, linear in between and flat past the ends.
- `Debug: true` logs sample stocks and Scav templates at several rep values on startup, plus each player's rep changes.

Each player's stock, milestone flags and reroll state are saved in `SPT_Runtime\user\mods\ThePi1-ReFenced\data\<profile id>.json`. Deleting a player's file resets them: a fresh stock, and milestones marked again from their current rep.

## Build

Requires the .NET 10 SDK. The client part builds against your SPT install's own game files, so point the script at your SPT folder (the one with `EscapeFromTarkov.exe`). Build with the game closed:

```powershell
./build.ps1 -SptDir "D:\SPT"
```

This builds both parts in Release and packs `ReleaseZip/ThePi1-ReFenced-<version>-SPT-<SPT version>.zip`. The zip mirrors an SPT folder, so it merges straight into one:

```
BepInEx/plugins/ReFenced/ReFenced.Client.dll
SPT_Runtime/user/mods/ThePi1-ReFenced/ReFenced.dll
```

- **`SPT_DIR`:** set this environment variable instead of passing `-SptDir` each time.
- **`-ServerOnly`:** skips the client part and packs a `-server-only` zip.
- **Versions:** the script refuses to pack if the version in `ReFenced.csproj`, `ModMetadata.cs`, `ReFenced.Client.csproj` and `Plugin.cs` differ. Bump all four together.

**New SPT versions:** the server refuses mods built against another `Server.Core`, and the client refuses plugins built against other `spt-*.dll` files. For each SPT release, bump the four `SPTushonka.*` package versions in `ReFenced.csproj` and `SptVersion` in `ModMetadata.cs`, then rebuild against the new install.

## How it works

| Folder | Role |
|---|---|
| `ReFenced/Core` | Config, the per-player save file, item ranking into tiers |
| `ReFenced/Stock` | Rolling offers (tier, condition, parts, price) and each player's stock and restocks |
| `ReFenced/Rep` | Rep rules at raid end and on "Sell all", Fence levels 7–15, milestone messages |
| `ReFenced/Scav` | Scav gear by rep, bonus items, Labs, reroll |
| `ReFenced/Patches` | Harmony patches that route vanilla `FenceService` calls to the player's own stock and hook the rep and Scav code |
| `ReFenced/Routes.cs` | The reroll inventory action, and the routes the client part reads |
| `ReFenced.Client` | The BepInEx plugin: rep messages, Statistics page, "Sell all" message, kill penalties, reroll button |

**Not covered:**
- **Fence on the flea** stays off (vanilla default). The flea code reads Fence's stock without a player.
- **Mods that call `FenceService.PerformPartialRefresh()`** directly won't reach players' stock. Vanilla doesn't call it.

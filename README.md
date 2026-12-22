# Re-Fenced

A Fence rework for SPT 4.1.6.

Every player gets their own Fence stock, and what he sells gets better as your Fence rep goes up. Rep also decides how good your player Scav is. You earn it mostly by playing Scav raids.

All the details and numbers are in [docs/design.md](docs/design.md).

## Features

### Fence's stock

- Each player has their own stock, and it's kept when the server restarts. In Fika you won't see other players' purchases or sales.
- Higher rep means a bigger stock that restocks faster: 50 offers every 10 minutes at rep 0, up to 150 offers every 3 minutes at rep 15.
- Items come in five tiers, Common to Legendary. Higher rep makes the better tiers more likely.
- Guns and armour come worn and missing parts, less so at higher rep.
- Some offers are found in raid, some are on sale, and some guns and armour come with a repair buff.
- Items you sell to Fence show up in your stock.

### Rep

- You earn rep by surviving Scav raids, killing PMCs as a Scav, helping Scavs and bosses, car and co-op extracts, and "Sell all" after a Scav raid.
- You can gain at most +0.15 per raid, and gains get smaller above rep 6.
- Fence's levels go up to 15. Exits, extract prices, the Scav cooldown, Scav Case time and what Fence pays you keep improving past level 6.
- From level 6 up, killing a Scav or a friendly boss without being attacked first costs the normal penalty plus everything above your current whole level. In vanilla this only happens at the top level.

### Player Scav

- Below rep 0 your Scav is worse than an AI Scav, and at 0 it's about the same. Above 0 it gets better gear, more meds, grenades and loot, and some PMC gear.
- At higher rep your Scav can spawn with a Labs keycard, a red flare or the rusted bloody key.
- From rep 4 your Scav can go into Labs.
- The "Reroll Scav" button, on the screen where you pick PMC or Scav, gets you a new Scav for roubles. Click it twice to confirm. It costs 50,000 at rep 0, 25,000 at rep 6 and 10,000 at rep 15. The price doubles each time you reroll before your next Scav raid, and you can only reroll once every 10 minutes. Rerolling doesn't change the Scav cooldown.

### Seeing your rep

- In raid, a message pops up whenever your rep changes.
- After the raid, the Statistics page shows the rep you really got, after the cap. If you used "Sell all" before reaching that page, the sale is on it too.
- Fence messages you the first time you reach each level, and the first time you drop below one.

## Milestones

| Level | What happens |
|---|---|
| -7 and -6 | AI Scavs shoot you on sight and the BTR driver won't serve you (as in vanilla) |
| 0 | Your Scav is as good as an AI Scav |
| 4 | Your Scav can go into Labs |
| 6 | Bosses won't shoot you and Scavs back you up (as in vanilla). The harsher kill penalties start. |

## Install

Unzip the release into your SPT folder (the one with `EscapeFromTarkov.exe`). It adds two folders:

- `SPT_Runtime\user\mods\ThePi1-ReFenced\` for the server
- `BepInEx\plugins\ReFenced\` for the game

Every player needs the `BepInEx` part, including Fika clients and the headless. Without it there's no reroll button, no rep messages and no Statistics fix, and the level 6+ kill penalties work like vanilla.

## Config

The server creates `SPT_Runtime\user\mods\ThePi1-ReFenced\config\config.json` the first time it starts. Edit it while the server is off. Set `"Debug": true` to log more.

Each player's stock, milestones and rerolls are saved in the `data` folder next to it, one file per profile. Delete a player's file to give them a fresh stock.

## Building

You need the .NET 10 SDK and an SPT 4.1.6 install to build against. Close the game, then run:

```powershell
./build.ps1 -SptDir "D:\SPT"
```

The zip goes in `ReleaseZip`. You can set `SPT_DIR` instead of passing `-SptDir`, or add `-ServerOnly` to skip the game part.

The version number is in `ReFenced.csproj`, `ModMetadata.cs`, `ReFenced.Client.csproj` and `Plugin.cs`. The build stops if they don't match.

For a new SPT version, update the `SPTushonka.*` package versions in `ReFenced.csproj` and `SptVersion` in `ModMetadata.cs`, then build against the new install.

## Known limits

- Fence's offers on the flea market aren't supported. They're off by default.
- Mods that call `FenceService.PerformPartialRefresh()` won't change players' stocks.

# Re-Fenced

A Fence rework for SPT 4.1. So far it does one thing: **each player gets their own Fence stock** instead of the single stock the whole server shares. This matters in Fika co-op, or with several profiles on one server.

Server-only. Nothing is installed on Fika clients or the headless, and nothing goes in `fika.jsonc`.

## How it works

Vanilla SPT keeps Fence's stock in one singleton, `FenceService`. Re-Fenced leaves that class alone and gives each player a separate `FenceService` instance, so all of Fence's own stock-generation code runs unchanged.

| File | Role |
|---|---|
| `ReFenced/PlayerFenceRegistry.cs` | Holds one `FenceService` per session ID, creates it on first use and locks it per player |
| `ReFenced/FencePlayerContext.cs` | Remembers which player the current request is for (`AsyncLocal`) |
| `ReFenced/Patches/PlayerContextPatches.cs` | Sets that player on the request entry points: `TradeHelper.BuyItem`, `TradeHelper.SellItem`, `TraderAssortHelper.GetAssort`, `InventoryController.GetExaminedItemTpl` |
| `ReFenced/Patches/FenceServicePatches.cs` | Forwards the stock methods called on the shared `FenceService` to the player's own instance |
| `ReFenced/ReFencedLoader.cs` | Enables the patches at `Preload` |

**Restocks:** the shared instance stays as the clock. When the vanilla timer regenerates it, every player's stock is marked stale and regenerated the next time that player uses Fence. Everyone restocks at the same moment, which matches the countdown the client shows. Players who never open Fence cost nothing.

**Unchanged from vanilla:** Fence standing, the discount tab at standing 6, prices and stock size. They're still read from each profile and from `trader.json`.

## Behaviour to decide on

- **Items sold to Fence** go into the seller's stock only. In vanilla, everyone saw them. See `AddItemsToFenceAssortPatch`.
- **Restarts:** stock lives in memory and is re-rolled at every server start, as in vanilla.
- **Fence on the flea** is off by default (`ragfair.json`). The flea code reads Fence's stock without a player, so it would see the unused shared stock. This needs work if the rework lists Fence on the flea.
- A mod that calls `FenceService.PerformPartialRefresh()` on the shared instance won't reach players' stock. Vanilla 4.1.6 doesn't call it.

## Build

Requires the .NET 10 SDK.

```powershell
dotnet build ReFenced/ReFenced.csproj -c Release
```

This produces `ReFenced/ReleaseZip/ThePi1-ReFenced-<version>.zip`. Extract it into the folder that contains `SPT_Runtime`.

The 4.1 server refuses mods built against another `Server.Core` version. For each SPT release, bump the four `SPTushonka.*` package versions in `ReFenced.csproj` and `SptVersion` in `ModMetadata.cs`, then rebuild.

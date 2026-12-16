using System.Reflection;
using HarmonyLib;
using SPTarkov.DI.Annotations;
using SPTarkov.Reflection.Patching;
using SPTarkov.Server.Core.Controllers;
using SPTarkov.Server.Core.Helpers.Commerce;
using SPTarkov.Server.Core.Helpers.Traders;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Trade;
using SPTarkov.Server.Core.Models.Enums;
using ReFenced.Stock;

namespace ReFenced.Patches;

// These patches record which player a request belongs to, for the Fence patches in FenceServicePatches.cs.
// Each one wraps a method that receives the session ID and leads to a FenceService call that doesn't.
// Harmony only finds patch methods declared on the patch class itself, so each class repeats the same pair.

/// <summary>Buying from Fence: reads the stock, then removes the bought offer. A FIR offer arrives FIR (Q22).</summary>
[Injectable]
public class TradeHelperBuyItemPatch : AbstractPatch
{
    protected override MethodBase? GetTargetMethod()
    {
        return AccessTools.Method(typeof(TradeHelper), nameof(TradeHelper.BuyItem));
    }

    [PatchPrefix]
    public static void Prefix(MongoId sessionId, ProcessBuyTradeRequestData buyRequestData, ref bool foundInRaid, out MongoId? __state)
    {
        __state = FencePlayerContext.Enter(sessionId);

        if (buyRequestData.TransactionId == Traders.FENCE && FenceStockService.Instance.GetMeta(sessionId, buyRequestData.ItemId)?.Fir == true)
        {
            foundInRaid = true;
        }
    }

    [PatchFinalizer]
    public static void Finalizer(MongoId? __state)
    {
        FencePlayerContext.Exit(__state);
    }
}

/// <summary>Selling to Fence: vanilla adds the sold item to Fence's stock.</summary>
[Injectable]
public class TradeHelperSellItemPatch : AbstractPatch
{
    protected override MethodBase? GetTargetMethod()
    {
        return AccessTools.Method(typeof(TradeHelper), nameof(TradeHelper.SellItem));
    }

    [PatchPrefix]
    public static void Prefix(MongoId sessionId, out MongoId? __state)
    {
        __state = FencePlayerContext.Enter(sessionId);
    }

    [PatchFinalizer]
    public static void Finalizer(MongoId? __state)
    {
        FencePlayerContext.Exit(__state);
    }
}

/// <summary>Examining an item in Fence's screen: vanilla looks the offer up in Fence's stock.</summary>
[Injectable]
public class InventoryControllerExaminePatch : AbstractPatch
{
    protected override MethodBase? GetTargetMethod()
    {
        // Protected, so no nameof
        return AccessTools.Method(typeof(InventoryController), "GetExaminedItemTpl");
    }

    [PatchPrefix]
    public static void Prefix(MongoId sessionId, out MongoId? __state)
    {
        __state = FencePlayerContext.Enter(sessionId);
    }

    [PatchFinalizer]
    public static void Finalizer(MongoId? __state)
    {
        FencePlayerContext.Exit(__state);
    }
}

/// <summary>Opening Fence's screen: the client asks for his stock.</summary>
[Injectable]
public class TraderAssortHelperGetAssortPatch : AbstractPatch
{
    protected override MethodBase? GetTargetMethod()
    {
        return AccessTools.Method(typeof(TraderAssortHelper), nameof(TraderAssortHelper.GetAssort));
    }

    [PatchPrefix]
    public static void Prefix(MongoId sessionId, out MongoId? __state)
    {
        __state = FencePlayerContext.Enter(sessionId);
    }

    [PatchFinalizer]
    public static void Finalizer(MongoId? __state)
    {
        FencePlayerContext.Exit(__state);
    }
}

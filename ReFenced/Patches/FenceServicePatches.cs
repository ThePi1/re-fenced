using System.Reflection;
using HarmonyLib;
using ReFenced.Stock;
using SPTarkov.DI.Annotations;
using SPTarkov.Reflection.Patching;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Services.Commerce;

namespace ReFenced.Patches;

// Every FenceService method that reads or changes the stock gets a prefix that, during a player's request,
// answers from that player's own stock (FenceStockService) and skips the original. With no player known
// (server start, the vanilla restock timer) the vanilla code runs on vanilla's shared stock, which nothing shows.

[Injectable]
public class GetFenceAssortsPatch : AbstractPatch
{
    protected override MethodBase? GetTargetMethod()
    {
        return AccessTools.Method(typeof(FenceService), nameof(FenceService.GetFenceAssorts));
    }

    [PatchPrefix]
    public static bool Prefix(PmcData pmcProfile, ref TraderAssort __result)
    {
        var sessionId = FencePlayerContext.Current ?? pmcProfile?.SessionId;
        if (sessionId is null)
        {
            return true;
        }

        __result = FenceStockService.Instance.GetAssort(sessionId.Value, pmcProfile);
        return false;
    }
}

[Injectable]
public class GetRawFenceAssortsPatch : AbstractPatch
{
    protected override MethodBase? GetTargetMethod()
    {
        return AccessTools.Method(typeof(FenceService), nameof(FenceService.GetRawFenceAssorts));
    }

    [PatchPrefix]
    public static bool Prefix(ref TraderAssort __result)
    {
        if (FencePlayerContext.Current is not { } sessionId)
        {
            return true;
        }

        __result = FenceStockService.Instance.GetAssort(sessionId);
        return false;
    }
}

[Injectable]
public class GetOfferCountPatch : AbstractPatch
{
    protected override MethodBase? GetTargetMethod()
    {
        return AccessTools.Method(typeof(FenceService), nameof(FenceService.GetOfferCount));
    }

    [PatchPrefix]
    public static bool Prefix(ref int __result)
    {
        if (FencePlayerContext.Current is not { } sessionId)
        {
            return true;
        }

        __result = FenceStockService.Instance.GetOfferCount(sessionId);
        return false;
    }
}

/// <summary>A player bought from Fence: change their stock only.</summary>
[Injectable]
public class AmendOrRemoveFenceOfferPatch : AbstractPatch
{
    protected override MethodBase? GetTargetMethod()
    {
        return AccessTools.Method(typeof(FenceService), nameof(FenceService.AmendOrRemoveFenceOffer));
    }

    [PatchPrefix]
    public static bool Prefix(MongoId assortId, int buyCount)
    {
        if (FencePlayerContext.Current is not { } sessionId)
        {
            return true;
        }

        FenceStockService.Instance.AmendOrRemove(sessionId, assortId, buyCount);
        return false;
    }
}

/// <summary>A player sold to Fence on the trade screen: the item goes on top of their own stock (Q57).</summary>
[Injectable]
public class AddItemsToFenceAssortPatch : AbstractPatch
{
    protected override MethodBase? GetTargetMethod()
    {
        return AccessTools.Method(typeof(FenceService), nameof(FenceService.AddItemsToFenceAssort));
    }

    [PatchPrefix]
    public static bool Prefix(IEnumerable<Item> items, Item mainItem)
    {
        if (FencePlayerContext.Current is not { } sessionId)
        {
            return true;
        }

        FenceStockService.Instance.AddSoldItem(sessionId, items, mainItem);
        return false;
    }
}

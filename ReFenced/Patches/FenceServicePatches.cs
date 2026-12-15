using System.Reflection;
using HarmonyLib;
using SPTarkov.DI.Annotations;
using SPTarkov.Reflection.Patching;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Services.Commerce;

namespace ReFenced.Patches;

// Every FenceService method that reads or changes the stock gets a prefix that, when it's called on the
// server's shared instance during a player's request, runs the same method on that player's own instance
// and skips the original. Calls on a player's instance (and calls with no player) run unchanged.

[Injectable]
public class GetFenceAssortsPatch : AbstractPatch
{
    protected override MethodBase? GetTargetMethod()
    {
        return AccessTools.Method(typeof(FenceService), nameof(FenceService.GetFenceAssorts));
    }

    [PatchPrefix]
    public static bool Prefix(FenceService __instance, PmcData pmcProfile, ref TraderAssort __result)
    {
        var registry = PlayerFenceRegistry.Instance;
        if (!registry.ShouldForward(__instance, pmcProfile?.SessionId, out var sessionId))
        {
            return true;
        }

        __result = registry.Run(sessionId, fence => fence.GetFenceAssorts(pmcProfile!));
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
    public static bool Prefix(FenceService __instance, ref TraderAssort __result)
    {
        var registry = PlayerFenceRegistry.Instance;
        if (!registry.ShouldForward(__instance, null, out var sessionId))
        {
            return true;
        }

        __result = registry.Run(sessionId, fence => fence.GetRawFenceAssorts());
        return false;
    }
}

[Injectable]
public class GetMainFenceAssortPatch : AbstractPatch
{
    protected override MethodBase? GetTargetMethod()
    {
        return AccessTools.Method(typeof(FenceService), nameof(FenceService.GetMainFenceAssort));
    }

    [PatchPrefix]
    public static bool Prefix(FenceService __instance, ref TraderAssort? __result)
    {
        var registry = PlayerFenceRegistry.Instance;
        if (!registry.ShouldForward(__instance, null, out var sessionId))
        {
            return true;
        }

        __result = registry.Run(sessionId, fence => fence.GetMainFenceAssort());
        return false;
    }
}

[Injectable]
public class GetDiscountFenceAssortPatch : AbstractPatch
{
    protected override MethodBase? GetTargetMethod()
    {
        return AccessTools.Method(typeof(FenceService), nameof(FenceService.GetDiscountFenceAssort));
    }

    [PatchPrefix]
    public static bool Prefix(FenceService __instance, ref TraderAssort? __result)
    {
        var registry = PlayerFenceRegistry.Instance;
        if (!registry.ShouldForward(__instance, null, out var sessionId))
        {
            return true;
        }

        __result = registry.Run(sessionId, fence => fence.GetDiscountFenceAssort());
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
    public static bool Prefix(FenceService __instance, ref int __result)
    {
        var registry = PlayerFenceRegistry.Instance;
        if (!registry.ShouldForward(__instance, null, out var sessionId))
        {
            return true;
        }

        __result = registry.Run(sessionId, fence => fence.GetOfferCount());
        return false;
    }
}

/// <summary>A player bought from Fence: remove the offer from their stock only.</summary>
[Injectable]
public class AmendOrRemoveFenceOfferPatch : AbstractPatch
{
    protected override MethodBase? GetTargetMethod()
    {
        return AccessTools.Method(typeof(FenceService), nameof(FenceService.AmendOrRemoveFenceOffer));
    }

    [PatchPrefix]
    public static bool Prefix(FenceService __instance, MongoId assortId, int buyCount)
    {
        var registry = PlayerFenceRegistry.Instance;
        if (!registry.ShouldForward(__instance, null, out var sessionId))
        {
            return true;
        }

        registry.Run(sessionId, fence => fence.AmendOrRemoveFenceOffer(assortId, buyCount));
        return false;
    }
}

/// <summary>
///     A player sold to Fence: vanilla puts the item in Fence's stock for everyone; this puts it in the seller's stock.
///     Change this patch if the rework should share sold items between players.
/// </summary>
[Injectable]
public class AddItemsToFenceAssortPatch : AbstractPatch
{
    protected override MethodBase? GetTargetMethod()
    {
        return AccessTools.Method(typeof(FenceService), nameof(FenceService.AddItemsToFenceAssort));
    }

    [PatchPrefix]
    public static bool Prefix(FenceService __instance, IEnumerable<Item> items, Item mainItem)
    {
        var registry = PlayerFenceRegistry.Instance;
        if (!registry.ShouldForward(__instance, null, out var sessionId))
        {
            return true;
        }

        registry.Run(sessionId, fence => fence.AddItemsToFenceAssort(items, mainItem));
        return false;
    }
}

/// <summary>
///     The shared Fence regenerated (server start, or the vanilla restock timer in TraderController.Update):
///     mark every player's stock as stale so it's regenerated on their next Fence request.
/// </summary>
[Injectable]
public class GenerateFenceAssortsPatch : AbstractPatch
{
    protected override MethodBase? GetTargetMethod()
    {
        return AccessTools.Method(typeof(FenceService), nameof(FenceService.GenerateFenceAssorts));
    }

    [PatchPostfix]
    public static void Postfix(FenceService __instance)
    {
        PlayerFenceRegistry.Instance.OnSharedRestock(__instance);
    }
}

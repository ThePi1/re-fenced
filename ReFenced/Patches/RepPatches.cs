using System.Reflection;
using HarmonyLib;
using ReFenced.Rep;
using SPTarkov.DI.Annotations;
using SPTarkov.Reflection.Patching;
using SPTarkov.Server.Core.Controllers;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Match;
using SPTarkov.Server.Core.Models.Eft.Trade;
using SPTarkov.Server.Core.Services.InRaid;

namespace ReFenced.Patches;

/// <summary>
///     Raid end: notes the rep before the raid, lets vanilla run, then replaces the rep vanilla wrote with
///     Re-Fenced's (RepService.Process) and saves the profile again.
/// </summary>
[Injectable]
public class EndLocalRaidPatch : AbstractPatch
{
    protected override MethodBase? GetTargetMethod()
    {
        return AccessTools.Method(typeof(LocationLifecycleService), nameof(LocationLifecycleService.EndLocalRaidAsync));
    }

    [PatchPrefix]
    public static void Prefix(MongoId sessionId, EndLocalRaidRequestData request, out RaidRepContext? __state)
    {
        __state = null;
        try
        {
            __state = RepService.Instance.Begin(sessionId, request);
        }
        catch (Exception e)
        {
            Console.WriteLine($"[Re-Fenced] Couldn't start raid rep: {e}");
        }
    }

    [PatchPostfix]
    public static void Postfix(ref Task __result, RaidRepContext? __state)
    {
        if (__state is null)
        {
            return;
        }

        // The prefix and postfix run in the caller's frame: hand its context back
        RaidRepContext.Current = __state.Previous;
        __result = RepService.Instance.FinishAsync(__result, __state);
    }
}

/// <summary>A car or co-op extract during a raid end: record Re-Fenced's gain for RepService and leave the standing alone.</summary>
[Injectable]
public class ExtractStandingPatch : AbstractPatch
{
    protected override MethodBase? GetTargetMethod()
    {
        return AccessTools.Method(typeof(LocationLifecycleService), "GetFenceStandingAfterExtract");
    }

    [PatchPrefix]
    public static bool Prefix(PmcData pmcData, double baseGain, double extractCount, ref double __result)
    {
        if (RaidRepContext.Current is not { } context)
        {
            return true;
        }

        context.ExtractGain += RepService.Instance.ExtractGain(baseGain, extractCount);
        __result = RepService.Standing(pmcData);
        return false;
    }
}

/// <summary>"Sell all" after a Scav raid earns rep by what Fence pays (Q17, Q31).</summary>
[Injectable]
public class SellAllRepPatch : AbstractPatch
{
    protected override MethodBase? GetTargetMethod()
    {
        return AccessTools.Method(typeof(TradeController), nameof(TradeController.SellScavItemsToFence));
    }

    [PatchPostfix]
    public static void Postfix(SellScavItemsToFenceRequestData request, MongoId sessionId)
    {
        RepService.Instance.ApplySale(sessionId, request.TotalValue ?? 0);
    }
}

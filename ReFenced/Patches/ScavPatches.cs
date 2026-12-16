using System.Reflection;
using HarmonyLib;
using ReFenced.Rep;
using ReFenced.Scav;
using SPTarkov.DI.Annotations;
using SPTarkov.Reflection.Patching;
using SPTarkov.Server.Core.Controllers;
using SPTarkov.Server.Core.Generators.Bot;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Spt.Config;

namespace ReFenced.Patches;

/// <summary>
///     A new player Scav. If it's being made during a raid end (the Scav died), the raid's rep is applied first, so
///     the new Scav is built at the new rep. Then the player's exact rep is noted for the gear patches below.
/// </summary>
[Injectable]
public class ScavGeneratePatch : AbstractPatch
{
    protected override MethodBase? GetTargetMethod()
    {
        return AccessTools.Method(typeof(PlayerScavGenerator), nameof(PlayerScavGenerator.Generate));
    }

    [PatchPrefix]
    public static void Prefix(MongoId sessionID, out double? __state)
    {
        __state = ScavGenContext.Rep;
        if (RaidRepContext.Current is { Processed: false } context)
        {
            RepService.Instance.Process(context);
        }

        ScavGenContext.Rep = ScavGearService.Instance.RepFor(sessionID);
    }

    [PatchFinalizer]
    public static void Finalizer(double? __state)
    {
        ScavGenContext.Rep = __state;
    }
}

/// <summary>Replaces vanilla's per-level karma settings with Re-Fenced's rep-scaled template (Q44 steps 1–4).</summary>
[Injectable]
public class ScavTemplatePatch : AbstractPatch
{
    protected override MethodBase? GetTargetMethod()
    {
        return AccessTools.Method(typeof(PlayerScavGenerator), "AdjustBotTemplateWithKarmaSpecificSettings");
    }

    [PatchPrefix]
    public static bool Prefix(KarmaLevel karmaSettings, BotType baseBotNode)
    {
        if (ScavGenContext.Rep is not { } rep)
        {
            return true;
        }

        ScavGearService.Instance.Adjust(baseBotNode, rep);
        return false;
    }
}

/// <summary>Bonus items by rep: Labs access card, red flare, rusted bloody key (Q44 step 5).</summary>
[Injectable]
public class ScavBonusItemsPatch : AbstractPatch
{
    protected override MethodBase? GetTargetMethod()
    {
        return AccessTools.Method(typeof(PlayerScavGenerator), "AddAdditionalLootToPlayerScavContainers");
    }

    [PatchPrefix]
    public static void Prefix(ref Dictionary<MongoId, double> possibleItemsToAdd)
    {
        if (ScavGenContext.Rep is { } rep)
        {
            possibleItemsToAdd = ScavGearService.Instance.BonusItems(rep);
        }
    }
}

/// <summary>Opens Labs to a player's Scavs from rep 4 (Q11). The location list goes to each player separately, so only theirs changes.</summary>
[Injectable]
public class LabsForScavsPatch : AbstractPatch
{
    protected override MethodBase? GetTargetMethod()
    {
        return AccessTools.Method(typeof(LocationController), nameof(LocationController.GenerateAll));
    }

    [PatchPostfix]
    public static void Postfix(MongoId sessionId, LocationsGenerateAllResponse __result)
    {
        ScavGearService.Instance.OpenLabs(sessionId, __result);
    }
}

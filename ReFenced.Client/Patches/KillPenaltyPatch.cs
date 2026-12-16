using System.Reflection;
using EFT;
using HarmonyLib;
using SPT.Reflection.Patching;

namespace ReFenced.Client.Patches
{
    /// <summary>
    /// Kill penalties at every level from 6 up (Q39). Vanilla's extra penalty for killing Scavs, and for killing
    /// friendly bosses, only applies at the top Fence level, and drops you to that level's floor.
    /// The server adds levels up to 15, so this marks every level from 6 up as a "top" level:
    /// the floor becomes your current whole level. Nothing else in the game reads the flag.
    /// </summary>
    internal class KillPenaltyPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.Method(typeof(GlobalConfiguration.FenceGlobalSettings), nameof(GlobalConfiguration.FenceGlobalSettings.OnDeserializedMethod));

        [PatchPostfix]
        private static void Postfix(GlobalConfiguration.FenceGlobalSettings __instance)
        {
            var from = Server.Config.LevelFloorPenaltiesFrom;
            foreach (var level in __instance.LoyaltyLevels)
            {
                if (level.Key >= from)
                {
                    level.Value.IsMaxLevel = true;
                }
            }
        }
    }
}

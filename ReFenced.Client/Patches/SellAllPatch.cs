using System;
using System.Reflection;
using System.Threading.Tasks;
using Comfort.Common;
using EFT.Communications;
using EFT.Trading;
using HarmonyLib;
using SPT.Reflection.Patching;

namespace ReFenced.Client.Patches
{
    /// <summary>"Sell all" after a Scav raid: shows the rep the sale earned, for example "Fence +0.02 for 312,000 roubles".</summary>
    internal class SellAllPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() => AccessTools.Method(typeof(Assortment), nameof(Assortment.SellAsSavage));

        [PatchPostfix]
        private static void Postfix(ref Task<IResult> __result)
        {
            __result = ShowRep(__result);
        }

        private static async Task<IResult> ShowRep(Task<IResult> sale)
        {
            var result = await sale;
            try
            {
                if (result != null && result.Succeed)
                {
                    var report = Server.RecentReport("/refenced/rep/last-sale", 120);
                    if (report != null)
                    {
                        var gain = report.After - report.Before;
                        NotificationManager.DisplayMessageNotification($"Fence {Server.Rep(gain)} for {Server.Roubles(report.Roubles)} roubles");
                    }
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning($"Sale rep message failed: {ex.Message}");
            }

            return result;
        }
    }
}

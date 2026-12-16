using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using Comfort.Common;
using EFT;
using EFT.Communications;
using EFT.Counters;
using HarmonyLib;
using SPT.Reflection.Patching;
using UnityEngine;

namespace ReFenced.Client.Patches
{
    /// <summary>
    /// In raid: a short message each time your Fence rep changes, with the running total for the raid,
    /// for example "Fence −0.05: killed a Scav (raid −0.05)". These are the raw in-raid values:
    /// the server applies the gain multiplier and the per-raid cap at the end, and the Statistics page shows that.
    /// </summary>
    internal class RepMessagePatch : ModulePatch
    {
        private static int _raid;
        private static double _total;

        protected override MethodBase GetTargetMethod() =>
            AccessTools.Method(typeof(Profile.FenceTraderInfo), nameof(Profile.FenceTraderInfo.AddStanding));

        [PatchPrefix]
        private static void Prefix(Profile.FenceTraderInfo __instance, out double __state)
        {
            __state = __instance.Standing;
        }

        [PatchPostfix]
        private static void Postfix(Profile.FenceTraderInfo __instance, EFenceStandingSource standingSource, double __state)
        {
            try
            {
                if (!Singleton<GameWorld>.Instantiated)
                {
                    return;
                }

                var world = Singleton<GameWorld>.Instance;
                var player = world.MainPlayer;
                if (player == null || !ReferenceEquals(player.Profile?.FenceInfo, __instance))
                {
                    return;
                }

                var change = __instance.Standing - __state;
                if (Math.Abs(change) < 0.0005)
                {
                    return;
                }

                var raid = RuntimeHelpers.GetHashCode(world);
                if (raid != _raid)
                {
                    _raid = raid;
                    _total = 0;
                }

                _total += change;
                NotificationManager.DisplayMessageNotification(
                    $"Fence {Server.Rep(change)}: {Describe(standingSource, change)} (raid {Server.Rep(_total)})",
                    ENotificationDurationType.Default,
                    ENotificationIconType.Default,
                    change < 0 ? new Color(0.9f, 0.35f, 0.3f) : new Color(0.55f, 0.85f, 0.4f)
                );
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning($"Rep message failed: {ex.Message}");
            }
        }

        private static string Describe(EFenceStandingSource source, double change)
        {
            switch (source)
            {
                case EFenceStandingSource.ScavKill:
                    return "killed a Scav";
                case EFenceStandingSource.BossKill:
                    return "killed a boss or guard";
                case EFenceStandingSource.TraitorKill:
                    return "killed a hostile player Scav";
                case EFenceStandingSource.ScavHelp:
                    return "helped a Scav";
                case EFenceStandingSource.BossHelp:
                    return "helped a boss";
                case EFenceStandingSource.PmcBotKill:
                    return "killed a PMC that attacked Scavs";
                case EFenceStandingSource.ExitStanding:
                    return "extract";
                default:
                    return change < 0 ? "lost standing" : "gained standing";
            }
        }
    }
}

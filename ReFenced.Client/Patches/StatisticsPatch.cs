using System;
using System.Globalization;
using System.Reflection;
using EFT;
using EFT.Counters;
using EFT.UI;
using HarmonyLib;
using SPT.Reflection.Patching;

namespace ReFenced.Client.Patches
{
    /// <summary>
    /// After the raid: the Fence standing section of the Statistics page shows what the server actually applied,
    /// after Re-Fenced's rules (gain multiplier, per-raid cap, survival and PMC-kill gains, extract gains).
    /// Falls back to the vanilla section if the server has no report for this raid.
    /// </summary>
    internal class StatisticsPatch : ModulePatch
    {
        /// <summary>The report must be from the raid that just ended: the Statistics page follows it within minutes.</summary>
        private const long MaxReportAgeSeconds = 900;

        protected override MethodBase GetTargetMethod() => AccessTools.Method(typeof(StatInfoFactory), nameof(StatInfoFactory.AddStandingStats));

        [PatchPrefix]
        private static bool Prefix(StatInfoFactory __instance)
        {
            if (!__instance.Available || __instance._type != StatisticsSpawn.EStatisticsType.Session)
            {
                return true;
            }

            try
            {
                var report = Server.RecentReport("/refenced/rep/last-raid", MaxReportAgeSeconds);
                if (report == null)
                {
                    return true;
                }

                var group = __instance.CreateStatGroup(EStatGroupId.StandingStats.LocalizationKey(), EStatGroupId.StandingStats);
                foreach (var line in report.Lines)
                {
                    __instance.AddStatInfo(group.StatItems, Caption(line.Key), ProfileStats.EStatType.Number, Value(line.Value));
                }

                if (group.StatItems.Count > 0)
                {
                    __instance.AddStatInfo(
                        group.StatItems,
                        CounterTag.FenceStanding.LocalizationKey(),
                        ProfileStats.EStatType.Number,
                        Value(report.After - report.Before)
                    );
                    __instance.AddStatInfo(
                        group.StatItems,
                        "Fence standing now",
                        ProfileStats.EStatType.Number,
                        report.After.ToString("0.00", CultureInfo.InvariantCulture)
                    );
                    __instance._statGroups.Add(group);
                }

                return false;
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning($"Statistics correction failed, showing vanilla values: {ex.Message}");
                return true;
            }
        }

        private static string Value(double value) => value.ToString("+0.###;-0.###;0", CultureInfo.InvariantCulture);

        private static string Caption(string source)
        {
            switch (source)
            {
                case "Survived":
                    return "Survived as Scav";
                case "PmcKill":
                    return "PMCs killed as Scav";
                case "Extract":
                    return "Car or co-op extract";
                default:
                    return Enum.TryParse(source, out EFenceStandingSource known) ? known.LocalizationKey() : source;
            }
        }
    }
}

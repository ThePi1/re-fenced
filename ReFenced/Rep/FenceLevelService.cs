using ReFenced.Core;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Spt.Config;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Utils.Cloners;

namespace ReFenced.Rep;

/// <summary>Adds Fence levels 7–15: copies of level 6 with some values scaled on to their level-15 targets (Q36, Q45, Q38).</summary>
[Injectable(InjectionType.Singleton)]
public class FenceLevelService(
    ConfigService configService,
    GlobalTable globalTable,
    InRaidConfig inRaidConfig,
    TraderConfig traderConfig,
    ICloner cloner,
    ISptLogger<FenceLevelService> logger
)
{
    public void Apply()
    {
        var config = configService.Config;
        var levels = globalTable.Configuration.FenceSettings.Levels;
        if (!levels.TryGetValue(6, out var six))
        {
            logger.Error("[Re-Fenced] Fence level 6 is missing; levels 7+ not added");
            return;
        }

        var target = config.FenceLevels;
        var top = Math.Max(target.MaxLevel, 7);
        for (var level = 7; level <= top; level++)
        {
            var t = (level - 6d) / (top - 6d);
            var copy = cloner.Clone(six)!;
            copy.AvailableExits = Math.Round(Lerp(six.AvailableExits, target.ExitsAtMax, t));
            copy.PriceModifier = Math.Round(Lerp(six.PriceModifier, target.PriceModifierAtMax, t), 4);
            copy.ScavCaseTimeModifier = Math.Round(Lerp(six.ScavCaseTimeModifier, target.ScavCaseTimeAtMax, t), 4);
            copy.ExfiltrationPriceModifier = Math.Round(Lerp(six.ExfiltrationPriceModifier, target.CarExtractPriceAtMax, t), 4);
            copy.PaidExitCostModifier = Math.Round(Lerp(six.PaidExitCostModifier, target.PaidExitCostAtMax, t), 4);
            copy.SavageCooldownModifier = Math.Round(Lerp(six.SavageCooldownModifier, target.ScavCooldownAtMax, t), 4);
            copy.DeliveryGridSize = Grid(six.DeliveryGridSize, target.DeliveryGridAtMax, t);
            copy.TransitGridSize = Grid(six.TransitGridSize, target.TransitGridAtMax, t);
            levels[level] = copy;
        }

        // Rep can reach the top level, and extract gains follow Re-Fenced's values (Q17)
        traderConfig.Fence.PlayerRepMax = Math.Max(traderConfig.Fence.PlayerRepMax, top);
        inRaidConfig.CarExtractBaseStandingGain = config.Rep.CarExtractBaseGain;
        inRaidConfig.CoopExtractBaseStandingGain = config.Rep.CoopExtractBaseGain;
        inRaidConfig.ScavExtractStandingGain = config.Rep.SurvivalGain;

        logger.Info($"[Re-Fenced] Fence levels now run from {levels.Keys.Min()} to {levels.Keys.Max()}");
    }

    private static double Lerp(double from, double to, double t)
    {
        return from + (to - from) * t;
    }

    private static Vector3 Grid(Vector3 from, double[] to, double t)
    {
        return new Vector3((float)Math.Round(Lerp(from.X, to[0], t)), (float)Math.Round(Lerp(from.Y, to[1], t)), from.Z);
    }
}

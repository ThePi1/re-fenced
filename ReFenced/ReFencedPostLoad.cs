using ReFenced.Core;
using ReFenced.Rep;
using ReFenced.Scav;
using SPTarkov.Server.Core.Helpers.Bot;
using SPTarkov.Server.Core.Utils.Cloners;
using ReFenced.Stock;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;

namespace ReFenced;

/// <summary>Runs after the database and other mods have loaded: builds the item pool and, in debug mode, rolls sample stocks.</summary>
[Injectable(TypePriority = OnLoadOrder.PostLoad + 1)]
public class ReFencedPostLoad(
    ConfigService configService,
    ItemCatalog catalog,
    FenceStockService stockService,
    FenceLevelService fenceLevelService,
    ScavGearService scavGearService,
    BotHelper botHelper,
    ICloner cloner,
    ISptLogger<ReFencedPostLoad> logger
) : IOnLoad
{
    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        catalog.EnsureBuilt();
        fenceLevelService.Apply();

        if (configService.Config.Debug)
        {
            SelfTest();
        }

        return Task.CompletedTask;
    }

    private void SelfTest()
    {
        foreach (var rep in new[] { -7d, 0, 3, 6, 15 })
        {
            var template = cloner.Clone(botHelper.GetBotTemplate("assault"))!;
            scavGearService.Adjust(template, rep);
            var bonus = scavGearService.BonusItems(rep);
            logger.Info(
                $"[Re-Fenced]   Scav rep {rep}: stims {ScavGearService.Mean(template.BotGeneration.Items.Stims.Weights):0.0}, "
                    + $"grenades {ScavGearService.Mean(template.BotGeneration.Items.Grenades.Weights):0.0}, "
                    + $"loot {ScavGearService.Mean(template.BotGeneration.Items.BackpackLoot.Weights) + ScavGearService.Mean(template.BotGeneration.Items.PocketLoot.Weights) + ScavGearService.Mean(template.BotGeneration.Items.VestLoot.Weights):0.0}, "
                    + $"muzzle {template.BotChances.WeaponModsChances.GetValueOrDefault("mod_muzzle"):0}%, scope {template.BotChances.WeaponModsChances.GetValueOrDefault("mod_scope"):0}%, "
                    + $"weapons {template.BotInventory.Equipment[SPTarkov.Server.Core.Models.Enums.EquipmentSlots.FirstPrimaryWeapon].Count}, "
                    + $"bonus {string.Join("/", bonus.Values.Select(v => v.ToString("0.#")))}"
            );
        }

        foreach (var rep in new[] { -7d, 0, 3, 6, 15 })
        {
            var stock = stockService.Sample(rep);
            var offers = stock.Offers.Values.ToList();
            var ids = stock.Assort.Items.Select(i => i.Id).ToList();
            var prices = stock.Assort.BarterScheme.Values.Select(s => s[0][0].Count ?? 0).ToList();
            var enhanced = stock.Assort.Items.Count(i => i.ParentId == "hideout" && i.Upd?.Buff is not null);

            logger.Info(
                $"[Re-Fenced] Sample stock at rep {rep}: {offers.Count} offers, {ids.Count} items, duplicate ids {ids.Count - ids.Distinct().Count()}, "
                    + $"duplicate keys {offers.Count - offers.Select(o => o.Key).Distinct().Count()}"
            );
            logger.Info(
                "[Re-Fenced]   tiers: "
                    + string.Join(", ", Enum.GetValues<Tier>().Select(t => $"{t} {offers.Count(o => o.Tier == t)}"))
            );
            logger.Info(
                "[Re-Fenced]   categories: "
                    + string.Join(", ", offers.GroupBy(o => o.Category).OrderBy(g => g.Key).Select(g => $"{g.Key} {g.Count()}"))
            );
            logger.Info(
                $"[Re-Fenced]   FIR {offers.Count(o => o.Fir)}, deals {offers.Count(o => o.Deal)}, enhanced {enhanced}, "
                    + $"price min {prices.Min():N0} median {prices.Order().ElementAt(prices.Count / 2):N0} max {prices.Max():N0}"
            );
            var top = stock.Assort.BarterScheme.OrderByDescending(kv => kv.Value[0][0].Count ?? 0).Take(3);
            logger.Info(
                "[Re-Fenced]   priciest: "
                    + string.Join(", ", top.Select(kv => $"{stock.Offers[kv.Key.ToString()].Key} {stock.Offers[kv.Key.ToString()].Tier} {kv.Value[0][0].Count:N0}"))
            );
        }
    }
}

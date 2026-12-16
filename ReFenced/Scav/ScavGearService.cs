using ReFenced.Core;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using ReFenced.Rep;
using SPTarkov.Server.Core.Helpers.Bot;
using SPTarkov.Server.Core.Helpers.Profile;
using SPTarkov.Server.Core.Services.Bot;
using SPTarkov.Server.Core.Utils.Cloners;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Spt.Config;

namespace ReFenced.Scav;

/// <summary>The rep a player Scav is being built at, set while <c>PlayerScavGenerator.Generate</c> runs.</summary>
public static class ScavGenContext
{
    private static readonly AsyncLocal<double?> _rep = new();

    public static double? Rep
    {
        get { return _rep.Value; }
        set { _rep.Value = value; }
    }
}

/// <summary>
///     Builds the player Scav's template from the AI Scav's, adjusted by exact rep in the five steps of the design
///     doc's "Gear" section (Q44). At rep 0 the template is left exactly as the AI Scav's.
/// </summary>
[Injectable(InjectionType.Singleton)]
public class ScavGearService(
    ISptLogger<ScavGearService> logger,
    ConfigService configService,
    ItemCatalog catalog,
    BotHelper botHelper,
    PlayerScavConfig playerScavConfig,
    ProfileHelper profileHelper,
    BotLootCacheService botLootCacheService,
    ICloner cloner
)
{
    public static ScavGearService Instance { get; internal set; } = null!;

    // Equipment slots that take part of their weight from the PMC gear lists (step 4)
    private static readonly EquipmentSlots[] PmcMixSlots =
    [
        EquipmentSlots.Headwear,
        EquipmentSlots.Earpiece,
        EquipmentSlots.FaceCover,
        EquipmentSlots.ArmorVest,
        EquipmentSlots.Eyewear,
        EquipmentSlots.TacticalVest,
        EquipmentSlots.Backpack,
        EquipmentSlots.FirstPrimaryWeapon,
        EquipmentSlots.Holster,
        EquipmentSlots.Scabbard,
    ];

    /// <summary>The player's exact rep. Also clears the bot loot cache, so the Scav's loot comes from its own adjusted pools.</summary>
    public double RepFor(MongoId sessionId)
    {
        botLootCacheService.ClearCache();
        return RepService.Standing(profileHelper.GetPmcProfile(sessionId));
    }

    /// <summary>From rep 4, this player's copy of the location list lets Scavs pick Labs (Q11).</summary>
    public void OpenLabs(MongoId sessionId, LocationsGenerateAllResponse locations)
    {
        if (RepService.Standing(profileHelper.GetPmcProfile(sessionId)) < configService.Config.Scav.LabsMinRep)
        {
            return;
        }

        foreach (var (id, location) in locations.Locations.ToList())
        {
            if (string.Equals(location.Id, "laboratory", StringComparison.OrdinalIgnoreCase) && location.DisabledForScav == true)
            {
                var copy = cloner.Clone(location)!;
                copy.DisabledForScav = false;
                locations.Locations[id] = copy;
            }
        }
    }

    public void Adjust(BotType bot, double rep)
    {
        var ai = botHelper.GetBotTemplate("assault");
        if (ai is null)
        {
            return;
        }

        AdjustSlotChances(bot, ai, rep);
        AdjustCounts(bot, ai, rep);

        var ratio = TierRatios(rep);
        ReweightPools(bot, ratio);

        var pmcShare = Curve.At(configService.Config.Scav.PmcGearPercent, rep) / 100;
        if (pmcShare > 0)
        {
            MixPmcGear(bot, ratio, pmcShare);
        }

        if (configService.Config.Debug)
        {
            var chances = bot.BotChances.EquipmentChances;
            logger.Info(
                $"[Re-Fenced] Scav at rep {rep:0.00}: armour {chances.GetValueOrDefault("ArmorVest"):0}%, helmet {chances.GetValueOrDefault("Headwear"):0}%, "
                    + $"backpack {chances.GetValueOrDefault("Backpack"):0}%, pistol {chances.GetValueOrDefault("Holster"):0}%, "
                    + $"healing {Mean(bot.BotGeneration.Items.Healing.Weights):0.0}, mags {Mean(bot.BotGeneration.Items.Magazines.Weights):0.0}, PMC share {pmcShare:P0}"
            );
        }
    }

    /// <summary>Step 5: chance in percent of each bonus item.</summary>
    public Dictionary<MongoId, double> BonusItems(double rep)
    {
        return configService.Config.Scav.BonusItems.ToDictionary(kv => new MongoId(kv.Key), kv => Curve.At(kv.Value, rep));
    }

    /// <summary>Step 1: gear and weapon attachment slots are filled more often.</summary>
    private void AdjustSlotChances(BotType bot, BotType ai, double rep)
    {
        var config = configService.Config.Scav;
        var low = Karma("-7");
        var high = Karma("6");
        var equipment = bot.BotChances.EquipmentChances;

        // Slots the vanilla rep tables change: AI value at 0, vanilla bonus at −7 and 6, more at 15
        foreach (var slot in high.Modifiers.Equipment.Keys.Union(low.Modifiers.Equipment.Keys))
        {
            var baseChance = ai.BotChances.EquipmentChances.GetValueOrDefault(slot);
            var bonus = high.Modifiers.Equipment.GetValueOrDefault(slot);
            equipment[slot] = Chance(
                new Dictionary<double, double>
                {
                    [-7] = baseChance + low.Modifiers.Equipment.GetValueOrDefault(slot),
                    [0] = baseChance,
                    [6] = baseChance + bonus,
                    [15] = baseChance + bonus * config.BonusScaleAtMax,
                },
                rep
            );
        }

        // Slots with their own table (body armour, helmet, backpack, pistol)
        foreach (var (slot, curve) in config.EquipmentChance)
        {
            equipment[slot] = Chance(curve, rep);
        }

        // Weapon attachment slots: 20 points below the AI at −7, the vanilla rep-6 bonus at 6, 1.3 × that at 15
        var mods = bot.BotChances.WeaponModsChances;
        foreach (var (slot, bonus) in high.Modifiers.Mod)
        {
            var baseChance = ai.BotChances.WeaponModsChances.GetValueOrDefault(slot);
            mods[slot] = Chance(
                new Dictionary<double, double>
                {
                    [-7] = baseChance - config.ModPenaltyAtMin,
                    [0] = baseChance,
                    [6] = baseChance + bonus,
                    [15] = baseChance + bonus * config.BonusScaleAtMax,
                },
                rep
            );
        }
    }

    /// <summary>Step 2: average numbers of meds, stims, magazines, grenades and loot items.</summary>
    private void AdjustCounts(BotType bot, BotType ai, double rep)
    {
        var targets = configService.Config.Scav.AverageCount;
        var items = bot.BotGeneration.Items;
        var aiItems = ai.BotGeneration.Items;

        void Set(string key, GenerationData data, GenerationData aiData)
        {
            if (!targets.TryGetValue(key, out var anchors) || aiData?.Weights is null)
            {
                return;
            }

            var aiMean = Mean(aiData.Weights);
            var target = Curve.At(WithAiAnchor(anchors, aiMean), rep);
            if (Math.Abs(target - aiMean) > 0.01)
            {
                data.Weights = Spread(target);
            }
        }

        Set("Healing", items.Healing, aiItems.Healing);
        Set("Drugs", items.Drugs, aiItems.Drugs);
        Set("Stims", items.Stims, aiItems.Stims);
        Set("Magazines", items.Magazines, aiItems.Magazines);
        Set("Grenades", items.Grenades, aiItems.Grenades);

        // Loot is spread over the backpack, pockets and rig in the AI's proportions
        if (targets.TryGetValue("Loot", out var lootAnchors))
        {
            var parts = new[] { (items.BackpackLoot, aiItems.BackpackLoot), (items.PocketLoot, aiItems.PocketLoot), (items.VestLoot, aiItems.VestLoot) };
            var aiLoot = parts.Sum(p => Mean(p.Item2.Weights));
            var target = Curve.At(WithAiAnchor(lootAnchors, aiLoot), rep);
            if (aiLoot > 0 && Math.Abs(target - aiLoot) > 0.01)
            {
                foreach (var (data, aiData) in parts)
                {
                    data.Weights = Spread(Mean(aiData.Weights) * target / aiLoot);
                }
            }
        }
    }

    /// <summary>Step 3: each tier's weight × how much likelier that tier is at this rep than at 0.</summary>
    private double[] TierRatios(double rep)
    {
        var odds = Curve.At(configService.Config.Tiers.Odds, rep);
        var odds0 = Curve.At(configService.Config.Tiers.Odds, 0);
        return odds.Select((o, i) => odds0[i] > 0 ? o / odds0[i] : 1).ToArray();
    }

    private void ReweightPools(BotType bot, double[] ratio)
    {
        var inventory = bot.BotInventory;
        foreach (var pool in inventory.Equipment.Values)
        {
            Reweight(pool, ratio);
        }

        foreach (var pool in inventory.Ammo.Values)
        {
            Reweight(pool, ratio);
        }

        foreach (var pool in new[] { inventory.Items.Backpack, inventory.Items.Pockets, inventory.Items.TacticalVest, inventory.Items.SpecialLoot })
        {
            if (pool is not null)
            {
                Reweight(pool, ratio);
            }
        }
    }

    private void Reweight(Dictionary<MongoId, double> pool, double[] ratio)
    {
        var weighted = pool.ToDictionary(kv => kv.Key, kv => kv.Value * ratio[(int)catalog.TierOf(kv.Key)]);

        // Never empty a pool: if every item would drop to 0, keep the AI weights
        if (weighted.Values.Sum() <= 0)
        {
            return;
        }

        foreach (var (tpl, weight) in weighted)
        {
            pool[tpl] = weight;
        }
    }

    /// <summary>Step 4: part of each slot's weight goes to the PMC gear lists, with PMC attachments and ammo.</summary>
    private void MixPmcGear(BotType bot, double[] ratio, double share)
    {
        var pmcs = new[] { botHelper.GetBotTemplate("usec"), botHelper.GetBotTemplate("bear") }.Where(b => b is not null).ToList();
        if (pmcs.Count == 0)
        {
            return;
        }

        var inventory = bot.BotInventory;
        foreach (var slot in PmcMixSlots)
        {
            var pmcPool = PmcPool(pmcs.Select(p => p!.BotInventory.Equipment.GetValueOrDefault(slot)), ratio);
            if (pmcPool.Count == 0)
            {
                continue;
            }

            inventory.Equipment.TryAdd(slot, new Dictionary<MongoId, double>());
            Mix(inventory.Equipment[slot], pmcPool, share);
        }

        foreach (var caliber in pmcs.SelectMany(p => p!.BotInventory.Ammo.Keys).Distinct())
        {
            var pmcPool = PmcPool(pmcs.Select(p => p!.BotInventory.Ammo.GetValueOrDefault(caliber)), ratio);
            if (pmcPool.Count == 0)
            {
                continue;
            }

            if (inventory.Ammo.TryGetValue(caliber, out var pool) && pool.Count > 0)
            {
                Mix(pool, pmcPool, share);
            }
            else
            {
                inventory.Ammo[caliber] = pmcPool.ToDictionary(kv => kv.Key, kv => kv.Value * 1000);
            }
        }

        // PMC weapons and armour bring their own attachment and plate options; the Scav's own items keep theirs
        foreach (var pmc in pmcs)
        {
            foreach (var (tpl, slots) in pmc!.BotInventory.Mods)
            {
                inventory.Mods.TryAdd(tpl, slots.ToDictionary(kv => kv.Key, kv => new HashSet<MongoId>(kv.Value)));
            }

            foreach (var (slot, chance) in pmc.BotChances.WeaponModsChances)
            {
                bot.BotChances.WeaponModsChances.TryAdd(slot, chance);
            }

            foreach (var (slot, chance) in pmc.BotChances.EquipmentModsChances)
            {
                bot.BotChances.EquipmentModsChances.TryAdd(slot, chance);
            }
        }
    }

    /// <summary>The PMC lists' items for a slot, without anything kept out of the pool, tier-weighted and normalised to 1.</summary>
    private Dictionary<MongoId, double> PmcPool(IEnumerable<Dictionary<MongoId, double>?> pools, double[] ratio)
    {
        var merged = new Dictionary<MongoId, double>();
        foreach (var pool in pools.Where(p => p is not null))
        {
            foreach (var (tpl, weight) in pool!)
            {
                if (catalog.IsKeptOut(tpl))
                {
                    continue;
                }

                merged[tpl] = merged.GetValueOrDefault(tpl) + weight * ratio[(int)catalog.TierOf(tpl)];
            }
        }

        var total = merged.Values.Sum();
        return total > 0 ? merged.Where(kv => kv.Value > 0).ToDictionary(kv => kv.Key, kv => kv.Value / total) : [];
    }

    /// <summary>pool = (1 − share) × pool + share × pmcPool, both normalised, scaled up so weights stay large.</summary>
    private static void Mix(Dictionary<MongoId, double> pool, Dictionary<MongoId, double> pmcPool, double share)
    {
        var total = pool.Values.Sum();
        var mixed = new Dictionary<MongoId, double>();
        foreach (var (tpl, weight) in pool)
        {
            mixed[tpl] = total > 0 ? weight / total * (1 - share) : 0;
        }

        foreach (var (tpl, weight) in pmcPool)
        {
            mixed[tpl] = mixed.GetValueOrDefault(tpl) + weight * (total > 0 ? share : 1);
        }

        pool.Clear();
        foreach (var (tpl, weight) in mixed.Where(kv => kv.Value > 0))
        {
            pool[tpl] = Math.Round(weight * 10000, 3);
        }
    }

    private KarmaLevel Karma(string level)
    {
        return playerScavConfig.KarmaLevel[level];
    }

    private static double Chance(IReadOnlyDictionary<double, double> anchors, double rep)
    {
        return Math.Round(Math.Clamp(Curve.At(anchors, rep), 0, 100), 1);
    }

    private static Dictionary<double, double> WithAiAnchor(Dictionary<double, double> anchors, double aiMean)
    {
        var result = new Dictionary<double, double>(anchors) { [0] = aiMean };
        return result;
    }

    public static double Mean(Dictionary<double, double>? weights)
    {
        var total = weights?.Values.Sum() ?? 0;
        return total > 0 ? weights!.Sum(kv => kv.Key * kv.Value) / total : 0;
    }

    /// <summary>Count weights with the given average: mostly the two nearest counts, with some spread one either side.</summary>
    public static Dictionary<double, double> Spread(double mean)
    {
        var weights = new Dictionary<double, double>();

        void TwoPoint(double m, double share)
        {
            var low = Math.Floor(m);
            var fraction = m - low;
            weights[low] = weights.GetValueOrDefault(low) + share * (1 - fraction);
            if (fraction > 0)
            {
                weights[low + 1] = weights.GetValueOrDefault(low + 1) + share * fraction;
            }
        }

        mean = Math.Max(0, mean);
        if (mean >= 1)
        {
            TwoPoint(mean, 0.7);
            TwoPoint(mean - 1, 0.15);
            TwoPoint(mean + 1, 0.15);
        }
        else
        {
            TwoPoint(mean, 1);
        }

        return weights.Where(kv => kv.Value > 0).ToDictionary(kv => kv.Key, kv => Math.Round(kv.Value * 1000, 3));
    }
}

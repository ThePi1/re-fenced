using ReFenced.Core;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Extensions;
using SPTarkov.Server.Core.Helpers.Items;
using SPTarkov.Server.Core.Helpers.Profile;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Utils;
using SPTarkov.Server.Core.Utils.Cloners;

namespace ReFenced.Stock;

public sealed class RolledOffer
{
    public required List<Item> Items { get; init; }
    public required double Price { get; init; }
    public required OfferMeta Meta { get; init; }
}

/// <summary>Rolls one Fence offer: category, tier, item, quantity, condition, enhancement, FIR and price (design doc, "Rolling one offer").</summary>
[Injectable(InjectionType.Singleton)]
public class OfferRoller(
    ISptLogger<OfferRoller> logger,
    ConfigService configService,
    ItemCatalog catalog,
    ItemHelper itemHelper,
    HandbookHelper handbookHelper,
    RandomUtil randomUtil,
    ICloner cloner
)
{
    private static readonly OfferCategory[] BarterRowCategories =
    [
        OfferCategory.Barter,
        OfferCategory.Provision,
        OfferCategory.Med,
        OfferCategory.Key,
    ];

    private Dictionary<string, double>? _removalChance;

    private Config.OfferConfig Config
    {
        get { return configService.Config.Offers; }
    }

    /// <summary>Rolls a category by the stock shares (Q59, Q60).</summary>
    public OfferCategory RollCategory()
    {
        var shares = configService.Config.Stock.CategoryShares;
        var options = Enum.GetValues<OfferCategory>().Select(c => (c, shares.GetValueOrDefault(c.ToString(), 0))).ToList();
        return Weighted(options);
    }

    public Tier RollTier(double rep)
    {
        var odds = Curve.At(configService.Config.Tiers.Odds, rep);
        return Weighted(Enum.GetValues<Tier>().Select(t => (t, odds[(int)t])).ToList());
    }

    /// <summary>Rolls an offer in <paramref name="category" />, or null when the category has nothing left to offer.</summary>
    public RolledOffer? Roll(OfferCategory category, double rep, ISet<string> takenKeys)
    {
        var tier = RollTier(rep);
        var entry = PickEntry(category, tier, takenKeys);
        if (entry is null)
        {
            return null;
        }

        var items = entry.Preset is not null ? BuildPreset(entry, rep) : BuildLoose(entry);
        var root = items[0];
        root.Upd ??= new Upd();
        root.Upd.StackObjectsCount = Quantity(entry);

        ApplyCondition(items, entry.Tier, rep);
        if (CanBeEnhanced(entry, root))
        {
            TryEnhance(root, entry.Tier);
        }

        // SPT never makes loose rounds FIR, so they never roll it
        var looseRounds = entry.Category == OfferCategory.Ammo && !entry.IsAmmoPack;
        var fir = !looseRounds && randomUtil.GetChance100(FirChance(entry, rep));
        if (fir)
        {
            foreach (var item in items.Where(i => !itemHelper.IsOfBaseclass(i.Template, BaseClasses.AMMO)))
            {
                item.Upd ??= new Upd();
                item.Upd.SpawnedInSession = true;
            }
        }

        var price = BasePrice(items) * Quality(items);
        if (fir)
        {
            price *= Config.FirPriceMult;
        }

        var deal = randomUtil.GetChance100(Curve.At(Config.DealChance, Math.Max(rep, 0)));
        if (deal)
        {
            price *= 1 - DealPercentOff() / 100;
        }

        return new RolledOffer
        {
            Items = items,
            Price = Math.Max(1, Math.Round(price)),
            Meta = new OfferMeta
            {
                Key = entry.Id.ToString(),
                Category = entry.Category,
                Tier = entry.Tier,
                Rep = Math.Round(rep, 3),
                Fir = fir,
                Deal = deal,
            },
        };
    }

    /// <summary>
    ///     An item in the rolled tier that isn't already in stock (Q55), or failing that the nearest tier that has one (filled-in default 7).
    ///     Ammo first picks between packs and loose rounds (Q62).
    /// </summary>
    private CatalogEntry? PickEntry(OfferCategory category, Tier tier, ISet<string> takenKeys)
    {
        bool? wantPack = category == OfferCategory.Ammo ? randomUtil.GetChance100(configService.Config.Stock.AmmoPackPercent) : null;

        foreach (var packFilter in wantPack is null ? new bool?[] { null } : [wantPack, !wantPack])
        {
            foreach (var candidateTier in NearestTiers(tier))
            {
                var options = catalog
                    .Get(category, candidateTier)
                    .Where(e => !takenKeys.Contains(e.Id.ToString()) && (packFilter is null || e.IsAmmoPack == packFilter))
                    .ToList();
                if (options.Count > 0)
                {
                    return randomUtil.GetArrayValue(options);
                }
            }
        }

        return null;
    }

    private static IEnumerable<Tier> NearestTiers(Tier tier)
    {
        yield return tier;
        for (var distance = 1; distance <= 4; distance++)
        {
            var lower = (int)tier - distance;
            var higher = (int)tier + distance;
            if (lower >= 0)
            {
                yield return (Tier)lower;
            }

            if (higher <= 4)
            {
                yield return (Tier)higher;
            }
        }
    }

    private List<Item> BuildLoose(CatalogEntry entry)
    {
        var template = itemHelper.GetItem(entry.Tpl).Value!;
        var items = new List<Item>
        {
            new()
            {
                Id = new MongoId(),
                Template = entry.Tpl,
                ParentId = "hideout",
                SlotId = "hideout",
                Upd = itemHelper.GenerateUpdForItem(template),
            },
        };

        if (entry.IsAmmoPack)
        {
            itemHelper.AddCartridgesToAmmoBox(items, template);
        }

        return items;
    }

    private List<Item> BuildPreset(CatalogEntry entry, double rep)
    {
        var items = cloner.Clone(entry.Preset!.Items)!.ReplaceIDs().ToList();
        var root = items.First(i => string.IsNullOrEmpty(i.ParentId));
        items.Remove(root);
        items.Insert(0, root);

        root.ParentId = "hideout";
        root.SlotId = "hideout";
        root.Upd ??= new Upd();
        root.Upd.SptPresetId = entry.Id;

        // Legendary presets are always complete (Q52)
        if (entry.Tier != Tier.Legendary)
        {
            RemoveParts(items, Curve.At(Config.PartRemovalFactor, rep));
        }

        return items;
    }

    /// <summary>Vanilla's part and plate removal, scaled by rep, with vanilla's two plate bugs fixed (Q52).</summary>
    private void RemoveParts(List<Item> items, double factor)
    {
        if (factor <= 0)
        {
            return;
        }

        _removalChance ??= new Dictionary<string, double>(Config.PartRemovalChance, StringComparer.OrdinalIgnoreCase);

        var toRemove = new HashSet<MongoId>();
        foreach (var item in items.Skip(1))
        {
            if (toRemove.Contains(item.Id) || item.SlotId is null)
            {
                continue;
            }

            var chance = _removalChance.GetValueOrDefault(item.SlotId, 0);
            if (itemHelper.IsRemovablePlateSlot(item.SlotId))
            {
                var plateClass = (int)(itemHelper.GetItem(item.Template).Value?.Properties?.ArmorClass ?? 0);
                var missing = Config.PlateMissingChanceByClass.GetValueOrDefault(plateClass, 0);

                // Removed if either roll hits
                chance = 100 - (100 - chance) * (100 - missing) / 100;
            }

            if (chance > 0 && randomUtil.GetChance100(Math.Min(100, chance * factor)))
            {
                foreach (var removed in items.GetItemWithChildren(item.Id))
                {
                    toRemove.Add(removed.Id);
                }
            }
        }

        items.RemoveAll(i => toRemove.Contains(i.Id));
    }

    private int Quantity(CatalogEntry entry)
    {
        if (entry.Category == OfferCategory.Ammo && !entry.IsAmmoPack)
        {
            var range = Config.AmmoStack[(int)entry.Tier];
            return randomUtil.GetInt(range[0], range[1]);
        }

        if (entry.Category is OfferCategory.Med or OfferCategory.Provision or OfferCategory.Barter)
        {
            var range = entry.Tier switch
            {
                Tier.Common => Config.CommonConsumableCount,
                Tier.Uncommon => Config.UncommonConsumableCount,
                _ => null,
            };
            if (range is not null)
            {
                return randomUtil.GetInt(range[0], range[1]);
            }
        }

        return 1;
    }

    /// <summary>Durability and remaining resource (Q6, Q40, filled-in defaults 1 and 6).</summary>
    private void ApplyCondition(List<Item> items, Tier tier, double rep)
    {
        var full = tier == Tier.Legendary;
        var r = Math.Max(rep, 0);

        foreach (var item in items)
        {
            var template = itemHelper.GetItem(item.Template).Value;
            var props = template?.Properties;
            if (props is null)
            {
                continue;
            }

            item.Upd ??= new Upd();
            var resourcePercent = full ? 100 : RandomPercent(Curve.At(Config.ResourceMin, r));

            if ((props.MaxDurability ?? 0) > 0)
            {
                var isWeapon = itemHelper.IsOfBaseclass(item.Template, BaseClasses.WEAPON);
                var currentMin = Curve.At(isWeapon ? Config.WeaponCurrentMin : Config.ArmorCurrentMin, r);
                var maxMin = Curve.At(isWeapon ? Config.WeaponMaxMin : Config.ArmorMaxMin, r);
                var templateMax = props.MaxDurability!.Value;
                var max = full ? templateMax : templateMax * RandomPercent(maxMin) / 100;
                var current = full ? templateMax : Math.Min(templateMax * RandomPercent(currentMin) / 100, max);
                item.Upd.Repairable = new UpdRepairable { Durability = Math.Round(current, 2), MaxDurability = Math.Round(max, 2) };
            }

            if ((props.MaxHpResource ?? 0) > 0)
            {
                item.Upd.MedKit = new UpdMedKit { HpResource = Math.Max(1, Math.Round(props.MaxHpResource!.Value * resourcePercent / 100)) };
            }
            else if (item.Upd.FoodDrink is not null && (props.MaxResource ?? 0) > 0)
            {
                item.Upd.FoodDrink.HpPercent = Math.Max(1, Math.Round(props.MaxResource!.Value * resourcePercent / 100));
            }
            else if (itemHelper.IsOfBaseclass(item.Template, BaseClasses.KEY) && (props.MaximumNumberOfUsage ?? 0) > 1)
            {
                var maxUses = props.MaximumNumberOfUsage!.Value;
                var usesLeft = Math.Clamp((int)Math.Ceiling(maxUses * resourcePercent / 100), 1, maxUses);
                item.Upd.Key = new UpdKey { NumberOfUsages = maxUses - usesLeft };
            }
            else if (itemHelper.IsOfBaseclass(item.Template, BaseClasses.REPAIR_KITS) && (props.MaxRepairResource ?? 0) > 0)
            {
                item.Upd.RepairKit = new UpdRepairKit { Resource = Math.Max(1, Math.Round(props.MaxRepairResource!.Value * resourcePercent / 100)) };
            }
            else if ((props.MaxResource ?? 0) > 0 && props.FoodUseTime is null)
            {
                var value = Math.Max(1, Math.Round(props.MaxResource!.Value * resourcePercent / 100));
                item.Upd.Resource = new UpdResource { Value = value, UnitsConsumed = props.MaxResource - value };
            }
        }
    }

    /// <summary>Vanilla's wear modifier, ignoring items whose template has no resource to wear (stims have a 0 max HP resource).</summary>
    public double Quality(List<Item> items)
    {
        foreach (var item in items)
        {
            var props = itemHelper.GetItem(item.Template).Value?.Properties;
            if (item.Upd is null || props is null)
            {
                continue;
            }

            if (item.Upd.MedKit is not null && (props.MaxHpResource ?? 0) <= 0)
            {
                item.Upd.MedKit = null;
            }

            if (item.Upd.Repairable is not null && (props.MaxDurability ?? 0) <= 0)
            {
                item.Upd.Repairable = null;
            }

            if (item.Upd.FoodDrink is not null && (props.MaxResource ?? 0) <= 0)
            {
                item.Upd.FoodDrink = null;
            }
        }

        var quality = itemHelper.GetItemQualityModifierForItems(items);
        return double.IsFinite(quality) && quality > 0 ? Math.Min(quality, 1) : 1;
    }

    private double RandomPercent(double min)
    {
        return min >= 100 ? 100 : randomUtil.GetDouble(min, 100);
    }

    private bool CanBeEnhanced(CatalogEntry entry, Item root)
    {
        if ((root.Upd?.Repairable?.MaxDurability ?? 0) <= 0)
        {
            return false;
        }

        if (entry.Category == OfferCategory.WeaponPreset)
        {
            return true;
        }

        return entry.Category == OfferCategory.ArmorPreset
            && itemHelper.IsOfBaseclasses(root.Template, [BaseClasses.ARMOR, BaseClasses.VEST, BaseClasses.HEADWEAR]);
    }

    /// <summary>One repair-kit buff, with tier-based chance and strength (Q25, Q33, Q43).</summary>
    private void TryEnhance(Item root, Tier tier)
    {
        if (!randomUtil.GetChance100(Config.EnhancementChance[(int)tier]))
        {
            return;
        }

        var isWeapon = itemHelper.IsOfBaseclass(root.Template, BaseClasses.WEAPON);
        var buffType = isWeapon
            ? randomUtil.GetChance100(50) ? RepairBuffType.WeaponSpread : RepairBuffType.MalfunctionProtections
            : RepairBuffType.DamageReduction;

        var range = Config.EnhancementRange[(int)tier];
        if (!Config.EnhancementStrength.TryGetValue(range, out var strengths) || !strengths.TryGetValue(buffType.ToString(), out var minMax))
        {
            logger.Warning($"[Re-Fenced] No enhancement strength for {range} {buffType}");
            return;
        }

        var percent = randomUtil.GetDouble(minMax[0], minMax[1]);
        var threshold = randomUtil.GetDouble(Config.EnhancementThresholdPercent[0], Config.EnhancementThresholdPercent[1]);

        // The game only knows Common and Rare; Legendary shows as Rare (Q43)
        root.Upd!.Buff = new UpdBuff
        {
            Rarity = range == "Common" ? "Common" : "Rare",
            BuffType = buffType,
            Value = Math.Round(1 - percent / 100, 4),
            ThresholdDurability = Math.Round(root.Upd.Repairable!.Durability!.Value * threshold / 100, 2),
        };
    }

    private double FirChance(CatalogEntry entry, double rep)
    {
        var barterRow =
            BarterRowCategories.Contains(entry.Category)
            || (entry.Category == OfferCategory.Misc && itemHelper.IsOfBaseclasses(entry.Tpl, [BaseClasses.INFO, BaseClasses.MAP]));
        return Curve.At(barterRow ? Config.FirChanceBarter : Config.FirChanceEquipment, Math.Max(rep, 0));
    }

    /// <summary>The higher of handbook × 1.3 and flea × multiplier, part by part (Q49). Ammo packs count once, not per round.</summary>
    private double BasePrice(List<Item> items)
    {
        var total = 0d;
        var packIds = items.Where(i => itemHelper.IsOfBaseclass(i.Template, BaseClasses.AMMO_BOX)).Select(i => i.Id.ToString()).ToHashSet();
        foreach (var item in items)
        {
            if (item.ParentId is not null && packIds.Contains(item.ParentId))
            {
                continue;
            }

            total += UnitPrice(item.Template);
        }

        return total;
    }

    public double UnitPrice(MongoId tpl)
    {
        return Math.Max(handbookHelper.GetTemplatePrice(tpl) * Config.HandbookMult, catalog.FleaPrice(tpl) * Config.FleaMult);
    }

    private double DealPercentOff()
    {
        var big = randomUtil.GetChance100(100 / Math.Max(1, Config.BigDealOneIn));
        return big
            ? randomUtil.GetDouble(Config.BigDealMinPercentOff, Config.BigDealMaxPercentOff)
            : randomUtil.GetDouble(Config.DealMinPercentOff, Config.DealMaxPercentOff);
    }

    private T Weighted<T>(IReadOnlyList<(T value, double weight)> options)
    {
        var total = options.Sum(o => Math.Max(0, o.weight));
        if (total <= 0)
        {
            return options[0].value;
        }

        var roll = randomUtil.GetDouble(0, total);
        foreach (var (value, weight) in options)
        {
            roll -= Math.Max(0, weight);
            if (roll <= 0)
            {
                return value;
            }
        }

        return options[^1].value;
    }
}

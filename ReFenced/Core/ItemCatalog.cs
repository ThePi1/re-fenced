using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Extensions;
using SPTarkov.Server.Core.Helpers.Items;
using SPTarkov.Server.Core.Helpers.Profile;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Services.Items;
using SPTarkov.Server.Core.Services.Server;

namespace ReFenced.Core;

public enum Tier
{
    Common,
    Uncommon,
    Rare,
    Epic,
    Legendary,
}

/// <summary>The groups items are ranked within (C1, Q4).</summary>
public enum RankGroup
{
    Weapon,
    Armor,
    Rig,
    Backpack,
    WeaponMod,
    Med,
    Provision,
    Barter,
    Key,
    Container,
    Ammo,
    OtherGear,
    Misc,
}

/// <summary>The categories the stock mix is rolled over (Q59).</summary>
public enum OfferCategory
{
    WeaponPreset,
    ArmorPreset,
    Ammo,
    WeaponMod,
    Barter,
    Med,
    Provision,
    RigBackpack,
    OtherGear,
    Key,
    Container,
    Misc,
}

/// <summary>One thing Fence can sell: a loose item template or a preset.</summary>
public sealed class CatalogEntry
{
    /// <summary>Template id, or preset id for presets. Also the duplicate key (Q55).</summary>
    public required MongoId Id { get; init; }

    /// <summary>The root item's template id.</summary>
    public required MongoId Tpl { get; init; }

    public Preset? Preset { get; init; }
    public required RankGroup Group { get; init; }
    public required OfferCategory Category { get; init; }
    public required double Score { get; init; }
    public Tier Tier { get; set; }

    /// <summary>Ammo packs only: the round inside, whose tier the pack takes (Q62).</summary>
    public MongoId? PackRound { get; init; }

    public bool IsAmmoPack
    {
        get { return PackRound is not null; }
    }
}

/// <summary>
///     Builds Re-Fenced's item pool (Q40, Q53, Q64), ranks it within groups (Q4, Q63) and splits it into
///     tiers (Q5, Q51, Q62). Built once after the database and other mods have loaded.
/// </summary>
[Injectable(InjectionType.Singleton)]
public class ItemCatalog(
    ISptLogger<ItemCatalog> logger,
    ConfigService configService,
    TemplateTable templateTable,
    GlobalTable globalTable,
    ItemHelper itemHelper,
    HandbookHelper handbookHelper,
    ItemFilterService itemFilterService,
    SeasonalEventService seasonalEventService
)
{
    // Items the vanilla Fence blacklist names one by one that the design keeps out (Q40):
    // the Unheard items, Sanitar's kit, the AGS and its box, the M32A1 cylinder, the RShG-2,
    // the Sacred Amulet, the PK 100-round box and the mortar signalling device.
    private static readonly HashSet<MongoId> KeepOutIds =
    [
        new("627bce33f21bc425b06ab967"),
        new("5d52cc5ba4b9367408500062"),
        new("5d52d479a4b936793d58c76b"),
        new("5e99711486f7744bfc4af328"),
        new("64d0b40fbe2eed70e254e2d4"),
        new("646372518610c40fc20204e8"),
        new("65ddcc9cfa85b9f17d0dfb07"),
        new("660312cc4d6cdfa6f500c703"),
        new("6655e35b6bc645cb7b059912"),
        new("676bf44c5539167c3603e869"),
    ];

    // Whole classes kept out (Q40): money, secure containers, posters, radios, launchers and inventory internals
    private static readonly MongoId[] KeepOutClasses =
    [
        BaseClasses.MONEY,
        BaseClasses.MOB_CONTAINER,
        BaseClasses.RANDOM_LOOT_CONTAINER,
        BaseClasses.BUILT_IN_INSERTS,
        BaseClasses.FLYER,
        BaseClasses.RADIO_TRANSMITTER,
        BaseClasses.GRENADE_LAUNCHER,
        BaseClasses.ROCKET_LAUNCHER,
        BaseClasses.LAUNCHER,
        BaseClasses.ROCKET,
        BaseClasses.STASH,
        BaseClasses.INVENTORY,
        BaseClasses.POCKETS,
        BaseClasses.SORTING_TABLE,
        BaseClasses.LOOT_CONTAINER,
        BaseClasses.HIDEOUT_AREA_CONTAINER,
        BaseClasses.STATIONARY_CONTAINER,
        BaseClasses.MARK_OF_UNKNOWN,
        BaseClasses.CULTIST_AMULET,
    ];

    // 40 mm grenades and flare cartridges (Q64)
    private static readonly HashSet<string> KeepOutCalibers = ["Caliber40x46", "Caliber40mmRU", "Caliber26x75"];

    private readonly object _buildLock = new();
    private Dictionary<OfferCategory, List<CatalogEntry>[]> _pool = new();
    private Dictionary<MongoId, CatalogEntry> _byId = new();
    private Dictionary<MongoId, Tier> _tierByTpl = new();
    private HashSet<MongoId> _keptOut = [];

    public bool IsBuilt { get; private set; }

    /// <summary>Entries of one category and tier.</summary>
    public IReadOnlyList<CatalogEntry> Get(OfferCategory category, Tier tier)
    {
        EnsureBuilt();
        return _pool.TryGetValue(category, out var tiers) ? tiers[(int)tier] : [];
    }

    public CatalogEntry? GetEntry(MongoId id)
    {
        EnsureBuilt();
        return _byId.GetValueOrDefault(id);
    }

    /// <summary>
    ///     The tier of a template, for weighting Scav gear (Q44): its own entry, or for guns and armour the tier of
    ///     their default preset. Unranked templates (junk, ammo packs of unranked rounds) count as Common.
    /// </summary>
    public Tier TierOf(MongoId tpl)
    {
        EnsureBuilt();
        return _tierByTpl.GetValueOrDefault(tpl, Tier.Common);
    }

    /// <summary>True for templates kept out of the pool, which Scav gear must not gain either (Q44).</summary>
    public bool IsKeptOut(MongoId tpl)
    {
        EnsureBuilt();
        return _keptOut.Contains(tpl);
    }

    public void EnsureBuilt()
    {
        if (IsBuilt)
        {
            return;
        }

        lock (_buildLock)
        {
            if (!IsBuilt)
            {
                Build();
            }
        }
    }

    private void Build()
    {
        var config = configService.Config.Tiers;
        var extraBlacklist = config.ExtraBlacklist.Select(x => new MongoId(x)).ToHashSet();
        var inactiveSeasonal = seasonalEventService.GetInactiveSeasonalEventItems();
        var items = templateTable.Items;

        // Parts of a preset: only the blacklists apply (built-in inserts and unpriced parts are fine)
        bool PartAllowed(MongoId tpl)
        {
            return items.ContainsKey(tpl)
                && !KeepOutIds.Contains(tpl)
                && !extraBlacklist.Contains(tpl)
                && !itemFilterService.IsItemBlacklisted(tpl)
                && !inactiveSeasonal.Contains(tpl);
        }

        bool Allowed(MongoId tpl)
        {
            if (!items.TryGetValue(tpl, out var template) || template.Type != "Item" || template.Properties is null)
            {
                return false;
            }

            if (
                KeepOutIds.Contains(tpl)
                || extraBlacklist.Contains(tpl)
                || itemFilterService.IsItemBlacklisted(tpl)
                || itemFilterService.IsItemRewardBlacklisted(tpl)
                || inactiveSeasonal.Contains(tpl)
                || template.IsQuestItem()
                || itemHelper.IsDogtag(tpl)
                || itemHelper.IsOfBaseclasses(tpl, KeepOutClasses)
            )
            {
                return false;
            }

            if (itemHelper.IsOfBaseclass(tpl, BaseClasses.AMMO) && KeepOutCalibers.Contains(template.Properties.Caliber ?? ""))
            {
                return false;
            }

            if (itemHelper.IsOfBaseclass(tpl, BaseClasses.AMMO_BOX))
            {
                var round = PackRoundOf(template);
                if (round is null || !Allowed(round.Value))
                {
                    return false;
                }
            }

            return handbookHelper.GetTemplatePrice(tpl) > 0 || FleaPrice(tpl) > 0;
        }

        var entries = new List<CatalogEntry>();
        var keptOut = new HashSet<MongoId>();

        // Loose items
        foreach (var (tpl, template) in items)
        {
            if (template.Type != "Item")
            {
                continue;
            }

            if (!Allowed(tpl))
            {
                keptOut.Add(tpl);
                continue;
            }

            var group = LooseGroup(tpl, template);
            if (group is null)
            {
                // Guns, armour and helmets are only sold as presets
                continue;
            }

            var isRound = group == RankGroup.Ammo && itemHelper.IsOfBaseclass(tpl, BaseClasses.AMMO);
            var isPack = group == RankGroup.Ammo && !isRound;
            var score = isRound ? template.Properties!.PenetrationPower ?? 0 : Price(tpl);

            // Junk cut-off: non-ammo items under the threshold leave the pool (Q41)
            if (group != RankGroup.Ammo && score < config.JunkCutoffRoubles)
            {
                continue;
            }

            entries.Add(
                new CatalogEntry
                {
                    Id = tpl,
                    Tpl = tpl,
                    Group = group.Value,
                    Category = CategoryOf(group.Value),
                    Score = score,
                    PackRound = isPack ? PackRoundOf(template) : null,
                }
            );
        }

        // Presets: guns (default and other builds, Q53) and armour, helmets and armoured rigs (Q40)
        foreach (var (presetId, preset) in globalTable.ItemPresets)
        {
            if (preset.Items is null || preset.Items.Count == 0)
            {
                continue;
            }

            var rootTpl = preset.Items[0].Template;
            var isWeapon = itemHelper.IsOfBaseclass(rootTpl, BaseClasses.WEAPON);
            var isArmor = !isWeapon && itemHelper.ArmorItemCanHoldMods(rootTpl);
            if (!isWeapon && !(isArmor && preset.Encyclopedia is not null))
            {
                continue;
            }

            // The gun or armour itself passes the loose-item filters; its parts pass the blacklists (Q53)
            if (!Allowed(rootTpl) || preset.Items.Skip(1).Any(i => !PartAllowed(i.Template)))
            {
                continue;
            }

            entries.Add(
                new CatalogEntry
                {
                    Id = presetId,
                    Tpl = rootTpl,
                    Preset = preset,
                    Group = isWeapon ? RankGroup.Weapon : RankGroup.Armor,
                    Category = isWeapon ? OfferCategory.WeaponPreset : OfferCategory.ArmorPreset,
                    Score = preset.Items.Sum(i => Price(i.Template)),
                }
            );
        }

        // Tiers: bands of each group's ranking (Q5). Ammo packs are left out of the ranking and copy their round (Q62).
        var bands = Cumulative(config.Bands);
        foreach (var group in entries.Where(e => !e.IsAmmoPack).GroupBy(e => e.Group))
        {
            var ranked = group.OrderBy(e => e.Score).ToList();
            for (var i = 0; i < ranked.Count; i++)
            {
                var position = (i + 0.5) / ranked.Count;
                ranked[i].Tier = (Tier)Math.Min(bands.Count(b => position > b), 4);
            }
        }

        var byId = entries.ToDictionary(e => e.Id);
        foreach (var pack in entries.Where(e => e.IsAmmoPack))
        {
            pack.Tier = byId.TryGetValue(pack.PackRound!.Value, out var round) ? round.Tier : Tier.Common;
        }

        foreach (var (id, tierName) in config.Overrides)
        {
            if (byId.TryGetValue(new MongoId(id), out var entry) && Enum.TryParse<Tier>(tierName, true, out var tier))
            {
                entry.Tier = tier;
            }
        }

        // Tier by template for Scav gear: loose entries, then default presets for their root template
        var tierByTpl = entries.Where(e => e.Preset is null).ToDictionary(e => e.Tpl, e => e.Tier);
        foreach (var entry in entries.Where(e => e.Preset?.Encyclopedia is not null))
        {
            tierByTpl.TryAdd(entry.Tpl, entry.Tier);
        }

        _pool = Enum.GetValues<OfferCategory>()
            .ToDictionary(
                c => c,
                c => Enum.GetValues<Tier>().Select(t => entries.Where(e => e.Category == c && e.Tier == t).ToList()).ToArray()
            );
        _byId = byId;
        _tierByTpl = tierByTpl;
        _keptOut = keptOut;
        IsBuilt = true;

        logger.Success(
            $"[Re-Fenced] Item pool: {entries.Count} entries ("
                + string.Join(", ", _pool.Select(kv => $"{kv.Key} {kv.Value.Sum(t => t.Count)}"))
                + ")"
        );
    }

    /// <summary>The flea price, or the handbook price for items without one (Q4).</summary>
    public double Price(MongoId tpl)
    {
        var flea = FleaPrice(tpl);
        return flea > 0 ? flea : handbookHelper.GetTemplatePrice(tpl);
    }

    public double FleaPrice(MongoId tpl)
    {
        return templateTable.Prices.GetValueOrDefault(tpl, 0);
    }

    public static MongoId? PackRoundOf(TemplateItem pack)
    {
        return pack.Properties?.StackSlots?.FirstOrDefault()?.Properties?.Filters?.FirstOrDefault()?.Filter?.FirstOrDefault();
    }

    private RankGroup? LooseGroup(MongoId tpl, TemplateItem template)
    {
        if (itemHelper.IsOfBaseclasses(tpl, [BaseClasses.AMMO, BaseClasses.AMMO_BOX]))
        {
            return RankGroup.Ammo;
        }

        if (itemHelper.IsOfBaseclass(tpl, BaseClasses.WEAPON))
        {
            return null;
        }

        // Hats and caps: headwear with no armour and no slots (Q40). Helmets come as presets.
        if (itemHelper.IsOfBaseclass(tpl, BaseClasses.HEADWEAR))
        {
            var armored = (template.Properties?.ArmorClass ?? 0) > 0 || (template.Properties?.Slots?.Any() ?? false);
            return armored ? null : RankGroup.OtherGear;
        }

        // Armoured rigs have insert or plate slots and come as presets; plain rigs are sold loose
        if (itemHelper.IsOfBaseclass(tpl, BaseClasses.VEST))
        {
            var armored = (template.Properties?.ArmorClass ?? 0) > 0 || (template.Properties?.Slots?.Any() ?? false);
            return armored ? null : RankGroup.Rig;
        }

        if (itemHelper.IsOfBaseclass(tpl, BaseClasses.ARMOR))
        {
            return null;
        }

        if (itemHelper.IsOfBaseclass(tpl, BaseClasses.BACKPACK))
        {
            return RankGroup.Backpack;
        }

        if (
            itemHelper.IsOfBaseclasses(
                tpl,
                [BaseClasses.ARMOR_PLATE, BaseClasses.HEADPHONES, BaseClasses.VISORS, BaseClasses.FACE_COVER, BaseClasses.ARM_BAND]
            )
        )
        {
            return RankGroup.OtherGear;
        }

        if (itemHelper.IsOfBaseclass(tpl, BaseClasses.MOD))
        {
            return RankGroup.WeaponMod;
        }

        if (itemHelper.IsOfBaseclass(tpl, BaseClasses.MEDS))
        {
            return RankGroup.Med;
        }

        if (itemHelper.IsOfBaseclass(tpl, BaseClasses.FOOD_DRINK))
        {
            return RankGroup.Provision;
        }

        if (itemHelper.IsOfBaseclass(tpl, BaseClasses.KEY))
        {
            return RankGroup.Key;
        }

        if (itemHelper.IsOfBaseclasses(tpl, [BaseClasses.SIMPLE_CONTAINER, BaseClasses.LOCKABLE_CONTAINER]))
        {
            return RankGroup.Container;
        }

        if (itemHelper.IsOfBaseclass(tpl, BaseClasses.BARTER_ITEM))
        {
            return RankGroup.Barter;
        }

        // Info items, maps, special equipment, melee, throwables, repair kits and anything else
        return RankGroup.Misc;
    }

    private static OfferCategory CategoryOf(RankGroup group)
    {
        return group switch
        {
            RankGroup.Weapon => OfferCategory.WeaponPreset,
            RankGroup.Armor => OfferCategory.ArmorPreset,
            RankGroup.Ammo => OfferCategory.Ammo,
            RankGroup.WeaponMod => OfferCategory.WeaponMod,
            RankGroup.Barter => OfferCategory.Barter,
            RankGroup.Med => OfferCategory.Med,
            RankGroup.Provision => OfferCategory.Provision,
            RankGroup.Rig or RankGroup.Backpack => OfferCategory.RigBackpack,
            RankGroup.OtherGear => OfferCategory.OtherGear,
            RankGroup.Key => OfferCategory.Key,
            RankGroup.Container => OfferCategory.Container,
            _ => OfferCategory.Misc,
        };
    }

    /// <summary>Turns band widths (40, 30, 15, 10, 5) into upper bounds (0.4, 0.7, 0.85, 0.95).</summary>
    private static double[] Cumulative(double[] bands)
    {
        var total = bands.Sum();
        var running = 0d;
        return bands.Take(bands.Length - 1).Select(b => (running += b) / total).ToArray();
    }
}

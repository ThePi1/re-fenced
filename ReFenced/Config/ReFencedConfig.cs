namespace ReFenced.Config;

// Every number in docs/design.md, as a config default. Curves are keyed by rep and read with Curve.At:
// values change linearly between keys and hold flat beyond the first and last key.
// The Q tags point to the design question that set each value.

public record ReFencedConfig
{
    public TierConfig Tiers { get; set; } = new();
    public StockConfig Stock { get; set; } = new();
    public OfferConfig Offers { get; set; } = new();
    public RepConfig Rep { get; set; } = new();
    public FenceLevelConfig FenceLevels { get; set; } = new();
    public ScavConfig Scav { get; set; } = new();
    public MilestoneConfig Milestones { get; set; } = new();

    /// <summary>Write extra detail to the server log (stock generation, rep maths).</summary>
    public bool Debug { get; set; }
}

public record TierConfig
{
    /// <summary>Share of each ranking group in each tier, Common to Legendary (Q5).</summary>
    public double[] Bands { get; set; } = [40, 30, 15, 10, 5];

    /// <summary>Tier odds by rep, Common to Legendary (Q5, Q42).</summary>
    public Dictionary<double, double[]> Odds { get; set; } =
        new()
        {
            [-7] = [80, 15, 4, 1, 0],
            [0] = [60, 25, 10, 4, 1],
            [6] = [35, 30, 20, 10, 5],
            [15] = [25, 30, 25, 13, 7],
        };

    /// <summary>Non-ammo items whose flea price is below this are left out of the pool (Q41).</summary>
    public double JunkCutoffRoubles { get; set; } = 3500;

    /// <summary>Force an item (template id or preset id) into a tier: Common, Uncommon, Rare, Epic or Legendary (Q4).</summary>
    public Dictionary<string, string> Overrides { get; set; } = new();

    /// <summary>Extra template ids to keep out of the pool and Scav gear.</summary>
    public List<string> ExtraBlacklist { get; set; } = [];
}

public record StockConfig
{
    /// <summary>Offers in stock by rep, not counting items you sold (Q24).</summary>
    public Dictionary<double, double> Size { get; set; } = new() { [-7] = 25, [0] = 50, [6] = 100, [15] = 150 };

    /// <summary>Minutes between refreshes by rep (Q13, Q45).</summary>
    public Dictionary<double, double> RefreshMinutes { get; set; } = new() { [-7] = 15, [0] = 10, [6] = 5, [15] = 3 };

    /// <summary>Share of offers replaced at each refresh, in percent (Q13).</summary>
    public double RefreshPercent { get; set; } = 20;

    /// <summary>At most this many missed refreshes are caught up when a player comes back.</summary>
    public int MaxCatchUpRefreshes { get; set; } = 10;

    /// <summary>Weight of each category for new offers (Q59). A category's chance is its weight over the total; they needn't sum to 100.</summary>
    public Dictionary<string, double> CategoryShares { get; set; } =
        new()
        {
            ["WeaponPreset"] = 9,
            ["ArmorPreset"] = 6,
            ["Ammo"] = 12,
            ["WeaponMod"] = 20,
            ["Barter"] = 15,
            ["Med"] = 10,
            ["Provision"] = 5,
            ["RigBackpack"] = 6,
            ["OtherGear"] = 7,
            ["Key"] = 5,
            ["Container"] = 0.1, // Q59 said 2, but cases felt too common in play (D9)
            ["Misc"] = 3,
        };

    /// <summary>Share of ammo offers that are ammo packs, in percent (Q62).</summary>
    public double AmmoPackPercent { get; set; } = 25;
}

public record OfferConfig
{
    /// <summary>Normal price: the higher of handbook × HandbookMult and flea × FleaMult (Q49).</summary>
    public double HandbookMult { get; set; } = 1.3;

    public double FleaMult { get; set; } = 1.0;

    /// <summary>Price multiplier for FIR offers (Q22).</summary>
    public double FirPriceMult { get; set; } = 1.2;

    /// <summary>FIR chance in percent for barter items, provisions, meds, keys, info items and maps (Q22).</summary>
    public Dictionary<double, double> FirChanceBarter { get; set; } = new() { [0] = 5, [6] = 20, [15] = 35 };

    /// <summary>FIR chance in percent for everything else (Q22).</summary>
    public Dictionary<double, double> FirChanceEquipment { get; set; } = new() { [0] = 0, [6] = 3, [15] = 10 };

    /// <summary>Chance in percent that an offer is a deal (Q23).</summary>
    public Dictionary<double, double> DealChance { get; set; } = new() { [0] = 5, [6] = 12, [15] = 20 };

    public double DealMinPercentOff { get; set; } = 10;
    public double DealMaxPercentOff { get; set; } = 35;

    /// <summary>One deal in this many is a big deal (Q23).</summary>
    public double BigDealOneIn { get; set; } = 20;

    public double BigDealMinPercentOff { get; set; } = 50;
    public double BigDealMaxPercentOff { get; set; } = 60;

    /// <summary>Lowest current durability of weapons in percent; max durability uses the next curve (Q6).</summary>
    public Dictionary<double, double> WeaponCurrentMin { get; set; } = new() { [0] = 70, [6] = 85, [15] = 100 };

    public Dictionary<double, double> WeaponMaxMin { get; set; } = new() { [0] = 95, [6] = 98, [15] = 100 };
    public Dictionary<double, double> ArmorCurrentMin { get; set; } = new() { [0] = 75, [6] = 85, [15] = 100 };
    public Dictionary<double, double> ArmorMaxMin { get; set; } = new() { [0] = 92, [6] = 98, [15] = 100 };

    /// <summary>Lowest remaining resource of meds, food, drink, keys, repair kits and fuel, in percent (Q6, Q40).</summary>
    public Dictionary<double, double> ResourceMin { get; set; } = new() { [0] = 50, [6] = 75, [15] = 100 };

    /// <summary>Multiplier on vanilla's chance to remove each preset part (Q52).</summary>
    public Dictionary<double, double> PartRemovalFactor { get; set; } = new() { [-7] = 1.25, [0] = 1, [6] = 0.5, [15] = 0 };

    /// <summary>Vanilla's removal chances in percent by slot id, matched case-insensitively (Q52).</summary>
    public Dictionary<string, double> PartRemovalChance { get; set; } =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["mod_scope"] = 70,
            ["mod_magazine"] = 50,
            ["mod_sight_rear"] = 20,
            ["mod_sight_front"] = 20,
            ["mod_muzzle"] = 40,
            ["mod_pistol_grip"] = 5,
            ["mod_stock"] = 5,
            ["mod_handguard"] = 10,
            ["mod_barrel"] = 5,
            ["mod_stock_000"] = 10,
            ["mod_tactical_2"] = 35,
            ["mod_foregrip"] = 20,
            ["mod_mount"] = 40,
            ["mod_reciever"] = 5,
            ["mod_charge"] = 5,
            ["mod_mount_000"] = 20,
            ["mod_mount_002"] = 20,
            ["mod_mount_003"] = 20,
            ["mod_mount_004"] = 20,
            ["mod_tactical"] = 40,
            ["mod_tactical_000"] = 40,
            ["mod_tactical_001"] = 40,
            ["mod_tactical_002"] = 40,
            ["mod_tactical_003"] = 40,
            ["front_plate"] = 25,
            ["back_plate"] = 75,
            ["left_side_plate"] = 75,
            ["right_side_plate"] = 75,
        };

    /// <summary>Vanilla's chance in percent that a plate slot of an armour of this class is empty, before the rep factor (Q52).</summary>
    public Dictionary<int, double> PlateMissingChanceByClass { get; set; } = new() { [3] = 5, [4] = 25, [5] = 75, [6] = 90 };

    /// <summary>Chance in percent that a weapon, body armour or helmet offer has an enhancement, by tier (Q43).</summary>
    public double[] EnhancementChance { get; set; } = [5, 10, 20, 35, 60];

    /// <summary>Which strength range each tier uses: Common, Rare or Legendary (Q43).</summary>
    public string[] EnhancementRange { get; set; } = ["Common", "Common", "Rare", "Rare", "Legendary"];

    /// <summary>Enhancement strength in percent, by range and bonus (Q25, Q43).</summary>
    public Dictionary<string, Dictionary<string, double[]>> EnhancementStrength { get; set; } =
        new()
        {
            ["Common"] = new() { ["WeaponSpread"] = [1, 10], ["MalfunctionProtections"] = [4, 6], ["DamageReduction"] = [2, 10] },
            ["Rare"] = new() { ["WeaponSpread"] = [10, 20], ["MalfunctionProtections"] = [10, 25], ["DamageReduction"] = [10, 20] },
            ["Legendary"] = new() { ["WeaponSpread"] = [20, 30], ["MalfunctionProtections"] = [25, 35], ["DamageReduction"] = [20, 25] },
        };

    /// <summary>The buff switches off below this share of the item's durability when rolled, in percent (Q33).</summary>
    public double[] EnhancementThresholdPercent { get; set; } = [75, 90];

    /// <summary>Units per offer for Common and Uncommon consumables (Q54).</summary>
    public int[] CommonConsumableCount { get; set; } = [1, 3];

    public int[] UncommonConsumableCount { get; set; } = [1, 2];

    /// <summary>Loose rounds per offer by tier, Common to Legendary (Q8).</summary>
    public int[][] AmmoStack { get; set; } = [[120, 300], [95, 240], [70, 180], [45, 120], [20, 60]];
}

public record RepConfig
{
    public double SurvivalGain { get; set; } = 0.01;

    /// <summary>Rep for each PMC killed as a Scav (Q17).</summary>
    public double PmcKillGain { get; set; } = 0.01;

    /// <summary>Most rep one Scav raid can earn, "Sell all" included (Q17).</summary>
    public double PerRaidCap { get; set; } = 0.15;

    /// <summary>Rep for what Fence pays on "Sell all": roubles threshold → rep (Q17).</summary>
    public Dictionary<double, double> SalesBuckets { get; set; } =
        new()
        {
            [0] = 0,
            [100_000] = 0.01,
            [200_000] = 0.02,
            [400_000] = 0.04,
            [800_001] = 0.05,
        };

    /// <summary>Every gain is multiplied by this, by rep (Q16).</summary>
    public Dictionary<double, double> GainMultiplier { get; set; } = new() { [6] = 1, [10] = 0.5, [15] = 0.25 };

    public double CarExtractBaseGain { get; set; } = 0.05;
    public double CoopExtractBaseGain { get; set; } = 0.06;

    /// <summary>Apply the top-level kill penalties at every whole level from this rep up (Q39).</summary>
    public double LevelFloorPenaltiesFrom { get; set; } = 6;
}

public record FenceLevelConfig
{
    /// <summary>Add Fence levels up to this number, copied from level 6 and scaled (Q36, Q45).</summary>
    public int MaxLevel { get; set; } = 15;

    public double ExitsAtMax { get; set; } = 8;

    /// <summary>The client divides sell prices by this: 0.7 means Fence pays 43% more than base.</summary>
    public double PriceModifierAtMax { get; set; } = 0.7;

    public double ScavCaseTimeAtMax { get; set; } = 0.3;
    public double CarExtractPriceAtMax { get; set; } = 0.1;
    public double PaidExitCostAtMax { get; set; } = 0.25;
    public double[] DeliveryGridAtMax { get; set; } = [8, 6];
    public double[] TransitGridAtMax { get; set; } = [6, 6];

    /// <summary>Scav cooldown multiplier at the top level (Q38).</summary>
    public double ScavCooldownAtMax { get; set; } = 0.25;
}

public record ScavConfig
{
    /// <summary>Scavs can pick Labs from this rep (Q11).</summary>
    public double LabsMinRep { get; set; } = 4;

    /// <summary>Price of the first reroll before a raid, in roubles (Q27).</summary>
    public Dictionary<double, double> RerollCost { get; set; } = new() { [0] = 50_000, [6] = 25_000, [15] = 10_000 };

    public double RerollCooldownMinutes { get; set; } = 10;

    /// <summary>Fixed equipment chances in percent by rep, for the slots the design table lists (Q44).</summary>
    public Dictionary<string, Dictionary<double, double>> EquipmentChance { get; set; } =
        new()
        {
            ["ArmorVest"] = new() { [-7] = 3, [0] = 18, [6] = 88, [15] = 100 },
            ["Headwear"] = new() { [-7] = 50, [0] = 70, [6] = 96, [15] = 100 },
            ["Backpack"] = new() { [-7] = 34, [0] = 64, [6] = 100, [15] = 100 },
            ["Holster"] = new() { [-7] = 0, [0] = 8, [6] = 73, [15] = 90 },
        };

    /// <summary>
    ///     Other slots and weapon attachment slots: the AI Scav value at rep 0, vanilla's rep-6 bonus at 6,
    ///     this many times that bonus at 15, and the AI Scav value minus ModPenaltyAtMin at −7 (Q44).
    /// </summary>
    public double BonusScaleAtMax { get; set; } = 1.3;

    public double ModPenaltyAtMin { get; set; } = 20;

    /// <summary>Average item counts at −7, 6 and 15; rep 0 is always the AI Scav's own average (Q44).</summary>
    public Dictionary<string, Dictionary<double, double>> AverageCount { get; set; } =
        new()
        {
            ["Healing"] = new() { [-7] = 0.3, [6] = 2.7, [15] = 4 },
            // Painkillers follow the healing row
            ["Drugs"] = new() { [-7] = 0.3, [6] = 2.7, [15] = 4 },
            ["Stims"] = new() { [-7] = 0, [6] = 2.7, [15] = 4 },
            ["Magazines"] = new() { [-7] = 1, [6] = 3.8, [15] = 4.5 },
            ["Grenades"] = new() { [-7] = 0, [6] = 3.7, [15] = 4 },
            ["Loot"] = new() { [-7] = 2, [6] = 8, [15] = 12 },
        };

    /// <summary>Share of each slot's picks that come from the PMC gear lists, in percent (Q44).</summary>
    public Dictionary<double, double> PmcGearPercent { get; set; } = new() { [0] = 0, [6] = 25, [15] = 50 };

    /// <summary>Chance in percent of each bonus item by rep (Q44).</summary>
    public Dictionary<string, Dictionary<double, double>> BonusItems { get; set; } =
        new()
        {
            // Labs access card
            ["5c94bbff86f7747ee735c08f"] = new() { [0] = 0, [6] = 27, [15] = 40 },
            // Red flare
            ["62178c4d4ecf221597654e3d"] = new() { [0] = 0, [6] = 23, [15] = 35 },
            // Rusted bloody key
            ["64d4b23dc1b37504b41ac2b6"] = new() { [0] = 0, [6] = 3, [15] = 5 },
        };
}

public record MilestoneConfig
{
    /// <summary>Send a message the first time a player reaches a whole level, and the first time they drop below one (Q48).</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Extra text for reaching a level (Q28).</summary>
    public Dictionary<int, string> Unlocks { get; set; } =
        new()
        {
            [-5] = "My Scavs won't shoot you on sight any more, and the BTR driver will take your money again.",
            [0] = "Your Scav now gears up like any other Scav.",
            [4] = "You can take a Scav into the Labs. No keycard needed.",
            [6] = "My bosses won't shoot you, and Scavs will back you up. But kill one of mine unprovoked and you lose everything above your level.",
        };

    /// <summary>Extra text for dropping below a level.</summary>
    public Dictionary<int, string> Losses { get; set; } =
        new()
        {
            [-5] = "My Scavs will shoot you on sight, and the BTR driver won't deal with you.",
            [0] = "Your Scav gears up worse than an AI Scav now.",
            [4] = "No more Scav runs into the Labs.",
            [6] = "My bosses will shoot you again, and Scavs won't back you up.",
        };
}

using ReFenced.Core;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Extensions;
using SPTarkov.Server.Core.Helpers.Items;
using SPTarkov.Server.Core.Helpers.Profile;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Utils;
using SPTarkov.Server.Core.Utils.Cloners;

namespace ReFenced.Stock;

/// <summary>
///     Each player's own Fence stock (design doc, "The stock"). The stock is kept in the player's save file and
///     refreshed lazily: whenever it's read, any refreshes that fell due since the last read are applied first.
/// </summary>
[Injectable(InjectionType.Singleton)]
public class FenceStockService(
    ISptLogger<FenceStockService> logger,
    ConfigService configService,
    PlayerStore store,
    OfferRoller roller,
    ItemCatalog catalog,
    ProfileHelper profileHelper,
    ItemHelper itemHelper,
    HandbookHelper handbookHelper,
    TimeUtil timeUtil,
    RandomUtil randomUtil,
    ICloner cloner
)
{
    /// <summary>Set by <see cref="ReFencedLoader" />; the static Harmony patches read it from here.</summary>
    public static FenceStockService Instance { get; internal set; } = null!;

    /// <summary>The stock as the trader screen shows it.</summary>
    public TraderAssort GetAssort(MongoId sessionId, PmcData? pmc = null)
    {
        return store.Use(
            sessionId,
            state =>
            {
                var stock = Fresh(state, Rep(sessionId, pmc));
                var assort = cloner.Clone(stock.Assort)!;
                assort.NextResupply = stock.NextRefresh;
                return assort;
            }
        );
    }

    public int GetOfferCount(MongoId sessionId)
    {
        return store.Use(sessionId, state => Fresh(state, Rep(sessionId)).Offers.Count);
    }

    public OfferMeta? GetMeta(MongoId sessionId, MongoId assortId)
    {
        return store.Use(sessionId, state => state.Stock?.Offers.GetValueOrDefault(assortId.ToString()));
    }

    /// <summary>A purchase: lower the offer's quantity, or remove it when it's all bought.</summary>
    public void AmendOrRemove(MongoId sessionId, MongoId assortId, int count)
    {
        store.Use(
            sessionId,
            state =>
            {
                var stock = state.Stock;
                var root = stock?.Assort.Items.FirstOrDefault(i => i.Id == assortId);
                if (stock is null || root is null)
                {
                    logger.Warning($"[Re-Fenced] Bought offer {assortId} isn't in {sessionId}'s stock");
                    return;
                }

                var left = (root.Upd?.StackObjectsCount ?? 1) - count;
                if (left > 0)
                {
                    root.Upd!.StackObjectsCount = left;
                }
                else
                {
                    RemoveOffer(stock, assortId);
                }

                state.Dirty = true;
            }
        );
    }

    /// <summary>
    ///     An item sold on the trade screen goes on top of the seller's stock (Q57): vanilla price, every part counted,
    ///     lowered for wear, never a deal, FIR removed.
    /// </summary>
    public void AddSoldItem(MongoId sessionId, IEnumerable<Item> inventory, Item mainItem)
    {
        var items = cloner.Clone(inventory.GetItemWithChildren(mainItem.Id))!;
        var root = items.First(i => i.Id == mainItem.Id);
        items.Remove(root);
        items.Insert(0, root);

        var price = SoldPrice(items) * roller.Quality(items);

        // New ids for every part, so the offer never shares an id with an item in a profile
        itemHelper.ReparentItemAndChildren(root, items);
        items.RemapRootItemId();
        root.ParentId = "hideout";
        root.SlotId = "hideout";
        root.Location = null;
        foreach (var item in items)
        {
            if (item.Upd?.SpawnedInSession is not null)
            {
                item.Upd.SpawnedInSession = false;
            }
        }

        root.Upd ??= new Upd();
        root.Upd.StackObjectsCount ??= 1;

        var entry = catalog.GetEntry(root.Template);
        var meta = new OfferMeta
        {
            Key = root.Template.ToString(),
            Category = entry?.Category ?? OfferCategory.Misc,
            Tier = catalog.TierOf(root.Template),
            Rep = Math.Round(Rep(sessionId), 3),
            SoldBack = true,
        };

        store.Use(
            sessionId,
            state =>
            {
                var stock = Fresh(state, Rep(sessionId));
                AddOffer(stock, items, Math.Max(1, Math.Round(price)), meta);
                state.Dirty = true;
            }
        );
    }

    /// <summary>Drops a player's stock so the next read rolls a new one (debug command, rep resets).</summary>
    public void Reset(MongoId sessionId)
    {
        store.Use(
            sessionId,
            state =>
            {
                state.Stock = null;
                state.Dirty = true;
            }
        );
    }

    /// <summary>A stock rolled at <paramref name="rep" /> for no player, for the debug self-test.</summary>
    public FenceStock Sample(double rep)
    {
        var stock = new FenceStock();
        Fill(stock, rep);
        return stock;
    }

    public double Rep(MongoId sessionId, PmcData? pmc = null)
    {
        pmc ??= profileHelper.GetPmcProfile(sessionId);
        if (pmc?.TradersInfo is not null && pmc.TradersInfo.TryGetValue(Traders.FENCE, out var info))
        {
            return info.Standing ?? 0;
        }

        return 0;
    }

    /// <summary>The player's stock with every refresh that fell due applied (Q13, Q58).</summary>
    private FenceStock Fresh(PlayerState state, double rep)
    {
        var config = configService.Config.Stock;
        var now = timeUtil.GetTimeStamp();

        if (state.Stock is null)
        {
            state.Stock = new FenceStock();
            Fill(state.Stock, rep);
            state.Stock.NextRefresh = now + IntervalSeconds(rep);
            state.Dirty = true;

            if (configService.Config.Debug)
            {
                logger.Info($"[Re-Fenced] New stock at rep {rep:0.00}: {state.Stock.Offers.Count} offers");
            }

            return state.Stock;
        }

        var stock = state.Stock;
        var refreshes = 0;
        while (now >= stock.NextRefresh && refreshes < config.MaxCatchUpRefreshes)
        {
            Refresh(stock, rep);
            stock.NextRefresh += IntervalSeconds(rep);
            refreshes++;
        }

        if (now >= stock.NextRefresh)
        {
            // Away longer than the catch-up limit: the next refresh is one interval from now
            stock.NextRefresh = now + IntervalSeconds(rep);
        }

        if (refreshes > 0)
        {
            state.Dirty = true;
        }

        return stock;
    }

    /// <summary>Replaces a share of the stock at random, sold items included, then tops it up to the stock size (Q13, Q57).</summary>
    private void Refresh(FenceStock stock, double rep)
    {
        var offerIds = stock.Offers.Keys.ToList();
        var toRemove = (int)Math.Round(offerIds.Count * configService.Config.Stock.RefreshPercent / 100);
        if (offerIds.Count > 0)
        {
            toRemove = Math.Max(toRemove, 1);
        }

        foreach (var id in randomUtil.DrawRandomFromList(offerIds, toRemove, false))
        {
            RemoveOffer(stock, new MongoId(id));
        }

        Fill(stock, rep);
    }

    /// <summary>Rolls new offers until the rolled offers (not sold items) reach the stock size (Q24). Adds none if the stock is already over it.</summary>
    private void Fill(FenceStock stock, double rep)
    {
        var target = (int)Math.Round(Curve.At(configService.Config.Stock.Size, rep));
        var taken = stock.Offers.Values.Where(m => !m.SoldBack).Select(m => m.Key).ToHashSet();
        var rolled = stock.Offers.Values.Count(m => !m.SoldBack);
        var failures = 0;

        while (rolled < target && failures < 50)
        {
            var offer = roller.Roll(roller.RollCategory(), rep, taken);
            if (offer is null)
            {
                // That category has nothing left that isn't already in stock
                failures++;
                continue;
            }

            AddOffer(stock, offer.Items, offer.Price, offer.Meta);
            taken.Add(offer.Meta.Key);
            rolled++;
        }
    }

    private static void AddOffer(FenceStock stock, List<Item> items, double price, OfferMeta meta)
    {
        var rootId = items[0].Id;
        stock.Assort.Items.AddRange(items);
        stock.Assort.BarterScheme[rootId] = [[new BarterScheme { Count = price, Template = Money.ROUBLES }]];
        stock.Assort.LoyalLevelItems[rootId] = 1;
        stock.Offers[rootId.ToString()] = meta;
    }

    private static void RemoveOffer(FenceStock stock, MongoId rootId)
    {
        var ids = stock.Assort.Items.GetItemWithChildren(rootId).Select(i => i.Id).ToHashSet();
        stock.Assort.Items.RemoveAll(i => ids.Contains(i.Id));
        stock.Assort.BarterScheme.Remove(rootId);
        stock.Assort.LoyalLevelItems.Remove(rootId);
        stock.Offers.Remove(rootId.ToString());
    }

    private long IntervalSeconds(double rep)
    {
        return Math.Max(30, (long)Math.Round(Curve.At(configService.Config.Stock.RefreshMinutes, rep) * 60));
    }

    /// <summary>Vanilla's buyback price, handbook × 1.3, but counting every part, not just the root (an ammo box counts its rounds only).</summary>
    private double SoldPrice(List<Item> items)
    {
        var root = items[0];
        var rootIsAmmoBox = itemHelper.IsOfBaseclass(root.Template, BaseClasses.AMMO_BOX);
        var total = 0d;
        foreach (var item in items)
        {
            if (item == root)
            {
                if (!rootIsAmmoBox)
                {
                    total += handbookHelper.GetTemplatePrice(item.Template);
                }

                continue;
            }

            total += handbookHelper.GetTemplatePrice(item.Template) * (item.Upd?.StackObjectsCount ?? 1);
        }

        return total * configService.Config.Offers.HandbookMult;
    }
}

using System.Collections.Concurrent;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Helpers.Items;
using SPTarkov.Server.Core.Helpers.Profile;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Spt.Config;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Services.Commerce;
using SPTarkov.Server.Core.Services.Locales;
using SPTarkov.Server.Core.Utils;
using SPTarkov.Server.Core.Utils.Cloners;

namespace ReFenced;

/// <summary>
///     Gives every player their own <see cref="FenceService" /> instance, so each has their own stock.
///     <para>
///         The server's own singleton is kept only as the restock clock: the vanilla timer in
///         <c>TraderController.Update</c> still regenerates it, and every regeneration marks all
///         players' stock as stale. A player's stock is then regenerated the next time they use Fence,
///         so everyone restocks at the same moment and players who never open Fence cost nothing.
///     </para>
/// </summary>
[Injectable(InjectionType.Singleton)]
public class PlayerFenceRegistry(
    FenceService sharedFence,
    ISptLogger<PlayerFenceRegistry> logger,
    ISptLogger<FenceService> fenceLogger,
    GlobalTable globalTable,
    TradersTable traderTable,
    TimeUtil timeUtil,
    RandomUtil randomUtil,
    HandbookHelper handbookHelper,
    ItemHelper itemHelper,
    PresetHelper presetHelper,
    ServerLocalisationService localisationService,
    TraderConfig traderConfig,
    ICloner cloner
)
{
    /// <summary>Set by <see cref="ReFencedLoader" /> before the patches are enabled; the patches are static and read it from here.</summary>
    public static PlayerFenceRegistry Instance { get; internal set; } = null!;

    private readonly ConcurrentDictionary<MongoId, PlayerFence> _fences = new();

    /// <summary>Bumped each time the shared Fence restocks. A player whose stock is from an older generation gets new stock.</summary>
    private long _restockGeneration;

    /// <summary>
    ///     True when a call on <paramref name="instance" /> should go to a player's own Fence instead.
    ///     That is when it's the server's shared Fence and we know which player is asking.
    /// </summary>
    public bool ShouldForward(FenceService instance, MongoId? fallbackSessionId, out MongoId sessionId)
    {
        sessionId = default;

        if (!ReferenceEquals(instance, sharedFence))
        {
            // Already a player's own instance: run the vanilla code on it
            return false;
        }

        var player = FencePlayerContext.Current ?? fallbackSessionId;
        if (player is null)
        {
            // No player (server start, the restock timer, flea code): leave it on the shared instance
            return false;
        }

        sessionId = player.Value;
        return true;
    }

    public T Run<T>(MongoId sessionId, Func<FenceService, T> action)
    {
        var fence = _fences.GetOrAdd(sessionId, CreatePlayerFence);
        lock (fence.Lock)
        {
            RestockIfStale(sessionId, fence);
            return action(fence.Service);
        }
    }

    public void Run(MongoId sessionId, Action<FenceService> action)
    {
        Run(
            sessionId,
            fence =>
            {
                action(fence);
                return true;
            }
        );
    }

    /// <summary>Called when the shared Fence regenerates its stock (server start and the vanilla restock timer).</summary>
    public void OnSharedRestock(FenceService instance)
    {
        if (ReferenceEquals(instance, sharedFence))
        {
            Interlocked.Increment(ref _restockGeneration);
        }
    }

    private PlayerFence CreatePlayerFence(MongoId sessionId)
    {
        var service = new FenceService(
            fenceLogger,
            globalTable,
            traderTable,
            timeUtil,
            randomUtil,
            handbookHelper,
            itemHelper,
            presetHelper,
            localisationService,
            traderConfig,
            cloner
        );

        // Generation -1 forces stock to be generated on first use
        return new PlayerFence(service);
    }

    private void RestockIfStale(MongoId sessionId, PlayerFence fence)
    {
        var current = Interlocked.Read(ref _restockGeneration);
        if (fence.Generation == current)
        {
            return;
        }

        fence.Service.GenerateFenceAssorts();
        fence.Generation = current;

        logger.Debug($"[Re-Fenced] Generated Fence stock for {sessionId} ({fence.Service.GetOfferCount()} items)");
    }

    private sealed class PlayerFence(FenceService service)
    {
        public FenceService Service { get; } = service;
        public object Lock { get; } = new();
        public long Generation { get; set; } = -1;
    }
}

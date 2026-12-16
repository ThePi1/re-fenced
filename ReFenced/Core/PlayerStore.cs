using System.Collections.Concurrent;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Utils;

namespace ReFenced.Core;

/// <summary>Everything Re-Fenced keeps per profile, saved as <c>data/&lt;profile id&gt;.json</c> in the mod folder (Q48).</summary>
public class PlayerState
{
    public FenceStock? Stock { get; set; }
    public MilestoneState Milestones { get; set; } = new();
    public RerollState Reroll { get; set; } = new();
    public RepReport? LastRaid { get; set; }
    public RepReport? LastSale { get; set; }

    /// <summary>Set by code that changed the state, so <see cref="PlayerStore.Use{T}" /> saves it.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool Dirty { get; set; }
}

public class FenceStock
{
    public TraderAssort Assort { get; set; } = new() { Items = [], BarterScheme = new(), LoyalLevelItems = new() };

    /// <summary>Per offer, keyed by the root item's id.</summary>
    public Dictionary<string, OfferMeta> Offers { get; set; } = new();

    public long NextRefresh { get; set; }
}

public class OfferMeta
{
    /// <summary>Template id, or preset id for presets: two offers never share it (Q55).</summary>
    public string Key { get; set; } = "";

    public OfferCategory Category { get; set; }
    public Tier Tier { get; set; }

    /// <summary>The rep the offer was rolled at (Q58).</summary>
    public double Rep { get; set; }

    public bool Fir { get; set; }
    public bool Deal { get; set; }

    /// <summary>An item the player sold to Fence: outside the stock size and the duplicate rule (Q57).</summary>
    public bool SoldBack { get; set; }
}

public class MilestoneState
{
    public bool Initialised { get; set; }
    public HashSet<int> Reached { get; set; } = [];
    public HashSet<int> Lost { get; set; } = [];
}

public class RerollState
{
    public long LastRerollAt { get; set; }

    /// <summary>Rerolls since the last Scav raid, for the doubling price (Q27).</summary>
    public int RerollsSinceRaid { get; set; }
}

/// <summary>A rep change Re-Fenced worked out, for the client's corrected breakdown and messages (Q20, Q32).</summary>
public class RepReport
{
    public long Time { get; set; }
    public double Before { get; set; }
    public double After { get; set; }

    /// <summary>Rep gained by the raid so far, after the multiplier and cap, for the "Sell all" cap (Q17).</summary>
    public double GainSoFar { get; set; }

    /// <summary>Each line of the breakdown: source → rep, after Re-Fenced's rules.</summary>
    public Dictionary<string, double> Lines { get; set; } = new();

    public double Roubles { get; set; }
}

[Injectable(InjectionType.Singleton)]
public class PlayerStore(ConfigService configService, JsonUtil jsonUtil, ISptLogger<PlayerStore> logger)
{
    private readonly ConcurrentDictionary<MongoId, Entry> _entries = new();

    private string DataFolder
    {
        get { return System.IO.Path.Combine(configService.ModFolder, "data"); }
    }

    /// <summary>
    ///     Runs <paramref name="action" /> on the player's state under their lock, then saves it if
    ///     <paramref name="save" /> is set or the action marked the state dirty.
    /// </summary>
    public T Use<T>(MongoId sessionId, Func<PlayerState, T> action, bool save = false)
    {
        var entry = _entries.GetOrAdd(sessionId, Load);
        lock (entry)
        {
            var result = action(entry.State);
            if (save || entry.State.Dirty)
            {
                entry.State.Dirty = false;
                Save(sessionId, entry.State);
            }

            return result;
        }
    }

    public void Use(MongoId sessionId, Action<PlayerState> action, bool save = false)
    {
        Use(
            sessionId,
            state =>
            {
                action(state);
                return true;
            },
            save
        );
    }

    private Entry Load(MongoId sessionId)
    {
        var path = PathFor(sessionId);
        try
        {
            if (File.Exists(path))
            {
                return new Entry(jsonUtil.Deserialize<PlayerState>(File.ReadAllText(path)) ?? new PlayerState());
            }
        }
        catch (Exception e)
        {
            // A broken file only costs the player their current stock and milestone flags
            logger.Error($"[Re-Fenced] Couldn't read {path}, starting fresh: {e.Message}");
        }

        return new Entry(new PlayerState());
    }

    private void Save(MongoId sessionId, PlayerState state)
    {
        var path = PathFor(sessionId);
        try
        {
            Directory.CreateDirectory(DataFolder);
            var temp = path + ".tmp";
            File.WriteAllText(temp, jsonUtil.Serialize(state));
            File.Move(temp, path, true);
        }
        catch (Exception e)
        {
            logger.Error($"[Re-Fenced] Couldn't save {path}: {e.Message}");
        }
    }

    private string PathFor(MongoId sessionId)
    {
        return System.IO.Path.Combine(DataFolder, $"{sessionId}.json");
    }

    private sealed class Entry(PlayerState state)
    {
        public PlayerState State { get; } = state;
    }
}

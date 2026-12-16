using ReFenced.Core;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Extensions;
using SPTarkov.Server.Core.Helpers.Profile;
using SPTarkov.Server.Core.Helpers.Traders;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Match;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Spt.Config;
using SPTarkov.Server.Core.Servers;
using SPTarkov.Server.Core.Utils;

namespace ReFenced.Rep;

/// <summary>One raid's end, followed from the start of <c>EndLocalRaidAsync</c> to the end.</summary>
public sealed class RaidRepContext
{
    private static readonly AsyncLocal<RaidRepContext?> _current = new();

    public static RaidRepContext? Current
    {
        get { return _current.Value; }
        set { _current.Value = value; }
    }

    public required MongoId SessionId { get; init; }
    public required EndLocalRaidRequestData Request { get; init; }
    public required double Before { get; init; }
    public required bool IsScavRaid { get; init; }

    /// <summary>The car or co-op extract gain, recorded by the extract patch before the multiplier and cap.</summary>
    public double ExtractGain { get; set; }

    public bool Processed { get; set; }
    public RaidRepContext? Previous { get; init; }
}

/// <summary>
///     Re-Fenced's rep rules (design doc, "Rep"). The server redoes each raid's rep from the client's per-source
///     counters: gains are multiplied by the diminishing factor and capped per raid, penalties pass through.
/// </summary>
[Injectable(InjectionType.Singleton)]
public class RepService(
    ISptLogger<RepService> logger,
    ConfigService configService,
    PlayerStore store,
    MilestoneService milestones,
    ProfileHelper profileHelper,
    TraderHelper traderHelper,
    TraderConfig traderConfig,
    SaveServer saveServer,
    TimeUtil timeUtil
)
{
    public static RepService Instance { get; internal set; } = null!;

    private static readonly HashSet<string> PmcRoles = ["pmcbear", "pmcusec"];

    public RaidRepContext Begin(MongoId sessionId, EndLocalRaidRequestData request)
    {
        var serverDetails = request.ServerId?.Split(".") ?? [];
        var isPmc = serverDetails.Length > 1 && serverDetails[1].Contains("pmc", StringComparison.OrdinalIgnoreCase);
        var context = new RaidRepContext
        {
            SessionId = sessionId,
            Request = request,
            Before = Standing(profileHelper.GetPmcProfile(sessionId)),
            IsScavRaid = !isPmc,
            Previous = RaidRepContext.Current,
        };

        RaidRepContext.Current = context;
        return context;
    }

    /// <summary>Runs after the original method's task: applies the rules if nothing did yet, then saves again.</summary>
    public async Task FinishAsync(Task original, RaidRepContext context)
    {
        await original;

        if (context.Processed)
        {
            return;
        }

        Process(context);
        await saveServer.SaveProfileAsync(context.SessionId);
    }

    /// <summary>Works out the raid's rep and writes it to both profiles. Runs once per raid.</summary>
    public void Process(RaidRepContext context)
    {
        if (context.Processed)
        {
            return;
        }

        context.Processed = true;
        var config = configService.Config.Rep;
        var pmc = profileHelper.GetPmcProfile(context.SessionId);
        var postRaid = context.Request.Results?.Profile;
        if (pmc is null || postRaid is null)
        {
            return;
        }

        var gains = new Dictionary<string, double>();
        var losses = new Dictionary<string, double>();
        foreach (var (source, value) in FenceCounters(postRaid))
        {
            if (value > 0)
            {
                gains[source] = value;
            }
            else if (value < 0)
            {
                losses[source] = value;
            }
        }

        if (context.IsScavRaid)
        {
            if (context.Request.Results!.IsPlayerSurvived())
            {
                gains["Survived"] = config.SurvivalGain;
            }

            var pmcKills = postRaid.Stats?.Eft?.Victims?.Count(v => PmcRoles.Contains(v.Role?.ToLowerInvariant() ?? "")) ?? 0;
            if (pmcKills > 0)
            {
                gains["PmcKill"] = pmcKills * config.PmcKillGain;
            }
        }

        if (context.ExtractGain > 0)
        {
            gains["Extract"] = context.ExtractGain;
        }

        var before = context.Before;
        var rawGain = gains.Values.Sum();
        var gain = Math.Min(rawGain * Curve.At(config.GainMultiplier, before), config.PerRaidCap);
        var loss = losses.Values.Sum();
        var after = Clamp(before + gain + loss);

        var scale = rawGain > 0 ? gain / rawGain : 0;
        var report = new RepReport
        {
            Time = timeUtil.GetTimeStamp(),
            Before = before,
            After = after,
            GainSoFar = gain,
            Lines = gains.ToDictionary(kv => kv.Key, kv => Math.Round(kv.Value * scale, 4)),
        };
        foreach (var (source, value) in losses)
        {
            report.Lines[source] = Math.Round(value, 4);
        }

        SetStanding(context.SessionId, pmc, after);
        store.Use(
            context.SessionId,
            state =>
            {
                state.LastRaid = report;
                if (context.IsScavRaid)
                {
                    state.Reroll.RerollsSinceRaid = 0;
                }

                state.Dirty = true;
            }
        );
        milestones.Check(context.SessionId, before, after);

        if (configService.Config.Debug)
        {
            logger.Info(
                $"[Re-Fenced] Raid rep for {context.SessionId}: {before:0.000} -> {after:0.000} ("
                    + string.Join(", ", report.Lines.Select(kv => $"{kv.Key} {kv.Value:+0.000;-0.000}"))
                    + $", raw gain {rawGain:0.000})"
            );
        }
    }

    /// <summary>"Sell all" after a Scav raid: rep by what Fence pays, within what's left of that raid's cap (Q17, Q31).</summary>
    public RepReport? ApplySale(MongoId sessionId, double roubles)
    {
        var config = configService.Config.Rep;
        var pmc = profileHelper.GetPmcProfile(sessionId);
        if (pmc is null)
        {
            return null;
        }

        var before = Standing(pmc);
        var report = store.Use(
            sessionId,
            state =>
            {
                var raidGain = state.LastRaid?.GainSoFar ?? 0;
                var room = Math.Max(0, config.PerRaidCap - raidGain);
                var gain = Math.Min(Curve.Step(config.SalesBuckets, roubles) * Curve.At(config.GainMultiplier, before), room);
                var sale = new RepReport
                {
                    Time = timeUtil.GetTimeStamp(),
                    Before = before,
                    After = Clamp(before + gain),
                    GainSoFar = raidGain + gain,
                    Roubles = roubles,
                    Lines = new Dictionary<string, double> { ["Sale"] = Math.Round(gain, 4) },
                };

                if (state.LastRaid is not null)
                {
                    state.LastRaid.GainSoFar = sale.GainSoFar;
                }

                state.LastSale = sale;
                state.Dirty = true;
                return sale;
            }
        );

        SetStanding(sessionId, pmc, report.After);
        milestones.Check(sessionId, before, report.After);
        return report;
    }

    /// <summary>The car and co-op extract gain: base ÷ uses of that extract, at least 0.01 (Q17).</summary>
    public double ExtractGain(double baseGain, double extractCount)
    {
        return Math.Max(baseGain / Math.Max(extractCount, 1), 0.01);
    }

    public static double Standing(PmcData? pmc)
    {
        return pmc?.TradersInfo is not null && pmc.TradersInfo.TryGetValue(Traders.FENCE, out var info) ? info.Standing ?? 0 : 0;
    }

    private void SetStanding(MongoId sessionId, PmcData pmc, double standing)
    {
        if (pmc.TradersInfo?.TryGetValue(Traders.FENCE, out var info) != true)
        {
            return;
        }

        info!.Standing = Math.Round(standing, 4);
        traderHelper.LevelUp(Traders.FENCE, pmc);
        info.LoyaltyLevel = Math.Max(info.LoyaltyLevel ?? 1, 1);

        var scav = profileHelper.GetScavProfile(sessionId);
        if (scav?.TradersInfo is not null && scav.TradersInfo.TryGetValue(Traders.FENCE, out var scavInfo) && !ReferenceEquals(scavInfo, info))
        {
            scavInfo.Standing = info.Standing;
            scavInfo.LoyaltyLevel = info.LoyaltyLevel;
        }
    }

    private double Clamp(double standing)
    {
        return Math.Clamp(standing, traderConfig.Fence.PlayerRepMin, traderConfig.Fence.PlayerRepMax);
    }

    /// <summary>The raid's Fence standing changes by source, from the client's session counters (stored × 10,000).</summary>
    private static Dictionary<string, double> FenceCounters(PmcData postRaid)
    {
        var result = new Dictionary<string, double>();
        var items = postRaid.Stats?.Eft?.SessionCounters?.Items;
        if (items is null)
        {
            return result;
        }

        foreach (var counter in items)
        {
            if (counter.Key is null || !counter.Key.Contains("FenceStanding") || counter.Key.Count != 2)
            {
                continue;
            }

            var source = counter.Key.First(k => k != "FenceStanding");
            result[source] = result.GetValueOrDefault(source) + (counter.Value ?? 0) / 10000d;
        }

        return result;
    }
}

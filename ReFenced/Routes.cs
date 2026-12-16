using ReFenced.Core;
using ReFenced.Rep;
using ReFenced.Scav;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.DI.Routing;
using SPTarkov.Server.Core.Helpers.Profile;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Request;
using SPTarkov.Server.Core.Utils;

namespace ReFenced;

/// <summary>Routes the client part reads: rep breakdowns and reroll prices.</summary>
[Injectable(TypePriority = OnLoadOrder.Routers + 1)]
public class ReFencedStaticRouter(
    JsonUtil jsonUtil,
    TimeUtil timeUtil,
    ConfigService configService,
    PlayerStore store,
    RerollService rerollService,
    ProfileHelper profileHelper
)
    : StaticRouter(
        jsonUtil,
        [
            new RouteAction<EmptyRequestData>(
                "/refenced/rep/last-raid",
                (url, info, sessionId, output, cancellationToken) =>
                    ValueTask.FromResult(Report(jsonUtil, timeUtil, store.Use(sessionId, state => state.LastRaid)))
            ),
            new RouteAction<EmptyRequestData>(
                "/refenced/rep/last-sale",
                (url, info, sessionId, output, cancellationToken) =>
                    ValueTask.FromResult(Report(jsonUtil, timeUtil, store.Use(sessionId, state => state.LastSale)))
            ),
            new RouteAction<EmptyRequestData>(
                "/refenced/client-config",
                (url, info, sessionId, output, cancellationToken) =>
                    ValueTask.FromResult(
                        jsonUtil.Serialize(new ClientConfig { LevelFloorPenaltiesFrom = configService.Config.Rep.LevelFloorPenaltiesFrom })
                            ?? "{}"
                    )
            ),
            new RouteAction<EmptyRequestData>(
                "/refenced/scav/reroll-info",
                (url, info, sessionId, output, cancellationToken) =>
                    ValueTask.FromResult(jsonUtil.Serialize(rerollService.Info(sessionId)) ?? "null")
            ),
            new RouteAction<EmptyRequestData>(
                "/refenced/rep/standing",
                (url, info, sessionId, output, cancellationToken) =>
                    ValueTask.FromResult(jsonUtil.Serialize(new { Rep = RepService.Standing(profileHelper.GetPmcProfile(sessionId)) }) ?? "null")
            ),
        ]
    )
{
    /// <summary>The report with its age, so the client can tell a report for this raid from an old one.</summary>
    private static string Report(JsonUtil jsonUtil, TimeUtil timeUtil, RepReport? report) =>
        jsonUtil.Serialize(new ReportResponse { AgeSeconds = report is null ? -1 : timeUtil.GetTimeStamp() - report.Time, Report = report })
        ?? "{}";
}

public record ReportResponse
{
    public long AgeSeconds { get; init; }
    public RepReport? Report { get; init; }
}

public record ClientConfig
{
    public double LevelFloorPenaltiesFrom { get; init; }
}

/// <summary>The reroll is an inventory action, so the client applies the payment like any other purchase.</summary>
public record RerollScavRequestData : BaseInteractionRequestData;

[Injectable(TypePriority = OnLoadOrder.Routers + 1)]
public sealed class ReFencedItemEventRouter(RerollService rerollService)
    : ItemEventRouter([
        new ItemRouteAction<RerollScavRequestData>(
            RerollService.Action,
            (url, pmcData, body, sessionId, output, cancellationToken) =>
                ValueTask.FromResult(rerollService.Reroll(pmcData, sessionId, output))
        ),
    ]) { }

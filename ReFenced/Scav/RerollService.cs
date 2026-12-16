using ReFenced.Core;
using ReFenced.Rep;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Generators.Bot;
using SPTarkov.Server.Core.Helpers.Profile;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.ItemEvent;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Services.Commerce;
using SPTarkov.Server.Core.Utils;

namespace ReFenced.Scav;

public record RerollInfo
{
    public double Cost { get; init; }
    public long CooldownSeconds { get; init; }
    public double Rep { get; init; }
}

/// <summary>Rerolling the player Scav for roubles (Q27).</summary>
[Injectable(InjectionType.Singleton)]
public class RerollService(
    ISptLogger<RerollService> logger,
    ConfigService configService,
    PlayerStore store,
    ProfileHelper profileHelper,
    PlayerScavGenerator playerScavGenerator,
    PaymentService paymentService,
    HttpResponseUtil httpResponseUtil,
    TimeUtil timeUtil
)
{
    public const string Action = "ReFencedRerollScav";

    public RerollInfo Info(MongoId sessionId)
    {
        var rep = RepService.Standing(profileHelper.GetPmcProfile(sessionId));
        return store.Use(
            sessionId,
            state => new RerollInfo
            {
                Cost = Cost(rep, state.Reroll.RerollsSinceRaid),
                CooldownSeconds = CooldownLeft(state),
                Rep = rep,
            }
        );
    }

    /// <summary>Takes the roubles and builds a new Scav, keeping the Scav cooldown as it was.</summary>
    public ItemEventRouterResponse Reroll(PmcData pmcData, MongoId sessionId, ItemEventRouterResponse output)
    {
        var rep = RepService.Standing(pmcData);
        var (cost, cooldown) = store.Use(sessionId, state => (Cost(rep, state.Reroll.RerollsSinceRaid), CooldownLeft(state)));

        if (cooldown > 0)
        {
            return httpResponseUtil.AppendErrorToOutput(
                output,
                $"Fence needs {cooldown / 60}:{cooldown % 60:00} more before he can find you another Scav.",
                BackendErrorCodes.UnknownTradingError
            );
        }

        var warningsBefore = output.Warnings?.Count ?? 0;
        paymentService.AddPaymentToOutput(pmcData, Money.ROUBLES, cost, sessionId, output, null);
        if ((output.Warnings?.Count ?? 0) > warningsBefore)
        {
            return output;
        }

        var scavBefore = profileHelper.GetScavProfile(sessionId);
        var lockTime = scavBefore?.Info?.SavageLockTime;

        var scav = playerScavGenerator.Generate(sessionId);
        if (scav.Info is not null)
        {
            // A reroll neither starts a new cooldown nor ends the running one
            scav.Info.SavageLockTime = lockTime;
        }

        store.Use(
            sessionId,
            state =>
            {
                state.Reroll.LastRerollAt = timeUtil.GetTimeStamp();
                state.Reroll.RerollsSinceRaid++;
                state.Dirty = true;
            }
        );

        logger.Info($"[Re-Fenced] Rerolled Scav for {sessionId} for {cost:N0} roubles");
        return output;
    }

    private double Cost(double rep, int rerollsSinceRaid)
    {
        var first = Curve.At(configService.Config.Scav.RerollCost, Math.Max(rep, 0));
        return Math.Round(first * Math.Pow(2, rerollsSinceRaid));
    }

    private long CooldownLeft(PlayerState state)
    {
        var cooldown = (long)(configService.Config.Scav.RerollCooldownMinutes * 60);
        return Math.Max(0, state.Reroll.LastRerollAt + cooldown - timeUtil.GetTimeStamp());
    }
}

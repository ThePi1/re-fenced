using ReFenced.Core;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Services.Commerce;

namespace ReFenced.Rep;

/// <summary>Fence messages the first time a player reaches a whole level, and the first time they drop below one (Q48).</summary>
[Injectable(InjectionType.Singleton)]
public class MilestoneService(ConfigService configService, PlayerStore store, MailSendService mailSendService)
{
    private const int MinLevel = -7;

    /// <summary>A profile seen for the first time counts every level at or below its rep as reached (Q48).</summary>
    public void Initialise(MongoId sessionId, double rep)
    {
        store.Use(
            sessionId,
            state =>
            {
                if (state.Milestones.Initialised)
                {
                    return;
                }

                for (var level = MinLevel; level <= Math.Floor(rep); level++)
                {
                    state.Milestones.Reached.Add(level);
                }

                state.Milestones.Initialised = true;
                state.Dirty = true;
            }
        );
    }

    public void Check(MongoId sessionId, double before, double after)
    {
        var config = configService.Config.Milestones;
        if (!config.Enabled)
        {
            return;
        }

        Initialise(sessionId, before);

        var messages = store.Use(
            sessionId,
            state =>
            {
                var result = new List<string>();
                var maxLevel = configService.Config.FenceLevels.MaxLevel;

                // Levels crossed going up
                for (var level = (int)Math.Floor(before) + 1; level <= Math.Min(Math.Floor(after), maxLevel); level++)
                {
                    if (state.Milestones.Reached.Add(level))
                    {
                        result.Add(ReachedText(level));
                    }
                }

                // Levels dropped below going down
                for (var level = (int)Math.Floor(before); level > Math.Floor(after) && level > MinLevel; level--)
                {
                    if (state.Milestones.Lost.Add(level))
                    {
                        result.Add(LostText(level));
                    }
                }

                if (result.Count > 0)
                {
                    state.Dirty = true;
                }

                return result;
            }
        );

        foreach (var message in messages)
        {
            mailSendService.SendDirectNpcMessageToPlayer(sessionId, Traders.FENCE, MessageType.NpcTraderMessage, message, null);
        }
    }

    private string ReachedText(int level)
    {
        var text = $"Fence level {level}. Better prices, more stock, better Scavs.";
        if (configService.Config.Milestones.Unlocks.TryGetValue(level, out var unlock))
        {
            text += " " + unlock;
        }

        return text;
    }

    private string LostText(int level)
    {
        var text = $"You've dropped below Fence level {level}.";
        if (configService.Config.Milestones.Losses.TryGetValue(level, out var loss))
        {
            text += " " + loss;
        }

        return text;
    }
}

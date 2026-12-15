using SPTarkov.Server.Core.Models.Common;

namespace ReFenced;

/// <summary>
///     The session ID of the player whose request is being handled.
///     Most <c>FenceService</c> methods don't take a player, so the patches on the request
///     entry points (buy, sell, examine, get assort) store it here for the Fence patches to read.
/// </summary>
public static class FencePlayerContext
{
    private static readonly AsyncLocal<MongoId?> _current = new();

    public static MongoId? Current
    {
        get { return _current.Value; }
    }

    /// <summary>Sets the current player and returns the previous one, to hand back to <see cref="Exit" />.</summary>
    public static MongoId? Enter(MongoId sessionId)
    {
        var previous = _current.Value;
        _current.Value = sessionId;
        return previous;
    }

    public static void Exit(MongoId? previous)
    {
        _current.Value = previous;
    }
}

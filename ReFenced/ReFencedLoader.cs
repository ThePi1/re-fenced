using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Reflection.Patching;
using SPTarkov.Server.Core.DI;

namespace ReFenced;

/// <summary>Enables this mod's Harmony patches. Runs at Preload, before the server generates Fence's stock.</summary>
[Injectable(TypePriority = OnLoadOrder.Preload)]
public class ReFencedLoader(PlayerFenceRegistry registry, IEnumerable<IRuntimePatch> patches, ISptLogger<ReFencedLoader> logger)
    : IOnLoad
{
    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        PlayerFenceRegistry.Instance = registry;
        var count = EnablePatches(patches);

        logger.Success($"[Re-Fenced] Loaded: each player gets their own Fence stock ({count} patches)");
        return Task.CompletedTask;
    }

    /// <summary>
    ///     Enables the patches defined in this assembly. <see cref="AbstractPatch.Enable" /> only acts when
    ///     called from the patch's own assembly, so this must stay in ReFenced.dll.
    /// </summary>
    internal static int EnablePatches(IEnumerable<IRuntimePatch> patches)
    {
        var count = 0;
        foreach (var patch in patches)
        {
            if (patch.GetType().Assembly != typeof(ReFencedLoader).Assembly)
            {
                continue;
            }

            patch.Enable();
            count++;
        }

        return count;
    }
}

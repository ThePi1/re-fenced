using System.Reflection;
using ReFenced.Config;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Helpers.Server;
using SPTarkov.Server.Core.Utils;

namespace ReFenced.Core;

/// <summary>Loads <c>config/config.json</c> from the mod folder, writing the defaults there if it's missing.</summary>
[Injectable(InjectionType.Singleton)]
public class ConfigService(ModHelper modHelper, JsonUtil jsonUtil, ISptLogger<ConfigService> logger)
{
    private ReFencedConfig? _config;

    public string ModFolder { get; } = modHelper.GetAbsolutePathToModFolder(Assembly.GetExecutingAssembly());

    public ReFencedConfig Config
    {
        get { return _config ??= Load(); }
    }

    private ReFencedConfig Load()
    {
        var path = Path.Combine(ModFolder, "config", "config.json");
        try
        {
            if (File.Exists(path))
            {
                var loaded = jsonUtil.Deserialize<ReFencedConfig>(File.ReadAllText(path));
                if (loaded is not null)
                {
                    return loaded;
                }

                logger.Warning($"[Re-Fenced] {path} is empty; using defaults");
                return new ReFencedConfig();
            }

            var defaults = new ReFencedConfig();
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, jsonUtil.Serialize(defaults, true));
            logger.Info($"[Re-Fenced] Wrote default config to {path}");
            return defaults;
        }
        catch (Exception e)
        {
            logger.Error($"[Re-Fenced] Couldn't read {path}, using defaults: {e.Message}");
            return new ReFencedConfig();
        }
    }
}

using SPTarkov.Server.Core.Models.Spt.Mod;

namespace ReFenced;

public record ModMetadata : IModMetadata
{
    public string ModGuid { get; init; } = "com.thepi1.refenced";
    public string Name { get; init; } = "Re-Fenced";
    public string Author { get; init; } = "ThePi1";
    public List<string>? Contributors { get; init; }
    public SemanticVersioning.Version Version { get; init; } = new("0.1.0");

    // Must match the SPTushonka.* NuGet version in ReFenced.csproj
    public SemanticVersioning.Range SptVersion { get; init; } = new("~4.1.6");

    public List<string>? Incompatibilities { get; init; }
    public Dictionary<string, SemanticVersioning.Range>? ModDependencies { get; init; }
    public string? Url { get; init; }

    // Placeholder: pick the licence you want before publishing
    public string License { get; init; } = "MIT";

    public bool HasPrepatcher { get; init; } = false;
}

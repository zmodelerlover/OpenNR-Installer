namespace AmdNr.Core;

public sealed partial class PayloadPins
{
    /// <summary>Every OptiScaler DLL published, by hash. One of this project's that is not here may be the only copy of
    /// somebody's own build: an install or uninstall that takes it leaves a copy in the backup folder.</summary>
    public IReadOnlySet<string> OptiScalerBuilds { get; init; } = new HashSet<string>();
}

public sealed partial class PayloadManifest
{
    /// <summary>The OptiScaler versions a player can pick: <see cref="Offered"/> without the retired ones. The
    /// top-level pin stays in the manifest for the old apps that read it, but not in the menu.</summary>
    public IReadOnlyList<ComponentRelease> OptiScalerMenu() =>
        Offered(OptiScalerComponent).Where(r => AddonReleases.Version(r.Version) >= OldestOptiScaler).ToList();

    /// <summary>Every OptiScaler DLL this list publishes, of any version, by hash (<see cref="PayloadPins.OptiScalerBuilds"/>).</summary>
    private HashSet<string> OptiScalerBuilds() =>
        (Releases?.GetValueOrDefault(OptiScalerComponent) ?? []).Select(r => r.Components).Append(Components)
            .SelectMany(c => new[] { OptiScalerComponent, OptiX86Component }.Where(c.ContainsKey).SelectMany(n => c[n].Installed))
            .Where(f => f.RelativePath == Work.OptiScalerDllPayload || f.RelativePath.StartsWith(Work.OptiX86Payload, StringComparison.Ordinal))
            .Select(f => Engine.Lower(f.Sha256)).ToHashSet(StringComparer.OrdinalIgnoreCase);

    private static readonly Version OldestOptiScaler = new(0, 5, 5);
}

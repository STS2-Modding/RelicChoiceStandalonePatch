using System.Security.Cryptography;
using MegaCrit.Sts2.Core.Modding;

namespace RelicChoiceStandalonePatch;

/// <summary>A MOD build whose own code was checked to run without the MOD named in <see cref="Waived"/>.</summary>
internal sealed record Target(string ModId, string Version, string DllName, string[] DllSha256, string Waived);

internal enum Verdict
{
    /// <summary>Not a MOD this patch knows.</summary>
    NotTarget,
    /// <summary>The MOD does not declare the dependency (an older build, say): nothing to do.</summary>
    NoDependency,
    /// <summary>The MOD that would be waived is installed, real or not: the game's own check is left alone.</summary>
    WaivedModPresent,
    /// <summary>A version that was not checked.</summary>
    UnknownVersion,
    /// <summary>The right version number, but the DLL is not one that was checked.</summary>
    UnknownBuild,
    /// <summary>Checked: the dependency may be dropped.</summary>
    Waive,
}

internal static class Policy
{
    /// <summary>
    /// Allow-list. A build is listed only after its use of the waived MOD was read in the code: it reaches it only
    /// after finding an assembly of that name already loaded, and falls back to ModConfig otherwise.
    /// </summary>
    internal static Target[] Targets { get; set; } =
    [
        new("RelicRewardChoice", "1.8.3", "RelicRewardChoice.dll",
            ["48a0b5902016531b323965d216755be515a5bb060c914b14fe2165c5cdb7d6ce"], "STS2ModManager"),
    ];

    internal static string Sha256(string file)
    {
        using var stream = File.OpenRead(file);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }

    internal static Verdict Decide(Mod mod, IEnumerable<Mod> all, Func<string, bool>? assemblyLoaded = null)
    {
        var manifest = mod.manifest;
        var target = manifest?.id == null ? null : Targets.FirstOrDefault(t => t.ModId == manifest.id);
        if (target == null) return Verdict.NotTarget;
        if (manifest!.dependencies == null || !manifest.dependencies.Any(d => d.id == target.Waived)) return Verdict.NoDependency;
        if (all.Any(other => other.manifest?.id == target.Waived) || (assemblyLoaded ?? AssemblyLoaded)(target.Waived))
            return Verdict.WaivedModPresent;
        if (manifest.version != target.Version) return Verdict.UnknownVersion;
        try
        {
            string dll = Path.Combine(mod.path ?? "", target.DllName);
            return File.Exists(dll) && target.DllSha256.Contains(Sha256(dll)) ? Verdict.Waive : Verdict.UnknownBuild;
        }
        catch (Exception) { return Verdict.UnknownBuild; }
    }

    private static bool AssemblyLoaded(string name) =>
        AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetName().Name == name);

    /// <summary>Drops the waived dependency from the MOD's manifest in memory; nothing on disk changes.</summary>
    internal static List<ModDependency> Waive(Mod mod)
    {
        var target = Targets.First(t => t.ModId == mod.manifest!.id);
        var removed = mod.manifest!.dependencies!.Where(d => d.id == target.Waived).ToList();
        mod.manifest.dependencies!.RemoveAll(d => d.id == target.Waived);
        return removed;
    }

    /// <summary>Called just before the game loads a MOD, so a MOD that comes after this patch in the load order loads normally.</summary>
    internal static void Before(Mod mod, IReadOnlyList<Mod> all, Action<string> log)
    {
        var verdict = Decide(mod, all);
        if (verdict is not (Verdict.NotTarget or Verdict.NoDependency)) log(Describe(mod, verdict));
        if (verdict == Verdict.Waive) Waive(mod);
    }

    /// <summary>
    /// A MOD that came before this patch in the load order has already failed on the missing dependency. Load it now,
    /// and then the MODs that failed only because it was missing. Returns the ids loaded.
    /// </summary>
    internal static List<string> Recover(IReadOnlyList<Mod> all, Action<Mod> load, Action<string> log)
    {
        var recovered = new List<string>();
        foreach (var mod in all.Where(m => m.state == ModLoadState.Failed).ToList())
            if (Decide(mod, all) == Verdict.Waive && OthersLoaded(mod, all, null))
                if (Retry(mod, all, load, log, waive: true)) recovered.Add(mod.manifest!.id!);
        for (bool progress = recovered.Count > 0; progress;)
        {
            progress = false;
            foreach (var mod in all.Where(m => m.state == ModLoadState.Failed).ToList())
                if (mod.manifest?.dependencies?.Any(d => recovered.Contains(d.id)) == true && OthersLoaded(mod, all, null)
                    && Retry(mod, all, load, log, waive: false))
                {
                    recovered.Add(mod.manifest.id!);
                    progress = true;
                }
        }
        return recovered;
    }

    private static bool OthersLoaded(Mod mod, IReadOnlyList<Mod> all, string? except)
    {
        var target = Targets.FirstOrDefault(t => t.ModId == mod.manifest?.id);
        return mod.manifest!.dependencies!.All(d => d.id == (except ?? target?.Waived) ||
            all.Any(other => other.manifest?.id == d.id && other.state == ModLoadState.Loaded));
    }

    private static bool Retry(Mod mod, IReadOnlyList<Mod> all, Action<Mod> load, Action<string> log, bool waive)
    {
        string id = mod.manifest!.id!;
        mod.errors ??= [];
        var errors = mod.errors.ToList();
        var removed = waive ? Waive(mod) : [];
        mod.state = ModLoadState.None;
        mod.errors.Clear();
        try { load(mod); }
        catch (Exception e) { log($"loading {id} again failed: {e.GetType().Name}: {e.Message}"); }
        if (mod.state == ModLoadState.Loaded)
        {
            log($"{id} was loaded after this patch: it came earlier in the load order than this patch");
            return true;
        }
        mod.state = ModLoadState.Failed;
        mod.errors.Clear();
        mod.errors.AddRange(errors);
        mod.manifest.dependencies!.AddRange(removed);
        log($"{id} could not be loaded again; left as the game had it");
        return false;
    }

    internal static string Describe(Mod mod, Verdict verdict) => verdict switch
    {
        Verdict.Waive => $"{mod.manifest!.id} {mod.manifest.version}: checked build, not waiting for STS2ModManager",
        Verdict.WaivedModPresent => $"{mod.manifest!.id}: STS2ModManager is installed, nothing changed",
        Verdict.UnknownVersion => $"{mod.manifest!.id} {mod.manifest.version}: not a checked version, nothing changed",
        Verdict.UnknownBuild => $"{mod.manifest!.id} {mod.manifest.version}: the DLL is not a checked build, nothing changed",
        _ => $"{mod.manifest?.id}: nothing to do ({verdict})",
    };
}

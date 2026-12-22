using System.Reflection;
using System.Runtime.Loader;
using HarmonyLib;
using MegaCrit.Sts2.Core.Modding;
using RelicChoiceStandalonePatch;

// The game's own assemblies are not copied beside the test: they are read from the installed game.
string game = Environment.GetEnvironmentVariable("STS2_PATH") ?? @"C:\Program Files (x86)\Steam\steamapps\common\Slay the Spire 2";
string data = Path.Combine(game, "data_sts2_windows_x86_64");
AssemblyLoadContext.Default.Resolving += (context, name) =>
{
    string path = Path.Combine(data, name.Name + ".dll");
    return File.Exists(path) ? context.LoadFromAssemblyPath(path) : null;
};
return Run(game);

static int Run(string game)
{
    int passed = 0, failed = 0;
    void Test(string name, Action body)
    {
        try { body(); passed++; Console.WriteLine($"PASS  {name}"); }
        catch (Exception e) { failed++; Console.WriteLine($"FAIL  {name}\n      {e.GetType().Name}: {e.Message}"); }
    }
    void Eq<T>(T actual, T expected, string what)
    {
        if (!EqualityComparer<T>.Default.Equals(actual, expected)) throw new Exception($"{what}: expected {expected}, got {actual}");
    }

    var saved = Policy.Targets;
    string work = Path.Combine(Path.GetTempPath(), "RcspTests-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(work);

    // A MOD folder with a DLL of known content; the test allow-list names that content.
    string Folder(string name, string content)
    {
        string dir = Path.Combine(work, name);
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "RelicRewardChoice.dll"), content);
        return dir;
    }
    Mod Make(string id, string version, string dir, string[] deps, ModLoadState state = ModLoadState.None) => new()
    {
        path = dir, state = state,
        manifest = new ModManifest { id = id, version = version, dependencies = deps.Select(d => new ModDependency(d, "0.0.1")).ToList() },
        errors = [],
    };
    string dir = Folder("good", "build-A");
    string hashA = Policy.Sha256(Path.Combine(dir, "RelicRewardChoice.dll"));
    void Allow() => Policy.Targets = [new("RelicRewardChoice", "1.8.3", "RelicRewardChoice.dll", [hashA], "STS2ModManager")];
    Mod Rrc(string version = "1.8.3", string? folder = null, ModLoadState state = ModLoadState.None) =>
        Make("RelicRewardChoice", version, folder ?? dir, ["BaseLib", "STS2ModManager"], state);
    Mod BaseLib() => Make("BaseLib", "3.1.2", dir, [], ModLoadState.Loaded);
    Mod[] Others(params Mod[] more) => [BaseLib(), .. more];
    var assemblyAbsent = (string _) => false;

    Allow();
    Test("checked build without STS2ModManager is waived", () =>
        Eq(Policy.Decide(Rrc(), Others(), assemblyAbsent), Verdict.Waive, "verdict"));
    Test("waiving drops only STS2ModManager from the manifest", () =>
    {
        var mod = Rrc();
        Policy.Waive(mod);
        Eq(string.Join(",", mod.manifest!.dependencies!.Select(d => d.id)), "BaseLib", "dependencies");
    });
    Test("STS2ModManager installed (any state): nothing is changed", () =>
    {
        foreach (var state in new[] { ModLoadState.Loaded, ModLoadState.Failed, ModLoadState.Disabled })
        {
            var real = Make("STS2ModManager", "0.2.11", dir, [], state);
            var mod = Rrc();
            Policy.Before(mod, Others(real), _ => { });
            Eq(mod.manifest!.dependencies!.Count, 2, "dependencies with real MOD " + state);
            Eq(Policy.Decide(mod, Others(real), assemblyAbsent), Verdict.WaivedModPresent, "verdict " + state);
        }
    });
    Test("an assembly named STS2ModManager already loaded: nothing is changed", () =>
        Eq(Policy.Decide(Rrc(), Others(), name => name == "STS2ModManager"), Verdict.WaivedModPresent, "verdict"));
    Test("a version that was not checked is left alone", () =>
    {
        var mod = Rrc("1.8.4");
        Policy.Before(mod, Others(), _ => { });
        Eq(Policy.Decide(mod, Others(), assemblyAbsent), Verdict.UnknownVersion, "verdict");
        Eq(mod.manifest!.dependencies!.Count, 2, "dependencies");
    });
    Test("same version number but a different DLL is left alone", () =>
    {
        var mod = Rrc(folder: Folder("other", "build-B"));
        Policy.Before(mod, Others(), _ => { });
        Eq(Policy.Decide(mod, Others(), assemblyAbsent), Verdict.UnknownBuild, "verdict");
        Eq(mod.manifest!.dependencies!.Count, 2, "dependencies");
    });
    Test("a missing DLL or folder is left alone", () =>
    {
        Eq(Policy.Decide(Rrc(folder: Path.Combine(work, "nope")), Others(), assemblyAbsent), Verdict.UnknownBuild, "no folder");
        var noPath = Rrc(); noPath.path = null!;
        Eq(Policy.Decide(noPath, Others(), assemblyAbsent), Verdict.UnknownBuild, "no path");
    });
    Test("a build that does not declare the dependency (older versions) needs nothing", () =>
        Eq(Policy.Decide(Make("RelicRewardChoice", "1.7.12", dir, ["BaseLib", "STS2-RitsuLib"]), Others(), assemblyAbsent), Verdict.NoDependency, "verdict"));
    Test("other MODs, even ones that depend on STS2ModManager, are not touched", () =>
    {
        var mod = Make("SomethingElse", "1.0", dir, ["STS2ModManager"]);
        Policy.Before(mod, Others(), _ => { });
        Eq(mod.manifest!.dependencies!.Count, 1, "dependencies");
        Eq(Policy.Decide(mod, Others(), assemblyAbsent), Verdict.NotTarget, "verdict");
    });
    Test("broken input does not throw: no manifest, no dependency list", () =>
    {
        Eq(Policy.Decide(new Mod { path = "" }, Others(), assemblyAbsent), Verdict.NotTarget, "no manifest");
        var mod = Make("RelicRewardChoice", "1.8.3", dir, []);
        mod.manifest!.dependencies = null;
        Eq(Policy.Decide(mod, Others(), assemblyAbsent), Verdict.NoDependency, "no list");
    });

    // A MOD that comes before this patch in the load order has already failed.
    Test("recovery: a failed checked build is loaded again, then the MOD that needed it", () =>
    {
        var rrc = Rrc(state: ModLoadState.Failed);
        var fix = Make("RelicChoiceSyncFix", "1.0.0", dir, ["RelicRewardChoice"], ModLoadState.Failed);
        var unrelated = Make("Broken", "1", dir, ["Missing"], ModLoadState.Failed);
        var all = Others(rrc, fix, unrelated);
        var order = new List<string>();
        var recovered = Policy.Recover(all, m => { order.Add(m.manifest!.id!); m.state = ModLoadState.Loaded; }, _ => { });
        Eq(string.Join(",", recovered), "RelicRewardChoice,RelicChoiceSyncFix", "recovered");
        Eq(string.Join(",", order), "RelicRewardChoice,RelicChoiceSyncFix", "load order");
        Eq(unrelated.state, ModLoadState.Failed, "unrelated MOD");
    });
    Test("recovery: a load that fails again restores the MOD as the game had it", () =>
    {
        var rrc = Rrc(state: ModLoadState.Failed);
        var all = Others(rrc);
        var recovered = Policy.Recover(all, m => throw new InvalidOperationException("boom"), _ => { });
        Eq(recovered.Count, 0, "recovered");
        Eq(rrc.state, ModLoadState.Failed, "state");
        Eq(rrc.manifest!.dependencies!.Count, 2, "dependencies");
    });
    Test("recovery: nothing happens when STS2ModManager is installed or the build is unchecked", () =>
    {
        int calls = 0;
        var withReal = Rrc(state: ModLoadState.Failed);
        Policy.Recover(Others(withReal, Make("STS2ModManager", "1", dir, [], ModLoadState.Failed)), _ => calls++, _ => { });
        Policy.Recover(Others(Rrc("1.8.4", state: ModLoadState.Failed)), _ => calls++, _ => { });
        Policy.Recover(Others(Rrc(state: ModLoadState.Loaded)), _ => calls++, _ => { });
        Eq(calls, 0, "load calls");
    });
    Test("recovery: a MOD whose other dependency is missing too is not loaded", () =>
    {
        int calls = 0;
        var rrc = Rrc(state: ModLoadState.Failed);
        Policy.Recover([rrc], _ => calls++, _ => { });   // BaseLib is not loaded
        Eq(calls, 0, "load calls");
    });

    // The real game, read only: do the things the patch reaches for still exist?
    Test("installed game: ModManager.TryLoadMod(Mod) and the manifest fields exist", () =>
    {
        var load = typeof(ModManager).GetMethod("TryLoadMod", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static)
            ?? throw new Exception("TryLoadMod is missing");
        Eq(string.Join(",", load.GetParameters().Select(p => p.ParameterType.Name)), "Mod", "parameters");
        foreach (var name in new[] { "state", "errors", "manifest", "path" }) _ = typeof(Mod).GetField(name) ?? throw new Exception(name);
        _ = typeof(ModManifest).GetField("dependencies") ?? throw new Exception("dependencies");
        _ = typeof(ModDependency).GetField("id") ?? throw new Exception("id");
    });
    Test("the hook applies to the installed game's TryLoadMod and can be removed", () =>
    {
        var harmony = new Harmony("RelicChoiceStandalonePatch.test");
        harmony.CreateClassProcessor(typeof(Main.Hook)).Patch();
        var load = typeof(ModManager).GetMethod("TryLoadMod", BindingFlags.NonPublic | BindingFlags.Static)!;
        Eq(Harmony.GetPatchInfo(load).Prefixes.Count(p => p.owner == "RelicChoiceStandalonePatch.test"), 1, "prefix");
        harmony.UnpatchAll("RelicChoiceStandalonePatch.test");
    });
    Test("Initialize outside the game does not throw, and says what it did", () =>
    {
        var lines = new List<string>();
        Main.Sink = lines.Add;
        try { Main.Initialize(); }
        finally { Main.Sink = _ => { }; new Harmony("RelicChoiceStandalonePatch").UnpatchAll("RelicChoiceStandalonePatch"); }
        if (lines.Count == 0) throw new Exception("nothing was logged");
        if (!lines.All(l => l.StartsWith("[RelicChoiceStandalonePatch] "))) throw new Exception("untagged log line");
    });
    Test("a log sink that throws does not stop Initialize", () =>
    {
        Main.Sink = _ => throw new InvalidOperationException("no log");
        try { Main.Initialize(); }
        finally { Main.Sink = _ => { }; new Harmony("RelicChoiceStandalonePatch").UnpatchAll("RelicChoiceStandalonePatch"); }
    });

    // The allow-list against what is installed and what was recorded.
    Policy.Targets = saved;
    Test("allow-list: every entry is in compat.json and the other way round", () =>
    {
        string json = File.ReadAllText(FindUp("compat.json"));
        foreach (var target in Policy.Targets)
        {
            if (!json.Contains(target.ModId) || !json.Contains(target.Version)) throw new Exception($"{target.ModId} {target.Version} missing in compat.json");
            foreach (var hash in target.DllSha256) if (!json.Contains(hash)) throw new Exception($"{hash} missing in compat.json");
        }
        foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(json, "\"enabled\"\\s*:\\s*true[^}]*?\"sha256\"\\s*:\\s*\"([0-9a-f]{64})\""))
            if (!Policy.Targets.Any(t => t.DllSha256.Contains(m.Groups[1].Value))) throw new Exception("compat.json lists an enabled hash the code does not allow");
    });
    Test("installed RelicRewardChoice (if any) is a checked build or is reported", () =>
    {
        string? dll = new[] { Path.Combine(game, "mods"), Path.GetFullPath(Path.Combine(game, "..", "..", "workshop", "content", "2868840")) }
            .Where(Directory.Exists).SelectMany(r => Directory.EnumerateFiles(r, "RelicRewardChoice.dll", SearchOption.AllDirectories)).FirstOrDefault();
        if (dll == null) { Console.WriteLine("      (RelicRewardChoice is not installed: skipped)"); return; }
        string hash = Policy.Sha256(dll);
        if (!Policy.Targets.Any(t => t.DllSha256.Contains(hash)))
            Console.WriteLine($"      note: installed RelicRewardChoice ({hash[..10]}) is not a checked build; the patch would do nothing for it");
    });

    try { Directory.Delete(work, true); } catch (IOException) { }
    Console.WriteLine($"{passed} passed, {failed} failed");
    return failed == 0 ? 0 : 1;
}

static string FindUp(string name)
{
    for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        if (File.Exists(Path.Combine(dir.FullName, name))) return Path.Combine(dir.FullName, name);
    throw new FileNotFoundException(name);
}

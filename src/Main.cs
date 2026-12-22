using System.Reflection;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Modding;

namespace RelicChoiceStandalonePatch;

/// <summary>
/// RelicRewardChoice lists STS2 Mod Manager as a dependency, and the game refuses to load a MOD whose dependencies
/// are missing. Checked builds of RelicRewardChoice do not need it: they use it only if it is already loaded.
/// This patch drops that one entry from the checked build's in-memory manifest just before the game loads it.
/// Nothing is written to disk, no other MOD is touched, and with STS2 Mod Manager installed nothing happens.
/// </summary>
[ModInitializer(nameof(Initialize))]
public static class Main
{
    private const string Tag = "[RelicChoiceStandalonePatch] ";
    /// <summary>Where log lines go; the game's log by default.</summary>
    internal static Action<string> Sink { get; set; } = GD.Print;

    private static void Log(string message)
    {
        try { Sink(Tag + message); } catch (Exception) { /* a log line must never stop the game from loading */ }
    }

    public static void Initialize()
    {
        try
        {
            new Harmony("RelicChoiceStandalonePatch").CreateClassProcessor(typeof(Hook)).Patch();
        }
        catch (Exception e)
        {
            Log($"could not hook the MOD loader ({e.GetType().Name}); doing nothing");
            return;
        }
        try
        {
            var recovered = Policy.Recover(ModManager.Mods, Load, Log);
            if (recovered.Count > 0) Log("loaded late: " + string.Join(", ", recovered));
            Log("active");
        }
        catch (Exception e) { Log($"checking the loaded MODs failed ({e.GetType().Name}: {e.Message}); doing nothing more"); }
    }

    private static readonly MethodInfo TryLoad =
        typeof(ModManager).GetMethod("TryLoadMod", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static)!;
    private static void Load(Mod mod) => TryLoad.Invoke(null, [mod]);

    [HarmonyPatch(typeof(ModManager), "TryLoadMod")]
    internal static class Hook
    {
        private static void Prefix(Mod __0)
        {
            try { Policy.Before(__0, ModManager.Mods, Log); }
            catch (Exception e) { Log($"skipped ({e.GetType().Name}: {e.Message})"); }
        }
    }
}

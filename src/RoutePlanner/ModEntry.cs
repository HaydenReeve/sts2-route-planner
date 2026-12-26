using System;

using HarmonyLib;

using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Modding;

namespace RoutePlanner;

/// <summary>
///     Entry point the game calls when it loads the mod.
/// </summary>
[ModInitializer(nameof(Initialize))]
public static class ModEntry
{
    /// <summary>
    ///     Runs once during Slay the Spire 2 mod initialization.
    /// </summary>
    public static void Initialize()
    {
        Harmony harmony = new("RoutePlanner");

        try
        {
            harmony.PatchAll(typeof(ModEntry).Assembly);
            Log.Info("[RoutePlanner] Initialized.");
        }
        catch (Exception ex)
        {
            harmony.UnpatchAll(harmony.Id);
            Log.Warn($"[RoutePlanner] Not loaded: {ex}");
        }
    }
}

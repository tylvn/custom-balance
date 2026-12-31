using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Modding;
using CustomBalance.Reverts;
using CustomBalance.UI;

namespace CustomBalance;

/// <summary>
/// Unified in-place revert collection for Slay the Spire 2.
///
/// Runs standalone (own main-menu/settings-screen panel + F2) or as a drop-in companion
/// to CustomCardBalance (workshop 3748762011), embedding its revert options as a third
/// tab inside CCB's shared "平衡调整" panel. All 10 toggles are live and share one
/// BaseLib-compatible config file.
/// </summary>
[ModInitializer(nameof(Initialize))]
public static class ModEntry
{
    public const string ModId = Config.ModId;
    public const string HarmonyId = Config.HarmonyId;

    public static void Initialize()
    {
        Config.Initialize();
        Harmony harmony = new Harmony(HarmonyId);
        List<string> active = new List<string>();
        List<string> failed = new List<string>();

        void Install(string name, Action action)
        {
            try
            {
                action();
                active.Add(name);
            }
            catch (Exception ex)
            {
                failed.Add(name);
                Log.Error($"[CustomBalance] Could not install '{name}': {ex.GetType().Name}: {ex.Message}", 2);
            }
        }

        Install("LocalizationGuard", () => harmony.Patch(
            AccessTools.Method(typeof(LocTable), nameof(LocTable.GetRawText)),
            new HarmonyMethod(typeof(LocalizationGuard), nameof(LocalizationGuard.Prefix))));

        Install("BeautifulBracelet", () => BeautifulBracelet.Install(harmony));
        Install("SignetRing", () => SignetRing.Install(harmony));
        Install("Regalite", () => Regalite.Install(harmony));
        Install("BrilliantScarf", () => BrilliantScarf.Install(harmony));
        Install("MeatCleaver", () => MeatCleaver.Install(harmony));
        Install("NullCard", () => NullCard.Install(harmony));
        Install("Synchronize", () => Synchronize.Install(harmony));
        Install("FoolCards", () => FoolCards.Install(harmony));

        bool ccbInstalled = CcbPanelBridge.TryResolve();
        if (ccbInstalled)
        {
            Install("CustomCardBalancePanel", () => CcbPanelBridge.Install(harmony));
        }
        else
        {
            Install("StandaloneUi", () => StandaloneUiBridge.Install(harmony));
        }

        Install("F2Hotkey", () => harmony.Patch(
            AccessTools.Method(typeof(MegaCrit.Sts2.Core.Nodes.NGame), "_Input"),
            new HarmonyMethod(typeof(UiDispatcher), nameof(UiDispatcher.Prefix))));

        Install("FeedbackHotkeyGuard", () => harmony.Patch(
            AccessTools.Method(typeof(MegaCrit.Sts2.Core.Nodes.Screens.FeedbackScreen.NFeedbackScreenOpener), "_Input"),
            new HarmonyMethod(typeof(FeedbackHotkeyGuard), nameof(FeedbackHotkeyGuard.Prefix))));

        int total = active.Count + failed.Count;
        if (failed.Count == 0)
        {
            Log.Info($"[CustomBalance] Active: {active.Count}/{total} modules " +
                     $"({(ccbInstalled ? "CustomCardBalance companion" : "standalone")}). " +
                     $"Config: {Config.ConfigPath}", 2);
        }
        else
        {
            Log.Error($"[CustomBalance] Partially active: {active.Count}/{total} modules; " +
                      $"failed: {string.Join(", ", failed)}", 2);
        }
    }
}

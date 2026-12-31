using HarmonyLib;
using MegaCrit.Sts2.Core.Localization;

namespace CustomBalance;

/// <summary>
/// Toggle-aware localization override. Reverted texts are embedded in the DLL rather than
/// shipped as a PCK, so turning a revert off immediately reveals the vanilla text in all
/// 17 game languages without requiring a restart or a vanilla-text lookup table.
/// </summary>
[HarmonyPatch(typeof(LocTable), nameof(LocTable.GetRawText))]
internal static class LocalizationGuard
{
    [HarmonyPrefix]
    [HarmonyPriority(Priority.High)]
    public static bool Prefix(string key, ref string __result)
    {
        string? toggle = KeyToToggle(key);
        if (toggle == null || !Config.IsEnabled(toggle))
        {
            return true;
        }

        LocManager? manager = LocManager.Instance;
        if (Descriptions.TryGet(manager?.Language, key, out string text))
        {
            __result = text;
            return false;
        }
        return true;
    }

    private static string? KeyToToggle(string key)
    {
        switch (key)
        {
            case "BEAUTIFUL_BRACELET.description":
            case "BEAUTIFUL_BRACELET.eventDescription":
                return RevertIds.BeautifulBracelet;
            case "REGALITE.description":
                return RevertIds.Regalite;
            case "BRILLIANT_SCARF.description":
                return RevertIds.BrilliantScarf;
            case "WAH_SYMPHONY.description":
                return RevertIds.WahSymphony;
            default:
                return null;
        }
    }
}

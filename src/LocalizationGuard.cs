using HarmonyLib;
using MegaCrit.Sts2.Core.Localization;

namespace CustomBalance;

/// <summary>
/// Toggle-aware localization override. Reverted texts are embedded in the DLL rather than
/// shipped as a PCK, so turning a revert off immediately reveals the vanilla text in all
/// 17 game languages without requiring a restart or a vanilla-text lookup table.
///
/// Implemented as a postfix rather than a bool prefix so other mods' LocTable.GetRawText
/// prefixes are never skipped; with Priority.Last it also applies after other mods' text
/// rewrites for the keys this mod owns.
///
/// For WAH_SYMPHONY.description, when Fool Melody Replacer is active the reverted text
/// is emitted with FMR's melody SmartFormat tokens so its colored/icon display still works.
/// </summary>
[HarmonyPatch(typeof(LocTable), nameof(LocTable.GetRawText))]
internal static class LocalizationGuard
{
    [HarmonyPostfix]
    [HarmonyPriority(Priority.Last)]
    public static void Postfix(string key, ref string __result)
    {
        string? toggle = KeyToToggle(key);
        if (toggle == null || !Config.IsEnabled(toggle))
        {
            return;
        }

        LocManager? manager = LocManager.Instance;
        if (Descriptions.TryGet(manager?.Language, key, out string text))
        {
            __result = key == "WAH_SYMPHONY.description"
                ? MelodyTokenBridge.Tokenize(text, manager?.Language)
                : text;
        }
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

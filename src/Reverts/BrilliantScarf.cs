using System;
using System.Collections.Generic;
using HarmonyLib;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Relics;

namespace CustomBalance.Reverts;

/// <summary>
/// Brilliant Scarf (艳丽围巾): 5th card played from hand each turn is free (vanilla 6th).
/// Three independent guard layers (CanonicalVars, DynamicVars, localization via LocalizationGuard).
/// </summary>
internal static class BrilliantScarf
{
    public const int RevertedCardCount = 5;
    private static Type? _scarfType;

    public static void Install(Harmony harmony)
    {
        _scarfType = TypeLookup.Find<RelicModel>(
            "MegaCrit.Sts2.Core.Models.Relics.BrilliantScarf", "BrilliantScarf")
            ?? throw new TypeLoadException("BrilliantScarf (RelicModel) was not found in sts2.dll");

        harmony.Patch(TypeLookup.RequireGetter(_scarfType, "CanonicalVars"),
            postfix: new HarmonyMethod(typeof(BrilliantScarf), nameof(CanonicalVarsPostfix)));
        harmony.Patch(TypeLookup.RequireGetter(typeof(RelicModel), "DynamicVars"),
            postfix: new HarmonyMethod(typeof(BrilliantScarf), nameof(DynamicVarsPostfix)));
    }

    private static bool IsBrilliantScarf(RelicModel relic)
    {
        return _scarfType != null && _scarfType.IsInstanceOfType(relic);
    }

    public static void CanonicalVarsPostfix(IEnumerable<DynamicVar>? __result)
    {
        if (!Config.IsEnabled(RevertIds.BrilliantScarf) || __result == null)
        {
            return;
        }

        foreach (DynamicVar variable in __result)
        {
            if (variable != null && variable.Name == CardsVar.defaultName && variable.BaseValue != RevertedCardCount)
            {
                variable.BaseValue = RevertedCardCount;
                return;
            }
        }
    }

    public static void DynamicVarsPostfix(RelicModel? __instance, DynamicVarSet? __result)
    {
        if (!Config.IsEnabled(RevertIds.BrilliantScarf) ||
            __instance == null || __result == null || !IsBrilliantScarf(__instance))
        {
            return;
        }

        if (__result.TryGetValue(CardsVar.defaultName, out DynamicVar? variable) &&
            variable != null && variable.BaseValue != RevertedCardCount)
        {
            variable.BaseValue = RevertedCardCount;
            Log.Warn($"[CustomBalance] Self-heal: BrilliantScarf Cards var restored to {RevertedCardCount}.", 2);
        }
    }
}

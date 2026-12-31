using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Relics;

namespace CustomBalance.Reverts;

/// <summary>
/// Signet Ring (图章戒指): restore 999 Gold on pickup (vanilla 888).
/// All 17 language descriptions use the {Gold} dynamic variable, so no PCK is needed.
/// </summary>
internal static class SignetRing
{
    public const int RevertedGold = 999;
    public const string GoldVarName = "Gold";
    private static Type? _signetRingType;

    public static void Install(Harmony harmony)
    {
        _signetRingType = TypeLookup.Find<RelicModel>(
            "MegaCrit.Sts2.Core.Models.Relics.SignetRing", "SignetRing")
            ?? throw new TypeLoadException("SignetRing (RelicModel) was not found in sts2.dll");

        harmony.Patch(TypeLookup.RequireGetter(_signetRingType, "CanonicalVars"),
            postfix: new HarmonyMethod(typeof(SignetRing), nameof(CanonicalVarsPostfix)));
        harmony.Patch(TypeLookup.RequireGetter(typeof(RelicModel), "DynamicVars"),
            postfix: new HarmonyMethod(typeof(SignetRing), nameof(DynamicVarsPostfix)));
        harmony.Patch(TypeLookup.RequireMethod(_signetRingType, "AfterObtained"),
            prefix: new HarmonyMethod(typeof(SignetRing), nameof(AfterObtainedPrefix)));
    }

    private static bool IsSignetRing(RelicModel relic)
    {
        return _signetRingType != null && _signetRingType.IsInstanceOfType(relic);
    }

    public static void CanonicalVarsPostfix(IEnumerable<DynamicVar>? __result)
    {
        if (!Config.IsEnabled(RevertIds.SignetRing) || __result == null)
        {
            return;
        }

        foreach (DynamicVar variable in __result)
        {
            if (variable != null && variable.Name == GoldVarName && variable.BaseValue != RevertedGold)
            {
                variable.BaseValue = RevertedGold;
            }
        }
    }

    public static void DynamicVarsPostfix(RelicModel? __instance, DynamicVarSet? __result)
    {
        if (!Config.IsEnabled(RevertIds.SignetRing) ||
            __instance == null || __result == null || !IsSignetRing(__instance))
        {
            return;
        }
        EnforceGoldVar(__result);
    }

    public static void AfterObtainedPrefix(RelicModel? __instance)
    {
        if (!Config.IsEnabled(RevertIds.SignetRing) || __instance == null || !IsSignetRing(__instance))
        {
            return;
        }
        EnforceGoldVar(__instance.DynamicVars);
    }

    private static void EnforceGoldVar(DynamicVarSet vars)
    {
        if (vars.TryGetValue(GoldVarName, out DynamicVar? variable) &&
            variable != null && variable.BaseValue != RevertedGold)
        {
            variable.BaseValue = RevertedGold;
        }
    }
}

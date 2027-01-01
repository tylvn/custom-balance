using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Models.Powers;

namespace CustomBalance.Reverts;

/// <summary>
/// Null (空值): apply 2 Weak (3 upgraded) instead of 1 (2 upgraded), in place on the
/// vanilla card with five guard layers. All guards are symmetric so disabling the revert
/// immediately restores vanilla values even on already-cached DynamicVar instances.
/// </summary>
internal static class NullCard
{
    public const decimal BaseWeak = 2m;
    public const decimal UpgradedWeak = 3m;
    private const decimal VanillaBaseWeak = 1m;
    private const decimal VanillaUpgradedWeak = 2m;
    private const string WeakVarName = "WeakPower";
    private static readonly decimal[] KnownWeakValues = { 1m, 2m, 3m };
    private static Type? _nullType;

    public static void Install(Harmony harmony)
    {
        _nullType = TypeLookup.Find<CardModel>("MegaCrit.Sts2.Core.Models.Cards.Null", "Null")
            ?? throw new TypeLoadException("Null (CardModel) was not found in sts2.dll");

        harmony.Patch(TypeLookup.RequireGetter(_nullType, "CanonicalVars"),
            postfix: new HarmonyMethod(typeof(NullCard), nameof(CanonicalVarsPostfix)));
        harmony.Patch(TypeLookup.RequireGetter(typeof(CardModel), "DynamicVars"),
            postfix: new HarmonyMethod(typeof(NullCard), nameof(DynamicVarsPostfix)));
        harmony.Patch(TypeLookup.RequireMethod(_nullType, "OnUpgrade"),
            postfix: new HarmonyMethod(typeof(NullCard), nameof(OnUpgradePostfix)));
        harmony.Patch(TypeLookup.RequireMethod(typeof(CardModel), "UpgradeInternal"),
            postfix: new HarmonyMethod(typeof(NullCard), nameof(UpgradeInternalPostfix)));
        harmony.Patch(TypeLookup.RequireMethod(_nullType, "OnPlay"),
            prefix: new HarmonyMethod(typeof(NullCard), nameof(OnPlayPrefix)));
    }

    private static bool IsNull(CardModel card)
    {
        return _nullType != null ? card.GetType() == _nullType : card.GetType().Name == "Null";
    }

    public static void CanonicalVarsPostfix(IEnumerable<DynamicVar>? __result)
    {
        if (__result == null) return;
        foreach (DynamicVar? var in __result)
        {
            if (var != null && IsWeakVar(var))
            {
                decimal expected = Config.IsEnabled(RevertIds.Null) ? BaseWeak : VanillaBaseWeak;
                if (KnownWeakValues.Contains(var.BaseValue) && var.BaseValue != expected)
                {
                    var.BaseValue = expected;
                }
            }
        }
    }

    public static void DynamicVarsPostfix(CardModel? __instance, DynamicVarSet? __result)
    {
        if (__instance == null || __result == null || !IsNull(__instance))
        {
            return;
        }
        EnforceWeak(__result, ExpectedWeak(__instance));
    }

    public static void OnUpgradePostfix(CardModel? __instance)
    {
        if (__instance == null || !IsNull(__instance)) return;
        EnforceWeak(__instance.DynamicVars, ExpectedWeak(__instance));
    }

    public static void UpgradeInternalPostfix(CardModel? __instance)
    {
        if (__instance == null || !IsNull(__instance)) return;
        EnforceWeak(__instance.DynamicVars, ExpectedWeak(__instance));
    }

    public static void OnPlayPrefix(CardModel? __instance)
    {
        if (__instance == null || !IsNull(__instance)) return;
        EnforceWeak(__instance.DynamicVars, ExpectedWeak(__instance));
    }

    private static bool IsWeakVar(DynamicVar var)
    {
        return var.Name == WeakVarName || var is PowerVar<WeakPower>;
    }

    private static decimal ExpectedWeak(CardModel card)
    {
        bool upgraded = card.CurrentUpgradeLevel > 0;
        if (Config.IsEnabled(RevertIds.Null))
        {
            return upgraded ? UpgradedWeak : BaseWeak;
        }
        return upgraded ? VanillaUpgradedWeak : VanillaBaseWeak;
    }

    private static void EnforceWeak(DynamicVarSet vars, decimal target)
    {
        if (!vars.TryGetValue(WeakVarName, out DynamicVar? weak) || weak == null)
        {
            foreach (DynamicVar? candidate in vars.Values)
            {
                if (candidate != null && IsWeakVar(candidate))
                {
                    weak = candidate;
                    break;
                }
            }
        }

        // BaseValue setter preserves WasJustUpgraded (green upgrade highlight).
        if (weak != null && KnownWeakValues.Contains(weak.BaseValue) && weak.BaseValue != target)
        {
            weak.BaseValue = target;
        }
    }
}

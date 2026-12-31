using System;
using System.Collections.Generic;
using HarmonyLib;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Models.Powers;

namespace CustomBalance.Reverts;

/// <summary>
/// Null (空值): apply 2 Weak (3 upgraded) instead of 1 (2 upgraded), in place on the
/// vanilla card with five guard layers.
/// </summary>
internal static class NullCard
{
    public const decimal BaseWeak = 2m;
    public const decimal UpgradedWeak = 3m;
    private const string WeakVarName = "WeakPower";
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
        if (!Config.IsEnabled(RevertIds.Null) || __result == null)
        {
            return;
        }
        foreach (DynamicVar? var in __result)
        {
            if (var != null && IsWeakVar(var) && var.BaseValue != BaseWeak)
            {
                var.BaseValue = BaseWeak;
            }
        }
    }

    public static void DynamicVarsPostfix(CardModel? __instance, DynamicVarSet? __result)
    {
        if (!Config.IsEnabled(RevertIds.Null) ||
            __instance == null || __result == null || !IsNull(__instance))
        {
            return;
        }
        EnforceWeak(__result, ExpectedWeak(__instance));
    }

    public static void OnUpgradePostfix(CardModel? __instance)
    {
        if (!Config.IsEnabled(RevertIds.Null) || __instance == null || !IsNull(__instance))
        {
            return;
        }
        EnforceWeak(__instance.DynamicVars, UpgradedWeak);
    }

    public static void UpgradeInternalPostfix(CardModel? __instance)
    {
        if (!Config.IsEnabled(RevertIds.Null) || __instance == null || !IsNull(__instance))
        {
            return;
        }
        EnforceWeak(__instance.DynamicVars, ExpectedWeak(__instance));
    }

    public static void OnPlayPrefix(CardModel? __instance)
    {
        if (!Config.IsEnabled(RevertIds.Null) || __instance == null || !IsNull(__instance))
        {
            return;
        }
        EnforceWeak(__instance.DynamicVars, ExpectedWeak(__instance));
    }

    private static bool IsWeakVar(DynamicVar var)
    {
        return var.Name == WeakVarName || var is PowerVar<WeakPower>;
    }

    private static decimal ExpectedWeak(CardModel card)
    {
        return card.CurrentUpgradeLevel > 0 ? UpgradedWeak : BaseWeak;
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

        if (weak != null && weak.BaseValue != target)
        {
            weak.BaseValue = target;
        }
    }
}

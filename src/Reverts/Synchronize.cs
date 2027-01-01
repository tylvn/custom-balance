using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Cards;

namespace CustomBalance.Reverts;

/// <summary>
/// Synchronize (同步): selectable historical balance versions, patched in place on the
/// vanilla card with no new card ID. Descriptions update via vanilla dynamic variables.
/// </summary>
internal static class Synchronize
{
    private const string CalculationExtraKey = "CalculationExtra";
    private static readonly decimal[] KnownFocusValues = { 1m, 2m, 3m };
    private static readonly FieldInfo? LocalKeywordsField = typeof(CardModel)
        .GetField("_keywords", BindingFlags.Instance | BindingFlags.NonPublic);

    [ThreadStatic]
    private static bool _inOnUpgrade;

    private static Type? _synchronizeType;
    private static bool _v0104Injected;

    public static void Install(Harmony harmony)
    {
        _synchronizeType = TypeLookup.Find<CardModel>(
            "MegaCrit.Sts2.Core.Models.Cards.Synchronize", "Synchronize")
            ?? throw new TypeLoadException("Synchronize (CardModel) was not found in sts2.dll");

        harmony.Patch(TypeLookup.RequireGetter(_synchronizeType, "CanonicalVars"),
            postfix: new HarmonyMethod(typeof(Synchronize), nameof(CanonicalVarsPostfix)));
        harmony.Patch(TypeLookup.RequireGetter(typeof(CardModel), "DynamicVars"),
            postfix: new HarmonyMethod(typeof(Synchronize), nameof(DynamicVarsPostfix)));
        harmony.Patch(TypeLookup.RequireMethod(_synchronizeType, "OnUpgrade"),
            prefix: new HarmonyMethod(typeof(Synchronize), nameof(OnUpgradePrefix)),
            postfix: new HarmonyMethod(typeof(Synchronize), nameof(OnUpgradePostfix)));
        harmony.Patch(TypeLookup.RequireMethod(typeof(CardModel), "UpgradeInternal"),
            postfix: new HarmonyMethod(typeof(Synchronize), nameof(UpgradeInternalPostfix)));
        harmony.Patch(TypeLookup.RequireMethod(_synchronizeType, "OnPlay"),
            prefix: new HarmonyMethod(typeof(Synchronize), nameof(OnPlayPrefix)));
        harmony.Patch(TypeLookup.RequireGetter(typeof(CardModel), "CanonicalKeywords"),
            postfix: new HarmonyMethod(typeof(Synchronize), nameof(CanonicalKeywordsPostfix)));
        harmony.Patch(typeof(CardModel).GetMethod("GetKeywordsWithSources",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            ?? throw new MissingMethodException("CardModel.GetKeywordsWithSources was not found"),
            postfix: new HarmonyMethod(typeof(Synchronize), nameof(GetKeywordsWithSourcesPostfix)));
    }

    public static bool IsSynchronizeCard(CardModel? card)
    {
        if (card == null) return false;
        return _synchronizeType != null
            ? card.GetType() == _synchronizeType
            : card.GetType().Name == "Synchronize";
    }

    public static void CanonicalVarsPostfix(IEnumerable<DynamicVar>? __result)
    {
        if (__result == null) return;
        decimal expected = Config.IsEnabled(RevertIds.Synchronize)
            ? BaseFocusPerOrb(Config.SynchronizeVersion)
            : BaseFocusPerOrb(SynchronizeCallbackVersion.Vanilla);
        foreach (DynamicVar var in __result)
        {
            if (var != null && (var is CalculationExtraVar || var.Name == CalculationExtraKey) &&
                KnownFocusValues.Contains(var.BaseValue))
            {
                SetBasePreservingModifiers(var, expected);
            }
        }
    }

    public static void DynamicVarsPostfix(CardModel? __instance, DynamicVarSet? __result)
    {
        if (__instance == null || __result == null || !IsSynchronizeCard(__instance) || _inOnUpgrade)
        {
            return;
        }
        Enforce(__instance, __result);
    }

    /// <summary>
    /// Runs last so observation prefixes from other mods execute before V0_104 skips
    /// the vanilla OnUpgrade body.
    /// </summary>
    [HarmonyPriority(Priority.Last)]
    public static bool OnUpgradePrefix(CardModel? __instance)
    {
        if (!Config.IsEnabled(RevertIds.Synchronize) || !IsSynchronizeCard(__instance))
        {
            return true;
        }

        _inOnUpgrade = true;
        if (Config.SynchronizeVersion != SynchronizeCallbackVersion.V0_104)
        {
            return true;
        }

        // Inside UpgradeInternal, _isUpgrading is true, so keyword removal is recorded
        // as part of the upgrade itself rather than as an external keyword override.
        try
        {
            __instance!.RemoveKeyword(CardKeyword.Exhaust);
        }
        catch (Exception ex)
        {
            Log.Warn($"[CustomBalance] Synchronize: could not remove Exhaust on upgrade: {ex.GetType().Name}: {ex.Message}", 2);
        }
        return false;
    }

    public static void OnUpgradePostfix(CardModel? __instance)
    {
        _inOnUpgrade = false;
        if (!IsSynchronizeCard(__instance)) return;
        Enforce(__instance!, __instance!.DynamicVars);
    }

    public static void UpgradeInternalPostfix(CardModel? __instance)
    {
        if (!IsSynchronizeCard(__instance)) return;
        Enforce(__instance!, __instance!.DynamicVars);
    }

    public static void OnPlayPrefix(CardModel? __instance)
    {
        if (!IsSynchronizeCard(__instance)) return;
        Enforce(__instance!, __instance!.DynamicVars);
    }

    public static void CanonicalKeywordsPostfix(CardModel? __instance, ref IEnumerable<CardKeyword>? __result)
    {
        if (!IsSynchronizeCard(__instance) || __result == null) return;

        bool inject = Config.IsEnabled(RevertIds.Synchronize) &&
                      Config.SynchronizeVersion == SynchronizeCallbackVersion.V0_104;
        if (inject)
        {
            _v0104Injected = true;
            List<CardKeyword> keywords = new List<CardKeyword>(__result);
            if (!keywords.Contains(CardKeyword.Exhaust))
            {
                keywords.Add(CardKeyword.Exhaust);
            }
            __result = keywords;
        }
        else if (_v0104Injected)
        {
            // Canonical LocalKeywords caches the CanonicalVars result on first access, so a
            // toggle flip must clear that cache to drop the V0_104-injected Exhaust keyword.
            if (__instance != null && !__instance.IsMutable)
            {
                LocalKeywordsField?.SetValue(__instance, null);
            }
            __result = new List<CardKeyword>(__result).Where(k => k != CardKeyword.Exhaust);
        }
    }

    public static void GetKeywordsWithSourcesPostfix(CardModel? __instance, KeywordSources sources,
        ref IReadOnlySet<CardKeyword>? __result)
    {
        if (!IsSynchronizeCard(__instance) || __result == null || !sources.HasFlag(KeywordSources.Local))
        {
            return;
        }

        bool inject = Config.IsEnabled(RevertIds.Synchronize) &&
                      Config.SynchronizeVersion == SynchronizeCallbackVersion.V0_104;
        if (inject)
        {
            if (__instance!.CurrentUpgradeLevel > 0 || __result.Contains(CardKeyword.Exhaust))
            {
                return;
            }
            __result = new HashSet<CardKeyword>(__result) { CardKeyword.Exhaust };
        }
        else if (_v0104Injected && __result.Contains(CardKeyword.Exhaust))
        {
            HashSet<CardKeyword> keywords = new HashSet<CardKeyword>(__result);
            keywords.Remove(CardKeyword.Exhaust);
            __result = keywords;
        }
    }

    private static bool Enforce(CardModel card, DynamicVarSet vars)
    {
        if (!vars.TryGetValue(CalculationExtraKey, out DynamicVar? var) || var == null)
        {
            return false;
        }
        SynchronizeCallbackVersion version = Config.IsEnabled(RevertIds.Synchronize)
            ? Config.SynchronizeVersion
            : SynchronizeCallbackVersion.Vanilla;
        decimal expected = FocusPerOrb(card.CurrentUpgradeLevel > 0, version);
        if (var.BaseValue == expected || !KnownFocusValues.Contains(var.BaseValue))
        {
            return false;
        }
        SetBasePreservingModifiers(var, expected);
        return true;
    }

    private static void SetBasePreservingModifiers(DynamicVar var, decimal target)
    {
        decimal previous = var.BaseValue;
        if (previous == target) return;

        decimal enchantedDelta = var.EnchantedValue - previous;
        decimal previewDelta = var.PreviewValue - previous;
        var.BaseValue = target;
        if (enchantedDelta != 0m) var.EnchantedValue = Math.Min(target + enchantedDelta, 999999999m);
        if (previewDelta != 0m) var.PreviewValue = Math.Min(target + previewDelta, 999999999m);
    }

    public static decimal FocusPerOrb(bool upgraded, SynchronizeCallbackVersion version)
    {
        return version switch
        {
            SynchronizeCallbackVersion.V0_104 => 2m,
            SynchronizeCallbackVersion.Vanilla => upgraded ? 2m : 1m,
            _ => upgraded ? 3m : 2m,
        };
    }

    public static decimal BaseFocusPerOrb(SynchronizeCallbackVersion version) => FocusPerOrb(false, version);
}

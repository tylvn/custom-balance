using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Cards;

namespace CustomBalance.Reverts;

/// <summary>
/// Fool rare attack cards (愚者稀有攻击牌): in-place reverts for Wah Symphony,
/// Repeat Shot and Melodic Shot, each with its own independent toggle.
/// </summary>
internal static class FoolCards
{
    private const string CalculatedDamageKey = "CalculatedDamage";
    private const string DamageKey = "Damage";

    internal const decimal WahBaseDamage = 6m;
    internal const decimal WahExtraDamage = 4m;
    internal const decimal WahUpgradedExtraDamage = 6m;
    internal const decimal RepeatBaseDamage = 15m;
    internal const decimal RepeatUpgradedDamage = 20m;
    internal const decimal MelodicBaseDamage = 12m;
    internal const decimal MelodicUpgradedDamage = 13m;
    internal const int MelodicUpgradedCost = 0;

    // Known v0.114+/v0.115+ values (18/23 and 16 are double-upgrade artifacts of v1.0.0,
    // included so any already-corrupted in-memory card self-heals); guards only rewrite these.
    private static readonly decimal[] KnownRepeatDamage = { 13m, 15m, 16m, 18m, 20m, 23m };
    private static readonly decimal[] KnownMelodicDamage = { 12m, 13m, 14m, 16m };

    private static readonly FieldInfo? MultiplierField = typeof(CalculatedVar)
        .GetField("_multiplierCalc", BindingFlags.Instance | BindingFlags.NonPublic);

    private static readonly Func<CardModel, Creature?, decimal> RevertedWahMultiplier = CountWahChoKiCards;
    private static Func<CardModel, Creature?, decimal>? _vanillaWahMultiplier;

    private static Type? _wahType;
    private static Type? _repeatType;
    private static Type? _melodicType;

    public static void Install(Harmony harmony)
    {
        _wahType = TypeLookup.Find<CardModel>("MegaCrit.Sts2.Core.Models.Cards.WahSymphony", "WahSymphony")
            ?? throw new TypeLoadException("WahSymphony (CardModel) was not found in sts2.dll");
        _repeatType = TypeLookup.Find<CardModel>("MegaCrit.Sts2.Core.Models.Cards.RepeatShot", "RepeatShot")
            ?? throw new TypeLoadException("RepeatShot (CardModel) was not found in sts2.dll");
        _melodicType = TypeLookup.Find<CardModel>("MegaCrit.Sts2.Core.Models.Cards.MelodicShot", "MelodicShot")
            ?? throw new TypeLoadException("MelodicShot (CardModel) was not found in sts2.dll");

        // Wah Symphony
        harmony.Patch(TypeLookup.RequireGetter(_wahType, "CanonicalVars"),
            postfix: new HarmonyMethod(typeof(FoolCards), nameof(WahCanonicalVarsPostfix)));
        harmony.Patch(TypeLookup.RequireGetter(typeof(CardModel), "DynamicVars"),
            postfix: new HarmonyMethod(typeof(FoolCards), nameof(WahDynamicVarsPostfix)));
        harmony.Patch(TypeLookup.RequireMethod(_wahType, "OnPlay"),
            prefix: new HarmonyMethod(typeof(FoolCards), nameof(WahOnPlayPrefix)));
        harmony.Patch(TypeLookup.RequireGetter(_wahType, "ExtraHoverTips"),
            postfix: new HarmonyMethod(typeof(FoolCards), nameof(WahExtraHoverTipsPostfix)));

        // Repeat Shot
        harmony.Patch(TypeLookup.RequireGetter(_repeatType, "CanonicalVars"),
            postfix: new HarmonyMethod(typeof(FoolCards), nameof(RepeatCanonicalVarsPostfix)));
        harmony.Patch(TypeLookup.RequireMethod(_repeatType, "OnUpgrade"),
            prefix: new HarmonyMethod(typeof(FoolCards), nameof(RepeatOnUpgradePrefix)));
        harmony.Patch(TypeLookup.RequireMethod(typeof(CardModel), "UpgradeInternal"),
            postfix: new HarmonyMethod(typeof(FoolCards), nameof(RepeatUpgradeInternalPostfix)));
        harmony.Patch(TypeLookup.RequireGetter(typeof(CardModel), "DynamicVars"),
            postfix: new HarmonyMethod(typeof(FoolCards), nameof(RepeatDynamicVarsPostfix)));
        harmony.Patch(TypeLookup.RequireMethod(_repeatType, "OnPlay"),
            prefix: new HarmonyMethod(typeof(FoolCards), nameof(RepeatOnPlayPrefix)));

        // Melodic Shot
        harmony.Patch(TypeLookup.RequireMethod(_melodicType, "OnUpgrade"),
            prefix: new HarmonyMethod(typeof(FoolCards), nameof(MelodicOnUpgradePrefix)));
        harmony.Patch(TypeLookup.RequireMethod(typeof(CardModel), "UpgradeInternal"),
            postfix: new HarmonyMethod(typeof(FoolCards), nameof(MelodicUpgradeInternalPostfix)));
        harmony.Patch(TypeLookup.RequireGetter(typeof(CardModel), "DynamicVars"),
            postfix: new HarmonyMethod(typeof(FoolCards), nameof(MelodicDynamicVarsPostfix)));
        harmony.Patch(TypeLookup.RequireMethod(_melodicType, "OnPlay"),
            prefix: new HarmonyMethod(typeof(FoolCards), nameof(MelodicOnPlayPrefix)));
    }

    private static bool IsWah(CardModel card) => _wahType != null ? card.GetType() == _wahType : card.GetType().Name == "WahSymphony";
    private static bool IsRepeat(CardModel card) => _repeatType != null ? card.GetType() == _repeatType : card.GetType().Name == "RepeatShot";
    private static bool IsMelodic(CardModel card) => _melodicType != null ? card.GetType() == _melodicType : card.GetType().Name == "MelodicShot";

    // ---- Wah Symphony -------------------------------------------------------

    public static void WahCanonicalVarsPostfix(IEnumerable<DynamicVar>? __result)
    {
        if (!Config.IsEnabled(RevertIds.WahSymphony) || __result == null) return;
        foreach (DynamicVar? var in __result)
        {
            if (var is CalculatedVar calc && var.Name == CalculatedDamageKey)
            {
                EnforceWahMultiplier(calc, true);
            }
        }
    }

    public static void WahDynamicVarsPostfix(CardModel? __instance, DynamicVarSet? __result)
    {
        if (!Config.IsEnabled(RevertIds.WahSymphony) ||
            __instance == null || __result == null || !IsWah(__instance)) return;
        if (__result.TryGetValue(CalculatedDamageKey, out DynamicVar? var) && var is CalculatedVar calc)
        {
            EnforceWahMultiplier(calc, true);
        }
    }

    public static void WahOnPlayPrefix(CardModel? __instance)
    {
        if (!Config.IsEnabled(RevertIds.WahSymphony) || __instance == null || !IsWah(__instance)) return;
        if (__instance.DynamicVars.TryGetValue(CalculatedDamageKey, out DynamicVar? var) && var is CalculatedVar calc)
        {
            EnforceWahMultiplier(calc, true);
        }
    }

    public static void WahExtraHoverTipsPostfix(CardModel? __instance, ref IEnumerable<IHoverTip>? __result)
    {
        if (!Config.IsEnabled(RevertIds.WahSymphony) || !IsWah(__instance!) || __result == null) return;
        try
        {
            List<IHoverTip> tips = __result.ToList();
            if (!tips.Any(t => t is HoverTip { StaticTip: StaticHoverTip.ChoMelody })) return;
            if (tips.Any(t => t is HoverTip { StaticTip: StaticHoverTip.WahMelody })) return;
            tips.Insert(0, HoverTipFactory.Static(StaticHoverTip.WahMelody));
            __result = tips;
        }
        catch (Exception ex)
        {
            Log.Warn($"[CustomBalance] WahMelody hover tip skipped: {ex.GetType().Name}: {ex.Message}", 2);
        }
    }

    private static decimal CountWahChoKiCards(CardModel card, Creature? _)
    {
        IEnumerable<CardModel>? allCards = card.Owner?.PlayerCombatState?.AllCards;
        if (allCards == null) return 0m;

        int count = 0;
        foreach (CardModel c in allCards)
        {
            if (c == null) continue;
            IEnumerable<CardTag> tags = c.Tags;
            if (tags.Contains(CardTag.Wah) || tags.Contains(CardTag.Cho) || tags.Contains(CardTag.Ki))
            {
                count++;
            }
        }
        return count;
    }

    private static void EnforceWahMultiplier(CalculatedVar calc, bool revert)
    {
        FieldInfo? field = MultiplierField;
        if (field == null) return;

        Func<CardModel, Creature?, decimal>? current = field.GetValue(calc) as Func<CardModel, Creature?, decimal>;
        if (revert)
        {
            if (_vanillaWahMultiplier == null && current != null && !ReferenceEquals(current, RevertedWahMultiplier))
            {
                _vanillaWahMultiplier = current;
            }
            if (!ReferenceEquals(current, RevertedWahMultiplier))
            {
                field.SetValue(calc, RevertedWahMultiplier);
            }
        }
        else if (_vanillaWahMultiplier != null && !ReferenceEquals(current, _vanillaWahMultiplier))
        {
            field.SetValue(calc, _vanillaWahMultiplier);
            Log.Info("[CustomBalance] Wah Symphony multiplier restored to vanilla (Cho + Ki).", 2);
        }
    }

    // ---- Repeat Shot --------------------------------------------------------

    public static void RepeatCanonicalVarsPostfix(IEnumerable<DynamicVar>? __result)
    {
        if (!Config.IsEnabled(RevertIds.RepeatShot) || __result == null) return;
        foreach (DynamicVar? var in __result)
        {
            if (var != null && var.Name == DamageKey &&
                KnownRepeatDamage.Contains(var.BaseValue) && var.BaseValue != RepeatBaseDamage)
            {
                var.BaseValue = RepeatBaseDamage;
            }
        }
    }

    /// <summary>
    /// Replace RepeatShot.OnUpgrade while the revert is enabled. CardModel.UpgradeInternal
    /// increments CurrentUpgradeLevel BEFORE calling OnUpgrade, so the DynamicVars getter
    /// postfix may already have set Damage to the upgraded target. Skipping vanilla's +3
    /// prevents double-applying the upgrade (13/15 -> 20, not 23).
    /// </summary>
    public static bool RepeatOnUpgradePrefix(CardModel? __instance)
    {
        if (!Config.IsEnabled(RevertIds.RepeatShot) || __instance == null || !IsRepeat(__instance)) return true;
        if (__instance.DynamicVars.TryGetValue(DamageKey, out DynamicVar? var) && var != null &&
            KnownRepeatDamage.Contains(var.BaseValue))
        {
            var.BaseValue = RepeatUpgradedDamage;
        }
        return false; // skip vanilla +3 damage
    }

    public static void RepeatUpgradeInternalPostfix(CardModel? __instance)
    {
        if (!Config.IsEnabled(RevertIds.RepeatShot) || __instance == null || !IsRepeat(__instance)) return;
        EnforceRepeatDamage(__instance, __instance.DynamicVars);
    }

    public static void RepeatDynamicVarsPostfix(CardModel? __instance, DynamicVarSet? __result)
    {
        if (!Config.IsEnabled(RevertIds.RepeatShot) || __instance == null || __result == null || !IsRepeat(__instance)) return;
        EnforceRepeatDamage(__instance, __result);
    }

    public static void RepeatOnPlayPrefix(CardModel? __instance)
    {
        if (!Config.IsEnabled(RevertIds.RepeatShot) || __instance == null || !IsRepeat(__instance)) return;
        EnforceRepeatDamage(__instance, __instance.DynamicVars);
    }

    private static void EnforceRepeatDamage(CardModel card, DynamicVarSet vars)
    {
        if (!vars.TryGetValue(DamageKey, out DynamicVar? var) || var == null) return;
        decimal expected = card.IsUpgraded ? RepeatUpgradedDamage : RepeatBaseDamage;
        if (KnownRepeatDamage.Contains(var.BaseValue) && var.BaseValue != expected)
        {
            var.BaseValue = expected;
        }
    }

    // ---- Melodic Shot -------------------------------------------------------

    /// <summary>
    /// Replace MelodicShot.OnUpgrade regardless of the toggle. CardModel.UpgradeInternal
    /// increments CurrentUpgradeLevel before OnUpgrade, so the DynamicVars getter postfix
    /// may already have set Damage to the target value. Skipping vanilla's +2 prevents
    /// double-applying the upgrade (12 -> 16 with revert off, 13 -> 15 with revert on).
    /// </summary>
    public static bool MelodicOnUpgradePrefix(CardModel? __instance)
    {
        if (__instance == null || !IsMelodic(__instance)) return true;

        bool revert = Config.IsEnabled(RevertIds.MelodicShot);
        decimal expected = revert ? MelodicUpgradedDamage : 14m;

        if (__instance.DynamicVars.TryGetValue(DamageKey, out DynamicVar? var) && var != null &&
            KnownMelodicDamage.Contains(var.BaseValue))
        {
            var.BaseValue = expected;
        }
        if (revert && __instance.IsMutable)
        {
            __instance.EnergyCost.UpgradeBy(MelodicUpgradedCost - __instance.EnergyCost.GetWithModifiers(CostModifiers.None));
        }
        return false; // skip vanilla +2 damage / no cost reduction
    }

    public static void MelodicUpgradeInternalPostfix(CardModel? __instance)
    {
        if (__instance == null || !IsMelodic(__instance)) return;
        EnforceMelodicUpgrade(__instance, __instance.DynamicVars);
    }

    public static void MelodicDynamicVarsPostfix(CardModel? __instance, DynamicVarSet? __result)
    {
        if (__instance == null || __result == null || !IsMelodic(__instance)) return;
        EnforceMelodicUpgrade(__instance, __result);
    }

    public static void MelodicOnPlayPrefix(CardModel? __instance)
    {
        if (__instance == null || !IsMelodic(__instance)) return;
        EnforceMelodicUpgrade(__instance, __instance.DynamicVars);
    }

    private static void EnforceMelodicUpgrade(CardModel card, DynamicVarSet vars)
    {
        if (!card.IsUpgraded) return;
        bool revert = Config.IsEnabled(RevertIds.MelodicShot);

        if (vars.TryGetValue(DamageKey, out DynamicVar? var) && var != null &&
            KnownMelodicDamage.Contains(var.BaseValue))
        {
            decimal expected = revert ? MelodicUpgradedDamage : 14m;
            if (var.BaseValue != expected) var.BaseValue = expected;
        }

        if (card.IsMutable)
        {
            int expectedCost = revert ? MelodicUpgradedCost : 1;
            int current = card.EnergyCost.GetWithModifiers(CostModifiers.None);
            if ((current == 0 || current == 1) && current != expectedCost)
            {
                card.EnergyCost.SetCustomBaseCost(expectedCost);
            }
        }
    }
}

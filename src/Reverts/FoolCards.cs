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

    // Repeat Shot: vanilla 13 (+3 -> 16), revert 15 (+5 -> 20).
    internal const decimal RepeatBaseDamage = 15m;
    internal const decimal RepeatUpgradedDamage = 20m;
    private const decimal VanillaRepeatBaseDamage = 13m;
    private const decimal VanillaRepeatUpgradeDelta = 3m;
    private const decimal RepeatUpgradeDelta = 5m;

    // Melodic Shot: vanilla 12 (+2 -> 14, 1 cost), revert 12 (+1 -> 13, 0 cost).
    internal const decimal MelodicBaseDamage = 12m;
    internal const decimal MelodicUpgradedDamage = 13m;
    internal const int MelodicUpgradedCost = 0;
    private const decimal VanillaMelodicUpgradedDamage = 14m;
    private const int VanillaMelodicUpgradedCost = 1;
    private const int MelodicBaseCost = 1;

    // Known v0.114+/v0.115+ values (18/23 and 16 are double-upgrade artifacts of v1.0.0,
    // included so any already-corrupted in-memory card self-heals); guards only rewrite these.
    private static readonly decimal[] KnownRepeatDamage = { 13m, 15m, 16m, 18m, 20m, 23m };
    private static readonly decimal[] KnownMelodicDamage = { 12m, 13m, 14m, 16m };

    private static readonly FieldInfo? MultiplierField = typeof(CalculatedVar)
        .GetField("_multiplierCalc", BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly FieldInfo? DynamicVarsField = typeof(CardModel)
        .GetField("_dynamicVars", BindingFlags.Instance | BindingFlags.NonPublic);

    private static readonly Func<CardModel, Creature?, decimal> RevertedWahMultiplier = CountWahChoKiCards;
    private static Func<CardModel, Creature?, decimal>? _vanillaWahMultiplier;

    // While vanilla OnUpgrade runs, DynamicVars holds the pre-upgrade base value and vanilla
    // applies its own delta (which sets WasJustUpgraded for the green preview highlight).
    // Suppress our getter guard during that window so it cannot wipe the vanilla delta.
    [ThreadStatic] private static bool _inRepeatOnUpgrade;
    [ThreadStatic] private static bool _inMelodicOnUpgrade;

    private static bool _lastRepeatToggle;
    private static bool _lastMelodicToggle;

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

        _lastRepeatToggle = Config.IsEnabled(RevertIds.RepeatShot);
        _lastMelodicToggle = Config.IsEnabled(RevertIds.MelodicShot);

        // Canonical models cache DynamicVars on first access, so a toggle flip can leave a
        // stale 15/13 behind. Invalidate the canonical cache on toggle changes.
        harmony.Patch(TypeLookup.RequireGetter(typeof(CardModel), "DynamicVars"),
            prefix: new HarmonyMethod(typeof(FoolCards), nameof(DynamicVarsPrefix)),
            postfix: new HarmonyMethod(typeof(FoolCards), nameof(DynamicVarsPostfix)));

        // Wah Symphony
        harmony.Patch(TypeLookup.RequireGetter(_wahType, "CanonicalVars"),
            postfix: new HarmonyMethod(typeof(FoolCards), nameof(WahCanonicalVarsPostfix)));
        harmony.Patch(TypeLookup.RequireMethod(_wahType, "OnPlay"),
            prefix: new HarmonyMethod(typeof(FoolCards), nameof(WahOnPlayPrefix)));
        harmony.Patch(TypeLookup.RequireGetter(_wahType, "ExtraHoverTips"),
            postfix: new HarmonyMethod(typeof(FoolCards), nameof(WahExtraHoverTipsPostfix)));

        // Repeat Shot: base value follows the toggle; vanilla OnUpgrade still runs so its
        // UpgradeValueBy sets WasJustUpgraded (green highlight), then we add the remaining delta.
        harmony.Patch(TypeLookup.RequireGetter(_repeatType, "CanonicalVars"),
            postfix: new HarmonyMethod(typeof(FoolCards), nameof(RepeatCanonicalVarsPostfix)));
        harmony.Patch(TypeLookup.RequireMethod(_repeatType, "OnUpgrade"),
            prefix: new HarmonyMethod(typeof(FoolCards), nameof(RepeatOnUpgradePrefix)),
            postfix: new HarmonyMethod(typeof(FoolCards), nameof(RepeatOnUpgradePostfix)));
        harmony.Patch(TypeLookup.RequireMethod(typeof(CardModel), "UpgradeInternal"),
            postfix: new HarmonyMethod(typeof(FoolCards), nameof(RepeatUpgradeInternalPostfix)));
        harmony.Patch(TypeLookup.RequireMethod(_repeatType, "OnPlay"),
            prefix: new HarmonyMethod(typeof(FoolCards), nameof(RepeatOnPlayPrefix)));

        // Melodic Shot: same approach, plus EnergyCost.UpgradeBy(-1) for the green 0-cost preview.
        harmony.Patch(TypeLookup.RequireMethod(_melodicType, "OnUpgrade"),
            prefix: new HarmonyMethod(typeof(FoolCards), nameof(MelodicOnUpgradePrefix)),
            postfix: new HarmonyMethod(typeof(FoolCards), nameof(MelodicOnUpgradePostfix)));
        harmony.Patch(TypeLookup.RequireMethod(typeof(CardModel), "UpgradeInternal"),
            postfix: new HarmonyMethod(typeof(FoolCards), nameof(MelodicUpgradeInternalPostfix)));
        harmony.Patch(TypeLookup.RequireMethod(_melodicType, "OnPlay"),
            prefix: new HarmonyMethod(typeof(FoolCards), nameof(MelodicOnPlayPrefix)));
    }

    private static bool IsWah(CardModel card) => _wahType != null ? card.GetType() == _wahType : card.GetType().Name == "WahSymphony";
    private static bool IsRepeat(CardModel card) => _repeatType != null ? card.GetType() == _repeatType : card.GetType().Name == "RepeatShot";
    private static bool IsMelodic(CardModel card) => _melodicType != null ? card.GetType() == _melodicType : card.GetType().Name == "MelodicShot";

    // ---- Shared DynamicVars guard -------------------------------------------

    [HarmonyPriority(Priority.First)]
    public static void DynamicVarsPrefix(CardModel? __instance)
    {
        if (__instance == null || __instance.IsMutable) return;
        FieldInfo? field = DynamicVarsField;
        if (field == null) return;

        if (IsRepeat(__instance))
        {
            bool enabled = Config.IsEnabled(RevertIds.RepeatShot);
            if (enabled != _lastRepeatToggle)
            {
                _lastRepeatToggle = enabled;
                field.SetValue(__instance, null);
            }
        }
        else if (IsMelodic(__instance))
        {
            bool enabled = Config.IsEnabled(RevertIds.MelodicShot);
            if (enabled != _lastMelodicToggle)
            {
                _lastMelodicToggle = enabled;
                field.SetValue(__instance, null);
            }
        }
    }

    public static void DynamicVarsPostfix(CardModel? __instance, DynamicVarSet? __result)
    {
        if (__instance == null || __result == null) return;
        if (IsWah(__instance))
        {
            if (Config.IsEnabled(RevertIds.WahSymphony) &&
                __result.TryGetValue(CalculatedDamageKey, out DynamicVar? var) && var is CalculatedVar calc)
            {
                EnforceWahMultiplier(calc, true);
            }
        }
        else if (IsRepeat(__instance))
        {
            if (!_inRepeatOnUpgrade) EnforceRepeatDamage(__instance, __result);
        }
        else if (IsMelodic(__instance))
        {
            if (!_inMelodicOnUpgrade) EnforceMelodicUpgrade(__instance, __result);
        }
    }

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
        if (!Config.IsEnabled(RevertIds.WahSymphony) || __instance == null || !IsWah(__instance) || __result == null) return;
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

    public static bool RepeatOnUpgradePrefix(CardModel? __instance)
    {
        _inRepeatOnUpgrade = true;
        return true; // vanilla +3 runs on the toggle-correct base value
    }

    /// <summary>
    /// Vanilla OnUpgrade applied +3 via UpgradeValueBy (which sets WasJustUpgraded = true).
    /// Add the remaining +2 the same way so 15 -> 18 -> 20 stays highlighted green.
    /// </summary>
    public static void RepeatOnUpgradePostfix(CardModel? __instance)
    {
        try
        {
            if (!Config.IsEnabled(RevertIds.RepeatShot) || __instance == null || !IsRepeat(__instance)) return;
            if (__instance.DynamicVars.TryGetValue(DamageKey, out DynamicVar? var) && var != null &&
                var.BaseValue == RepeatBaseDamage + VanillaRepeatUpgradeDelta)
            {
                var.UpgradeValueBy(RepeatUpgradeDelta - VanillaRepeatUpgradeDelta);
            }
        }
        finally
        {
            _inRepeatOnUpgrade = false;
        }
    }

    public static void RepeatUpgradeInternalPostfix(CardModel? __instance)
    {
        if (!Config.IsEnabled(RevertIds.RepeatShot) || __instance == null || !IsRepeat(__instance)) return;
        EnforceRepeatDamage(__instance, __instance.DynamicVars);
    }

    public static void RepeatOnPlayPrefix(CardModel? __instance)
    {
        if (!Config.IsEnabled(RevertIds.RepeatShot) || __instance == null || !IsRepeat(__instance)) return;
        EnforceRepeatDamage(__instance, __instance.DynamicVars);
    }

    private static void EnforceRepeatDamage(CardModel card, DynamicVarSet vars)
    {
        if (!vars.TryGetValue(DamageKey, out DynamicVar? var) || var == null) return;
        bool revert = Config.IsEnabled(RevertIds.RepeatShot);
        decimal baseExpected = revert ? RepeatBaseDamage : VanillaRepeatBaseDamage;
        decimal expected = card.IsUpgraded
            ? baseExpected + (revert ? RepeatUpgradeDelta : VanillaRepeatUpgradeDelta)
            : baseExpected;
        if (KnownRepeatDamage.Contains(var.BaseValue) && var.BaseValue != expected)
        {
            // BaseValue setter does not clear WasJustUpgraded, so green upgrade highlights survive
            // a toggle flip on an already-upgraded in-memory card.
            var.BaseValue = expected;
        }
    }

    // ---- Melodic Shot -------------------------------------------------------

    /// <summary>
    /// Let vanilla +2 run first (setting WasJustUpgraded), then adjust damage to 13 and
    /// reduce the upgraded cost to 0 via UpgradeBy so both numbers highlight green.
    /// </summary>
    public static bool MelodicOnUpgradePrefix(CardModel? __instance)
    {
        _inMelodicOnUpgrade = true;
        return true; // vanilla +2 runs on the toggle-correct base value
    }

    public static void MelodicOnUpgradePostfix(CardModel? __instance)
    {
        try
        {
            if (!Config.IsEnabled(RevertIds.MelodicShot) || __instance == null || !IsMelodic(__instance)) return;

            if (__instance.DynamicVars.TryGetValue(DamageKey, out DynamicVar? var) && var != null &&
                var.BaseValue == VanillaMelodicUpgradedDamage)
            {
                var.UpgradeValueBy(MelodicUpgradedDamage - VanillaMelodicUpgradedDamage);
            }
            if (__instance.IsMutable &&
                __instance.EnergyCost.GetWithModifiers(CostModifiers.None) == VanillaMelodicUpgradedCost)
            {
                __instance.EnergyCost.UpgradeBy(MelodicUpgradedCost - VanillaMelodicUpgradedCost);
            }
        }
        finally
        {
            _inMelodicOnUpgrade = false;
        }
    }

    public static void MelodicUpgradeInternalPostfix(CardModel? __instance)
    {
        if (__instance == null || !IsMelodic(__instance)) return;
        EnforceMelodicUpgrade(__instance, __instance.DynamicVars);
    }

    public static void MelodicOnPlayPrefix(CardModel? __instance)
    {
        if (__instance == null || !IsMelodic(__instance)) return;
        EnforceMelodicUpgrade(__instance, __instance.DynamicVars);
    }

    private static void EnforceMelodicUpgrade(CardModel card, DynamicVarSet vars)
    {
        bool revert = Config.IsEnabled(RevertIds.MelodicShot);

        if (vars.TryGetValue(DamageKey, out DynamicVar? var) && var != null)
        {
            decimal expected = !card.IsUpgraded
                ? MelodicBaseDamage
                : (revert ? MelodicUpgradedDamage : VanillaMelodicUpgradedDamage);
            if (KnownMelodicDamage.Contains(var.BaseValue) && var.BaseValue != expected)
            {
                var.BaseValue = expected;
            }
        }

        if (card.IsMutable)
        {
            int expectedCost = !card.IsUpgraded
                ? MelodicBaseCost
                : (revert ? MelodicUpgradedCost : VanillaMelodicUpgradedCost);
            int current = card.EnergyCost.GetWithModifiers(CostModifiers.None);
            if ((current == MelodicUpgradedCost || current == MelodicBaseCost) && current != expectedCost)
            {
                card.EnergyCost.SetCustomBaseCost(expectedCost);
            }
        }
    }
}

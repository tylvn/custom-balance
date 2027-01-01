using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Relics;

namespace CustomBalance.Reverts;

/// <summary>
/// Regalite (君王矿石): "Whenever you create a card, gain 2 Block" instead of
/// "The first time you create a card each turn, gain 4 Block".
/// </summary>
internal static class Regalite
{
    public const decimal BlockAmount = 2m;
    private const decimal VanillaBlockAmount = 4m;
    private static readonly decimal[] KnownBlockValues = { 2m, 4m };
    private static Type? _regaliteType;
    private static FieldInfo? _usedThisTurnField;

    public static void Install(Harmony harmony)
    {
        _regaliteType = TypeLookup.Find<RelicModel>(
            "MegaCrit.Sts2.Core.Models.Relics.Regalite", "Regalite")
            ?? throw new TypeLoadException("Regalite (RelicModel) was not found in sts2.dll");

        _usedThisTurnField = _regaliteType.GetField("_usedThisTurn", BindingFlags.Instance | BindingFlags.NonPublic);

        // Keep the vanilla body running so postfixes from StatTheRelics, RelicTracker and
        // RelicLedger are not skipped; only neutralise the per-turn guard around it.
        harmony.Patch(TypeLookup.RequireMethod(_regaliteType, "AfterCardGeneratedForCombat"),
            prefix: new HarmonyMethod(typeof(Regalite), nameof(AfterCardGeneratedForCombatPrefix)),
            postfix: new HarmonyMethod(typeof(Regalite), nameof(AfterCardGeneratedForCombatPostfix)));
        harmony.Patch(TypeLookup.RequireGetter(_regaliteType, "CanonicalVars"),
            postfix: new HarmonyMethod(typeof(Regalite), nameof(CanonicalVarsPostfix)));
        harmony.Patch(TypeLookup.RequireGetter(typeof(RelicModel), "DynamicVars"),
            postfix: new HarmonyMethod(typeof(Regalite), nameof(DynamicVarsPostfix)));
    }

    private static bool IsRegalite(RelicModel relic)
    {
        return _regaliteType != null && _regaliteType.IsInstanceOfType(relic);
    }

    /// <summary>
    /// Clears the vanilla "used this turn" flag right before the original method runs so
    /// the 2-Block trigger fires on every player-created card while leaving the vanilla
    /// method and other mods' postfixes intact.
    /// </summary>
    private static bool AfterCardGeneratedForCombatPrefix(object __instance, Player? creator)
    {
        if (Config.IsEnabled(RevertIds.Regalite) &&
            __instance is RelicModel relic && IsRegalite(relic) &&
            creator != null && creator == relic.Owner)
        {
            SetUsedThisTurn(relic, false);
        }
        return true;
    }

    /// <summary>
    /// Leaves _usedThisTurn false after vanilla sets it true so readiness/prediction mods
    /// (RelicCues, RandomForeseer) stay aligned with the per-card behaviour.
    /// </summary>
    private static void AfterCardGeneratedForCombatPostfix(object __instance)
    {
        if (Config.IsEnabled(RevertIds.Regalite) &&
            __instance is RelicModel relic && IsRegalite(relic))
        {
            SetUsedThisTurn(relic, false);
        }
    }

    private static void SetUsedThisTurn(RelicModel relic, bool value)
    {
        try
        {
            _usedThisTurnField ??= _regaliteType?.GetField("_usedThisTurn", BindingFlags.Instance | BindingFlags.NonPublic);
            _usedThisTurnField?.SetValue(relic, value);
        }
        catch (Exception ex)
        {
            Log.Warn($"[CustomBalance] Could not update Regalite._usedThisTurn: {ex.GetType().Name}: {ex.Message}", 2);
        }
    }

    private static void CanonicalVarsPostfix(ref IEnumerable<DynamicVar> __result)
    {
        if (__result == null) return;
        decimal expected = Config.IsEnabled(RevertIds.Regalite) ? BlockAmount : VanillaBlockAmount;
        foreach (DynamicVar? var in __result)
        {
            if (var != null && var.Name == BlockVar.defaultName &&
                KnownBlockValues.Contains(var.BaseValue) && var.BaseValue != expected)
            {
                var.BaseValue = expected;
            }
        }
    }

    private static void DynamicVarsPostfix(object __instance, DynamicVarSet __result)
    {
        if (__instance is not RelicModel relic || !IsRegalite(relic)) return;

        decimal expected = Config.IsEnabled(RevertIds.Regalite) ? BlockAmount : VanillaBlockAmount;
        if (__result.TryGetValue(BlockVar.defaultName, out DynamicVar? var) &&
            var != null && KnownBlockValues.Contains(var.BaseValue) && var.BaseValue != expected)
        {
            var.BaseValue = expected;
        }
    }
}

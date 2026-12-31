using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Relics;
using MegaCrit.Sts2.Core.ValueProps;

namespace CustomBalance.Reverts;

/// <summary>
/// Regalite (君王矿石): "Whenever you create a card, gain 2 Block" instead of
/// "The first time you create a card each turn, gain 4 Block".
/// </summary>
internal static class Regalite
{
    public const decimal BlockAmount = 2m;
    private static Type? _regaliteType;

    public static void Install(Harmony harmony)
    {
        _regaliteType = TypeLookup.Find<RelicModel>(
            "MegaCrit.Sts2.Core.Models.Relics.Regalite", "Regalite")
            ?? throw new TypeLoadException("Regalite (RelicModel) was not found in sts2.dll");

        harmony.Patch(TypeLookup.RequireMethod(_regaliteType, "AfterCardGeneratedForCombat"),
            prefix: new HarmonyMethod(typeof(Regalite), nameof(AfterCardGeneratedForCombatPrefix)));
        harmony.Patch(TypeLookup.RequireGetter(_regaliteType, "CanonicalVars"),
            prefix: new HarmonyMethod(typeof(Regalite), nameof(CanonicalVarsPrefix)));
        harmony.Patch(TypeLookup.RequireGetter(typeof(RelicModel), "DynamicVars"),
            postfix: new HarmonyMethod(typeof(Regalite), nameof(DynamicVarsPostfix)));
    }

    private static bool IsRegalite(RelicModel relic)
    {
        return _regaliteType != null && _regaliteType.IsInstanceOfType(relic);
    }

    private static bool AfterCardGeneratedForCombatPrefix(object __instance, Player? creator, ref Task __result)
    {
        if (!Config.IsEnabled(RevertIds.Regalite) ||
            __instance is not RelicModel relic || !IsRegalite(relic))
        {
            return true;
        }

        if (creator == null || creator != relic.Owner)
        {
            __result = Task.CompletedTask;
            return false;
        }

        __result = GainBlockForGeneratedCard(relic);
        return false;
    }

    private static async Task GainBlockForGeneratedCard(RelicModel relic)
    {
        try
        {
            relic.Flash();
            await CreatureCmd.GainBlock(relic.Owner.Creature, GetBlockVar(relic), null, fast: true);
        }
        catch (Exception ex)
        {
            Log.Error($"[CustomBalance] Regalite failed to grant Block: {ex.GetType().Name}: {ex.Message}\n{ex.StackTrace}", 2);
        }
    }

    private static BlockVar GetBlockVar(RelicModel relic)
    {
        try
        {
            if (relic.DynamicVars.TryGetValue(BlockVar.defaultName, out DynamicVar? var) &&
                var is BlockVar blockVar && blockVar.BaseValue > 0m)
            {
                return blockVar;
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"[CustomBalance] Could not read Regalite 'Block' var: {ex.Message}; using {BlockAmount}.", 2);
        }
        return new BlockVar(BlockAmount, ValueProp.Unpowered);
    }

    private static bool CanonicalVarsPrefix(ref IEnumerable<DynamicVar> __result)
    {
        if (!Config.IsEnabled(RevertIds.Regalite))
        {
            return true;
        }
        __result = new DynamicVar[] { new BlockVar(BlockAmount, ValueProp.Unpowered) };
        return false;
    }

    private static void DynamicVarsPostfix(object __instance, DynamicVarSet __result)
    {
        if (!Config.IsEnabled(RevertIds.Regalite) ||
            __instance is not RelicModel relic || !IsRegalite(relic))
        {
            return;
        }

        if (__result.TryGetValue(BlockVar.defaultName, out DynamicVar? var) &&
            var != null && var.BaseValue != BlockAmount)
        {
            var.BaseValue = BlockAmount;
        }
    }
}

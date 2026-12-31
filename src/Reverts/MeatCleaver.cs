using System;
using System.Diagnostics;
using System.Reflection;
using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.RestSite;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Logging;

namespace CustomBalance.Reverts;

/// <summary>
/// Meat Cleaver / Cook: remove 2 cards and gain 9 Max HP (vanilla 5).
/// Uses a description postfix + stateless runtime guard rather than IL constant rewriting,
/// so the toggle works immediately without a restart and stat-tracking mods still observe
/// the real Max HP delta.
/// </summary>
internal static class MeatCleaver
{
    public const int RevertedMaxHp = 9;
    public const int VanillaMaxHp = 5;
    private static bool _guardVerified;

    public static void Install(Harmony harmony)
    {
        MethodInfo descriptionGetter = TypeLookup.RequireGetter(typeof(CookRestSiteOption), "Description");
        harmony.Patch(descriptionGetter,
            postfix: new HarmonyMethod(typeof(MeatCleaver), nameof(DescriptionPostfix)));

        MethodInfo gainMaxHp = typeof(CreatureCmd).GetMethod(
            "GainMaxHp", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
            ?? throw new MissingMethodException("CreatureCmd.GainMaxHp was not found");
        harmony.Patch(gainMaxHp,
            prefix: new HarmonyMethod(typeof(MeatCleaver), nameof(GainMaxHpPrefix)));
    }

    public static void DescriptionPostfix(CookRestSiteOption __instance, LocString __result)
    {
        if (!Config.IsEnabled(RevertIds.MeatCleaver) || __result == null || !__instance.IsEnabled)
        {
            return;
        }
        __result.Add("MaxHp", RevertedMaxHp);
    }

    public static bool GainMaxHpPrefix(ref decimal amount)
    {
        if (!Config.IsEnabled(RevertIds.MeatCleaver) || amount != VanillaMaxHp)
        {
            return true;
        }

        try
        {
            StackTrace trace = new StackTrace(fNeedFileInfo: false);
            int frames = Math.Min(trace.FrameCount, 16);
            for (int i = 0; i < frames; i++)
            {
                string? declaringType = trace.GetFrame(i)?.GetMethod()?.DeclaringType?.FullName;
                if (declaringType != null && declaringType.Contains("CookRestSiteOption", StringComparison.Ordinal))
                {
                    amount = RevertedMaxHp;
                    if (!_guardVerified)
                    {
                        _guardVerified = true;
                        Log.Info($"[CustomBalance] Meat Cleaver runtime guard active: Cook {VanillaMaxHp} -> {RevertedMaxHp} Max HP.", 2);
                    }
                    break;
                }
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"[CustomBalance] Meat Cleaver runtime guard skipped: {ex.GetType().Name}: {ex.Message}", 2);
        }

        return true;
    }
}

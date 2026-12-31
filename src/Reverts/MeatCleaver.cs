using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Reflection.Emit;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.RestSite;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Logging;

namespace CustomBalance.Reverts;

/// <summary>
/// Meat Cleaver / Cook: remove 2 cards and gain 9 Max HP (vanilla 5).
///
/// Vanilla CookRestSiteOption stores _maxHpGain as a private const int = 5, inlined into
/// two call sites:
///   1. get_Description(): locString.Add("MaxHp", 5m) -> every language's {MaxHp} token.
///   2. &lt;OnSelect&gt;d__*.MoveNext(): CreatureCmd.GainMaxHp(owner.Creature, 5m).
/// The static "Cook" keyword hover tip / Compendium entry (static_hover_tips:COOK.description)
/// hard-codes the same number as plain text.
///
/// Both IL constants are replaced with a call to <see cref="CurrentMaxHp"/>, so the toggle
/// works immediately without a restart; the hover tip / Compendium text is rewritten at
/// lookup time; and a stateless runtime guard plus Cook delta verification protect the
/// actual Max HP gain. Stat-tracking mods still observe the real Max HP delta.
/// </summary>
internal static class MeatCleaver
{
    public const int RevertedMaxHp = 9;
    public const int VanillaMaxHp = 5;
    internal const string CookTipKey = "COOK.description";
    private const string StaticHoverTipsTable = "static_hover_tips";

    private static readonly FieldInfo? TableNameField =
        typeof(LocTable).GetField("_name", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
    private static readonly PropertyInfo? OwnerProperty =
        typeof(RestSiteOption).GetProperty("Owner", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
    private static readonly MethodInfo CurrentMaxHpMethod =
        typeof(MeatCleaver).GetMethod(nameof(CurrentMaxHp), BindingFlags.Static | BindingFlags.Public)!;

    private static bool _guardVerified;
    private static bool _tipVerified;
    private static bool _cookRuntimeVerified;

    /// <summary>IL replacement target: toggle-aware Max HP gain for Cook.</summary>
    public static int CurrentMaxHp() =>
        Config.IsEnabled(RevertIds.MeatCleaver) ? RevertedMaxHp : VanillaMaxHp;

    public static void Install(Harmony harmony)
    {
        MethodInfo descriptionGetter = TypeLookup.RequireGetter(typeof(CookRestSiteOption), "Description");
        harmony.Patch(descriptionGetter,
            postfix: new HarmonyMethod(typeof(MeatCleaver), nameof(DescriptionPostfix)),
            transpiler: new HarmonyMethod(typeof(MeatCleaver), nameof(DescriptionTranspiler)));

        Type stateMachine = FindCookStateMachine()
            ?? throw new TypeLoadException("CookRestSiteOption.<OnSelect>d__* state machine was not found");
        MethodInfo moveNext = stateMachine.GetMethod(
            "MoveNext", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            ?? throw new MissingMethodException(stateMachine.FullName + ".MoveNext was not found");
        harmony.Patch(moveNext,
            transpiler: new HarmonyMethod(typeof(MeatCleaver), nameof(CookMoveNextTranspiler)));

        MethodInfo gainMaxHp = typeof(CreatureCmd).GetMethod(
            "GainMaxHp", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
            ?? throw new MissingMethodException("CreatureCmd.GainMaxHp was not found");
        harmony.Patch(gainMaxHp,
            prefix: new HarmonyMethod(typeof(MeatCleaver), nameof(GainMaxHpPrefix)));

        MethodInfo getRawText = typeof(LocTable).GetMethod(
            "GetRawText", BindingFlags.Instance | BindingFlags.Public, null, new[] { typeof(string) }, null)
            ?? throw new MissingMethodException("LocTable.GetRawText(string) was not found");
        harmony.Patch(getRawText,
            postfix: new HarmonyMethod(typeof(MeatCleaver), nameof(LocRawTextPostfix)));

        MethodInfo onSelect = TypeLookup.RequireMethod(typeof(CookRestSiteOption), "OnSelect");
        harmony.Patch(onSelect,
            prefix: new HarmonyMethod(typeof(MeatCleaver), nameof(OnSelectPrefix)),
            postfix: new HarmonyMethod(typeof(MeatCleaver), nameof(OnSelectPostfix)));

        Log.Info($"[CustomBalance] Meat Cleaver installed: Cook {{MaxHp}} / GainMaxHp = {RevertedMaxHp} (vanilla {VanillaMaxHp}), toggle-aware.", 2);
    }

    private static Type? FindCookStateMachine()
    {
        foreach (Type nested in typeof(CookRestSiteOption).GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic))
        {
            if (nested.Name.StartsWith("<OnSelect>d__", StringComparison.Ordinal) &&
                nested.GetMethod("MoveNext", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) != null)
            {
                return nested;
            }
        }
        return null;
    }

    /// <summary>Last-chance enforcement after the original Description getter returns.</summary>
    public static void DescriptionPostfix(CookRestSiteOption __instance, LocString __result)
    {
        if (!Config.IsEnabled(RevertIds.MeatCleaver) || __result == null || !__instance.IsEnabled)
        {
            return;
        }
        __result.Add("MaxHp", RevertedMaxHp);
    }

    /// <summary>Replace the integer loaded for the "MaxHp" dynamic variable in Description.</summary>
    public static IEnumerable<CodeInstruction> DescriptionTranspiler(IEnumerable<CodeInstruction> instructions)
    {
        List<CodeInstruction> codes = new List<CodeInstruction>(instructions);
        int patched = 0;

        for (int i = 0; i < codes.Count && patched == 0; i++)
        {
            if (codes[i].opcode != OpCodes.Ldstr || !(codes[i].operand is string key) || key != "MaxHp")
            {
                continue;
            }

            for (int j = i + 1; j <= Math.Min(i + 4, codes.Count - 2); j++)
            {
                if (IsDecimalFromIntCtor(codes[j]) && j > 0 && IsIntConstant(codes[j - 1]))
                {
                    codes[j - 1] = WithCurrentMaxHpCall(codes[j - 1]);
                    patched++;
                    break;
                }
            }
        }

        if (patched == 0)
        {
            Log.Warn("[CustomBalance] Cook Description IL pattern not matched; relying on DescriptionPostfix.", 2);
        }
        return codes;
    }

    /// <summary>
    /// Replace the integer loaded right before CreatureCmd.GainMaxHp in the async
    /// OnSelect state machine's MoveNext.
    /// </summary>
    public static IEnumerable<CodeInstruction> CookMoveNextTranspiler(IEnumerable<CodeInstruction> instructions)
    {
        List<CodeInstruction> codes = new List<CodeInstruction>(instructions);
        int patched = 0;

        for (int i = 0; i < codes.Count; i++)
        {
            if (codes[i].opcode != OpCodes.Call ||
                codes[i].operand is not MethodInfo target ||
                target.DeclaringType != typeof(CreatureCmd) ||
                target.Name != "GainMaxHp")
            {
                continue;
            }

            int start = Math.Max(0, i - 4);
            for (int j = i - 1; j >= start; j--)
            {
                if (!IsDecimalFromIntCtor(codes[j]))
                {
                    continue;
                }

                if (j > 0 && IsIntConstant(codes[j - 1]))
                {
                    codes[j - 1] = WithCurrentMaxHpCall(codes[j - 1]);
                    patched++;
                }
                break;
            }
        }

        if (patched == 0)
        {
            Log.Warn("[CustomBalance] Cook GainMaxHp IL pattern not matched; relying on runtime guard.", 2);
        }
        return codes;
    }

    /// <summary>
    /// Stateless last-chance guard: only when a vanilla 5 Max HP gain originates from
    /// CookRestSiteOption's async state machine, change the amount to 9. All other callers
    /// are untouched.
    /// </summary>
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

    /// <summary>
    /// Rewrites the static "Cook" keyword hover tip / Compendium entry
    /// (static_hover_tips:COOK.description), which hard-codes the Max HP number instead of
    /// using the {MaxHp} placeholder used by the Rest Site option description.
    /// </summary>
    public static void LocRawTextPostfix(LocTable __instance, string key, ref string __result)
    {
        if (!Config.IsEnabled(RevertIds.MeatCleaver) || __result == null || key != CookTipKey)
        {
            return;
        }

        try
        {
            string? tableName = TableNameField?.GetValue(__instance) as string;
            if (tableName != null && tableName != StaticHoverTipsTable)
            {
                return;
            }

            string rewritten = RewriteCookTip(__result);
            if (rewritten != __result)
            {
                __result = rewritten;
                if (!_tipVerified)
                {
                    _tipVerified = true;
                    Log.Info($"[CustomBalance] Cook hover tip / Compendium text patched: {VanillaMaxHp} -> {RevertedMaxHp}.", 2);
                }
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"[CustomBalance] Cook hover tip patch skipped: {ex.GetType().Name}: {ex.Message}", 2);
        }
    }

    internal static string RewriteCookTip(string text)
    {
        string tagged = $"[green]{VanillaMaxHp}[/green]";
        if (text.Contains(tagged, StringComparison.Ordinal))
        {
            return text.Replace(tagged, $"[green]{RevertedMaxHp}[/green]", StringComparison.Ordinal);
        }

        // Some locales already ship the reverted number; anything else carrying a
        // standalone "5" is the Max HP amount (the card count is always 2).
        if (!text.Contains(RevertedMaxHp.ToString(), StringComparison.Ordinal))
        {
            return Regex.Replace(text, @"(?<![0-9])" + VanillaMaxHp + @"(?![0-9])", RevertedMaxHp.ToString());
        }
        return text;
    }

    /// <summary>Observes a Cook selection and logs the real Max HP delta once.</summary>
    public static void OnSelectPrefix(CookRestSiteOption __instance, ref int __state)
    {
        __state = -1;
        try
        {
            __state = GetMaxHp(__instance);
        }
        catch
        {
            __state = -1;
        }
    }

    public static void OnSelectPostfix(CookRestSiteOption __instance, Task<bool> __result, int __state)
    {
        if (__result == null || __state < 0 || _cookRuntimeVerified)
        {
            return;
        }

        __result.ContinueWith(task =>
        {
            try
            {
                if (task.Status != TaskStatus.RanToCompletion || !task.Result)
                {
                    return;
                }

                int delta = GetMaxHp(__instance) - __state;
                int expected = CurrentMaxHp();
                if (delta == expected)
                {
                    _cookRuntimeVerified = true;
                    Log.Info($"[CustomBalance] Cook verified at runtime: Max HP {__state} -> {__state + delta} (+{delta}).", 2);
                }
                else if (delta > 0)
                {
                    _cookRuntimeVerified = true;
                    Log.Warn($"[CustomBalance] Cook gained +{delta} Max HP instead of +{expected}.", 2);
                }
            }
            catch
            {
                // Diagnostics only; never interfere with the Cook flow.
            }
        });
    }

    private static int GetMaxHp(CookRestSiteOption option)
    {
        Player? owner = OwnerProperty?.GetValue(option) as Player;
        return owner?.Creature?.MaxHp ?? -1;
    }

    private static CodeInstruction WithCurrentMaxHpCall(CodeInstruction original)
    {
        CodeInstruction replacement = new CodeInstruction(OpCodes.Call, CurrentMaxHpMethod);
        replacement.labels.AddRange(original.labels);
        replacement.blocks.AddRange(original.blocks);
        return replacement;
    }

    private static bool IsIntConstant(CodeInstruction instruction)
    {
        OpCode op = instruction.opcode;
        return op == OpCodes.Ldc_I4 || op == OpCodes.Ldc_I4_S || op == OpCodes.Ldc_I4_M1 ||
            (op.Value >= OpCodes.Ldc_I4_0.Value && op.Value <= OpCodes.Ldc_I4_8.Value);
    }

    private static bool IsDecimalFromIntCtor(CodeInstruction instruction)
    {
        if (instruction.opcode != OpCodes.Newobj || instruction.operand is not ConstructorInfo ctor)
        {
            return false;
        }

        if (ctor.DeclaringType != typeof(decimal))
        {
            return false;
        }

        ParameterInfo[] parameters = ctor.GetParameters();
        return parameters.Length == 1 && parameters[0].ParameterType == typeof(int);
    }
}

using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;

namespace CustomBalance;

/// <summary>
/// Keeps the "Wah Symphony" revert compatible with Fool Melody Replacer
/// (Steam Workshop 3839332861).
///
/// FMR rewrites the vanilla LocTable.GetRawText string through SHA256-keyed rules into
/// SmartFormat tokens ({MelodyWa}, {MelodyCho}, {MelodyKi}), which its MelodySource
/// formatter renders as configured melody names / colored text / inline images. Because
/// the Wah revert replaces that raw string with the older Wah+Cho+Ki description, FMR's
/// hash rules no longer match and the melody display disappears.
///
/// When FMR is loaded and active, this bridge emits the same tokens in our reverted text
/// so FMR's formatter handles the display normally. No Assembly.Load or dynamic code is
/// used: FMR is only detected among already loaded AppDomain assemblies.
/// </summary>
internal static class MelodyTokenBridge
{
    private const string FmrAssemblyName = "FoolMelodyReplacer";
    private const string FmrPatchesType = "FoolMelodyReplacer.FoolMelodyReplacerCode.Patch.MelodyPatches";

    private static readonly string[] Tokens = { "{MelodyWa}", "{MelodyCho}", "{MelodyKi}" };
    private static readonly string[] LatinNames = { "Wah", "Cho", "Ki" };

    /// <summary>Exact melody words as they appear in Descriptions.g.cs for each language.</summary>
    private static readonly Dictionary<string, string[]> LanguageNames =
        new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            ["deu"] = new[] { "Wa", "Cho", "Ki" },
            ["jpn"] = new[] { "ワー", "チョ", "キ" },
            ["kor"] = new[] { "와", "초", "키" },
            ["rus"] = new[] { "Ва", "Чу", "Ки" },
            ["zhs"] = new[] { "哇", "啾", "叽" },
            ["zht"] = new[] { "哇", "啾", "嘰" },
        };

    private static bool _resolved;
    private static bool _active;

    public static bool IsActive()
    {
        if (_resolved) return _active;

        foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            if (!string.Equals(assembly.GetName().Name, FmrAssemblyName, StringComparison.Ordinal))
            {
                continue;
            }

            Type? patches = assembly.GetType(FmrPatchesType, throwOnError: false);
            PropertyInfo? enabled = patches?.GetProperty("Enabled", BindingFlags.Public | BindingFlags.Static);
            if (enabled?.GetValue(null) is bool active)
            {
                _active = active;
                // Only cache a positive result: FMR's initializer may still be running.
                if (active) _resolved = true;
            }
            return _active;
        }

        // FMR may still be initializing; keep checking on the next localization request.
        return false;
    }

    public static string Tokenize(string text, string? language)
    {
        if (string.IsNullOrEmpty(text) || !IsActive()) return text;

        if (language == null || !LanguageNames.TryGetValue(language, out string[]? names))
        {
            names = LatinNames;
        }

        StringBuilder result = new StringBuilder(text.Length + 48);
        int cursor = 0;
        for (int i = 0; i < Tokens.Length; i++)
        {
            int at = text.IndexOf(names[i], cursor, StringComparison.Ordinal);
            if (at < 0)
            {
                // Unexpected wording: leave the original string untouched rather than
                // emitting SmartFormat placeholders that cannot be resolved.
                return text;
            }
            result.Append(text, cursor, at - cursor).Append(Tokens[i]);
            cursor = at + names[i].Length;
        }
        result.Append(text, cursor, text.Length - cursor);
        return result.ToString();
    }
}

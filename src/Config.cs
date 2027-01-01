using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using MegaCrit.Sts2.Core.Logging;

namespace CustomBalance;

/// <summary>
/// Single source of truth for every toggle. Persisted as a BaseLib-compatible
/// <c>Dictionary&lt;string, string&gt;</c> JSON file at
/// <c>%AppData%/SlayTheSpire2/mod_configs/CustomBalance.cfg</c>, so the standalone UI,
/// the CustomCardBalance-embedded UI, BaseLib's Mod Settings menu and manual file edits
/// all share the same configuration.
/// </summary>
public static class Config
{
    public const string ModId = "CustomBalance";
    public const string ConfigFileName = "CustomBalance.cfg";
    public const string HarmonyId = "com.tylvn.sts2.CustomBalance";

    private static readonly object Gate = new object();
    private static readonly Stopwatch Watch = Stopwatch.StartNew();
    private static readonly Dictionary<string, bool> Values = CreateDefaults();
    private static SynchronizeCallbackVersion _synchronizeVersion = SynchronizeCallbackVersion.V0_110;
    private static DateTime _lastWriteUtc = DateTime.MinValue;
    // Sentinel must not be long.MinValue: `now - long.MinValue` overflows to a
    // negative number in unchecked arithmetic, which permanently short-circuits
    // ReloadIfChanged() and prevents external config edits from taking effect.
    private static long _lastCheckMs = -1000L;

    public static string ConfigPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "SlayTheSpire2",
        "mod_configs",
        ConfigFileName);

    public static SynchronizeCallbackVersion SynchronizeVersion
    {
        get
        {
            ReloadIfChanged();
            return _synchronizeVersion;
        }
    }

    private static Dictionary<string, bool> CreateDefaults()
    {
        return new Dictionary<string, bool>(StringComparer.Ordinal)
        {
            [RevertIds.BeautifulBracelet] = true,
            [RevertIds.SignetRing] = true,
            [RevertIds.Regalite] = true,
            [RevertIds.BrilliantScarf] = true,
            [RevertIds.MeatCleaver] = true,
            [RevertIds.Null] = true,
            [RevertIds.Synchronize] = true,
            [RevertIds.WahSymphony] = true,
            [RevertIds.RepeatShot] = true,
            [RevertIds.MelodicShot] = true,
        };
    }

    public static bool IsEnabled(string key)
    {
        ReloadIfChanged();
        lock (Gate)
        {
            return Values.TryGetValue(key, out bool value) && value;
        }
    }

    public static IReadOnlyDictionary<string, bool> Snapshot()
    {
        ReloadIfChanged();
        lock (Gate)
        {
            return new Dictionary<string, bool>(Values, StringComparer.Ordinal);
        }
    }

    public static SynchronizeCallbackVersion SnapshotSynchronizeVersion()
    {
        ReloadIfChanged();
        lock (Gate)
        {
            return _synchronizeVersion;
        }
    }

    public static void Initialize()
    {
        Load();
    }

    /// <summary>Called by hot-path patches at most twice per second.</summary>
    public static void ReloadIfChanged()
    {
        long now = Watch.ElapsedMilliseconds;
        if (_lastCheckMs >= 0L && now - _lastCheckMs < 250L)
        {
            return;
        }
        _lastCheckMs = now;
        try
        {
            DateTime write = File.Exists(ConfigPath) ? File.GetLastWriteTimeUtc(ConfigPath) : DateTime.MinValue;
            if (write != _lastWriteUtc)
            {
                Load();
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"[CustomBalance] Config timestamp check failed: {ex.GetType().Name}: {ex.Message}", 2);
        }
    }

    public static void Load()
    {
        lock (Gate)
        {
            foreach (KeyValuePair<string, bool> kv in CreateDefaults())
            {
                Values[kv.Key] = kv.Value;
            }
            _synchronizeVersion = SynchronizeCallbackVersion.V0_110;

            string path = ConfigPath;
            try
            {
                if (!File.Exists(path))
                {
                    MigrateLegacyConfigsLocked();
                    if (!File.Exists(path))
                    {
                        WriteLocked();
                        return;
                    }
                }

                using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(path));
                if (doc.RootElement.ValueKind != JsonValueKind.Object)
                {
                    return;
                }

                foreach (JsonProperty prop in doc.RootElement.EnumerateObject())
                {
                    if (Values.ContainsKey(prop.Name))
                    {
                        Values[prop.Name] = ParseBool(prop.Value, Values[prop.Name]);
                    }
                    else if (string.Equals(prop.Name, RevertIds.SynchronizeVersionKey, StringComparison.OrdinalIgnoreCase))
                    {
                        _synchronizeVersion = ParseVersion(prop.Value);
                    }
                }

                _lastWriteUtc = File.GetLastWriteTimeUtc(path);
            }
            catch (Exception ex)
            {
                Log.Warn($"[CustomBalance] Could not read config '{path}': {ex.GetType().Name}: {ex.Message}", 2);
            }
        }
    }

    /// <summary>Saves a complete draft produced by the settings UI and notifies localization.</summary>
    public static void Save(IReadOnlyDictionary<string, bool> toggles, SynchronizeCallbackVersion syncVersion)
    {
        lock (Gate)
        {
            foreach (KeyValuePair<string, bool> kv in CreateDefaults())
            {
                Values[kv.Key] = toggles.TryGetValue(kv.Key, out bool enabled) ? enabled : kv.Value;
            }
            _synchronizeVersion = syncVersion;
            WriteLocked();
        }

        Log.Info("[CustomBalance] Settings saved to " + ConfigPath, 2);
    }

    /// <summary>Used by BaseLib's dynamically emitted settings properties.</summary>
    public static void SetToggle(string key, bool value)
    {
        lock (Gate)
        {
            if (!Values.ContainsKey(key))
            {
                return;
            }
            Values[key] = value;
            WriteLocked();
        }
        Log.Info($"[CustomBalance] {key} = {value}", 2);
    }

    public static void SetSynchronizeVersion(SynchronizeCallbackVersion version)
    {
        lock (Gate)
        {
            _synchronizeVersion = version;
            WriteLocked();
        }
        Log.Info($"[CustomBalance] {RevertIds.SynchronizeVersionKey} = {version}", 2);
    }

    private static void WriteLocked()
    {
        try
        {
            string path = ConfigPath;
            string? dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            using (var stream = File.Create(path + ".new"))
            using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
            {
                writer.WriteStartObject();
                foreach (KeyValuePair<string, bool> kv in Values)
                {
                    writer.WriteString(kv.Key, kv.Value ? "True" : "False");
                }
                writer.WriteString(RevertIds.SynchronizeVersionKey, _synchronizeVersion.ToString());
                writer.WriteEndObject();
            }
            File.Move(path + ".new", path, overwrite: true);
            _lastWriteUtc = File.GetLastWriteTimeUtc(path);
        }
        catch (Exception ex)
        {
            Log.Warn($"[CustomBalance] Could not write config: {ex.GetType().Name}: {ex.Message}", 2);
        }
    }

    private static bool ParseBool(JsonElement value, bool fallback)
    {
        if (value.ValueKind == JsonValueKind.True) return true;
        if (value.ValueKind == JsonValueKind.False) return false;
        if (value.ValueKind == JsonValueKind.String)
        {
            string? text = value.GetString();
            if (string.Equals(text, "True", StringComparison.OrdinalIgnoreCase) || text == "1") return true;
            if (string.Equals(text, "False", StringComparison.OrdinalIgnoreCase) || text == "0") return false;
        }
        if (value.TryGetInt32(out int n)) return n != 0;
        return fallback;
    }

    private static SynchronizeCallbackVersion ParseVersion(JsonElement value)
    {
        string? raw = value.ValueKind == JsonValueKind.String ? value.GetString() : null;
        if (!string.IsNullOrWhiteSpace(raw))
        {
            string s = raw.Trim().TrimStart('v', 'V').Replace(" ", "").Replace("-", "_");
            if (s.Contains("V0_110") || s.Contains("0_110") || s == "0") return SynchronizeCallbackVersion.V0_110;
            if (s.Contains("V0_104") || s.Contains("0_104") || s == "1" || s.Contains("EXHAUST")) return SynchronizeCallbackVersion.V0_104;
            if (s.Contains("VANILLA") || s.Contains("CURRENT") || s.Contains("0_111") || s == "2") return SynchronizeCallbackVersion.Vanilla;
        }
        if (value.TryGetInt32(out int numeric))
        {
            return numeric switch
            {
                1 => SynchronizeCallbackVersion.V0_104,
                2 => SynchronizeCallbackVersion.Vanilla,
                _ => SynchronizeCallbackVersion.V0_110,
            };
        }
        return SynchronizeCallbackVersion.V0_110;
    }

    /// <summary>Imports switches from the legacy standalone FoolRevert.cfg / SynchronizeRevert.cfg.</summary>
    private static void MigrateLegacyConfigsLocked()
    {
        try
        {
            string dir = Path.GetDirectoryName(ConfigPath)!;
            string foolPath = Path.Combine(dir, "FoolRevert.cfg");
            string syncPath = Path.Combine(dir, "SynchronizeRevert.cfg");
            if (!File.Exists(foolPath) && !File.Exists(syncPath))
            {
                return;
            }

            if (File.Exists(foolPath))
            {
                using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(foolPath));
                if (doc.RootElement.ValueKind == JsonValueKind.Object)
                {
                    foreach (JsonProperty prop in doc.RootElement.EnumerateObject())
                    {
                        if (Values.ContainsKey(prop.Name))
                        {
                            Values[prop.Name] = ParseBool(prop.Value, Values[prop.Name]);
                        }
                    }
                }
            }

            if (File.Exists(syncPath))
            {
                using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(syncPath));
                if (doc.RootElement.ValueKind == JsonValueKind.Object &&
                    doc.RootElement.TryGetProperty(RevertIds.SynchronizeVersionKey, out JsonElement version))
                {
                    _synchronizeVersion = ParseVersion(version);
                }
            }

            Log.Info("[CustomBalance] Imported settings from legacy FoolRevert.cfg / SynchronizeRevert.cfg.", 2);
        }
        catch (Exception ex)
        {
            Log.Warn($"[CustomBalance] Legacy config migration skipped: {ex.GetType().Name}: {ex.Message}", 2);
        }
    }
}

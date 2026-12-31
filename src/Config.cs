using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Text.Json;
using System.Threading.Tasks;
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
    private static long _lastCheckMs = long.MinValue;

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
        BaseLibSettingsBridge.TryRegister();
    }

    /// <summary>Called by hot-path patches at most twice per second.</summary>
    public static void ReloadIfChanged()
    {
        long now = Watch.ElapsedMilliseconds;
        if (now - _lastCheckMs < 250L)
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

    // Public static accessors for the emitted BaseLib config type.
    public static bool GetBeautifulBracelet() => IsEnabled(RevertIds.BeautifulBracelet);
    public static void SetBeautifulBracelet(bool v) => SetToggle(RevertIds.BeautifulBracelet, v);
    public static bool GetSignetRing() => IsEnabled(RevertIds.SignetRing);
    public static void SetSignetRing(bool v) => SetToggle(RevertIds.SignetRing, v);
    public static bool GetRegalite() => IsEnabled(RevertIds.Regalite);
    public static void SetRegalite(bool v) => SetToggle(RevertIds.Regalite, v);
    public static bool GetBrilliantScarf() => IsEnabled(RevertIds.BrilliantScarf);
    public static void SetBrilliantScarf(bool v) => SetToggle(RevertIds.BrilliantScarf, v);
    public static bool GetMeatCleaver() => IsEnabled(RevertIds.MeatCleaver);
    public static void SetMeatCleaver(bool v) => SetToggle(RevertIds.MeatCleaver, v);
    public static bool GetNull() => IsEnabled(RevertIds.Null);
    public static void SetNull(bool v) => SetToggle(RevertIds.Null, v);
    public static bool GetSynchronize() => IsEnabled(RevertIds.Synchronize);
    public static void SetSynchronize(bool v) => SetToggle(RevertIds.Synchronize, v);
    public static bool GetWahSymphony() => IsEnabled(RevertIds.WahSymphony);
    public static void SetWahSymphony(bool v) => SetToggle(RevertIds.WahSymphony, v);
    public static bool GetRepeatShot() => IsEnabled(RevertIds.RepeatShot);
    public static void SetRepeatShot(bool v) => SetToggle(RevertIds.RepeatShot, v);
    public static bool GetMelodicShot() => IsEnabled(RevertIds.MelodicShot);
    public static void SetMelodicShot(bool v) => SetToggle(RevertIds.MelodicShot, v);
    public static SynchronizeCallbackVersion GetSynchronizeCallbackVersion() => SynchronizeVersion;
    public static void SetSynchronizeCallbackVersion(SynchronizeCallbackVersion v) => SetSynchronizeVersion(v);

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

/// <summary>
/// Optional BaseLib integration. No compile-time dependency: the settings adapter is emitted
/// at runtime only when BaseLib is loaded, and delegates to <see cref="Config"/>.
/// </summary>
internal static class BaseLibSettingsBridge
{
    private static readonly object Gate = new object();
    private static bool _attempted;

    public static void TryRegister()
    {
        lock (Gate)
        {
            if (_attempted) return;

            Assembly? baseLib = AppDomain.CurrentDomain.GetAssemblies()
                .FirstOrDefault(a => string.Equals(a.GetName().Name, "BaseLib", StringComparison.OrdinalIgnoreCase));
            if (baseLib == null)
            {
                try { baseLib = Assembly.Load("BaseLib"); }
                catch (Exception)
                {
                    AppDomain.CurrentDomain.AssemblyLoad += OnAssemblyLoad;
                    return;
                }
            }

            _attempted = true;
            try { Register(baseLib); }
            catch (Exception ex)
            {
                Log.Warn($"[CustomBalance] Optional BaseLib settings registration skipped: {ex.GetType().Name}: {ex.Message}", 2);
            }
        }
    }

    private static void OnAssemblyLoad(object? sender, AssemblyLoadEventArgs args)
    {
        if (!string.Equals(args.LoadedAssembly.GetName().Name, "BaseLib", StringComparison.OrdinalIgnoreCase)) return;
        AppDomain.CurrentDomain.AssemblyLoad -= OnAssemblyLoad;
        _ = Task.Run(TryRegister);
    }

    private static void Register(Assembly baseLib)
    {
        Type? simpleConfig = baseLib.GetType("BaseLib.Config.SimpleModConfig", throwOnError: false);
        Type? modConfig = baseLib.GetType("BaseLib.Config.ModConfig", throwOnError: false);
        Type? registry = baseLib.GetType("BaseLib.Config.ModConfigRegistry", throwOnError: false);
        ConstructorInfo? baseCtor = modConfig?.GetConstructor(
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
            null, new[] { typeof(string) }, null)
            ?? simpleConfig?.GetConstructor(
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                null, new[] { typeof(string) }, null);
        MethodInfo? register = registry?.GetMethod(
            "Register", BindingFlags.Public | BindingFlags.Static, null,
            new[] { typeof(string), modConfig ?? typeof(object) }, null);

        if (simpleConfig == null || baseCtor == null || registry == null || register == null)
        {
            Log.Warn("[CustomBalance] BaseLib config API not found; using in-game UI / config file only.", 2);
            return;
        }

        AssemblyBuilder asm = AssemblyBuilder.DefineDynamicAssembly(
            new AssemblyName("CustomBalance.BaseLibSettingsBridge"), AssemblyBuilderAccess.Run);
        ModuleBuilder module = asm.DefineDynamicModule("Main");
        // Root namespace 'CustomBalance' maps to mod_configs/CustomBalance.cfg.
        TypeBuilder tb = module.DefineType(
            "CustomBalance.BaseLibSettings.SettingsMenu",
            TypeAttributes.Public | TypeAttributes.Class,
            simpleConfig);

        ConstructorBuilder ctor = tb.DefineConstructor(
            MethodAttributes.Public, CallingConventions.Standard, Type.EmptyTypes);
        ILGenerator il = ctor.GetILGenerator();
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldnull);
        il.Emit(OpCodes.Call, baseCtor);
        il.Emit(OpCodes.Ret);

        DefineProperty(tb, RevertIds.BeautifulBracelet, typeof(bool), nameof(Config.GetBeautifulBracelet), nameof(Config.SetBeautifulBracelet));
        DefineProperty(tb, RevertIds.SignetRing, typeof(bool), nameof(Config.GetSignetRing), nameof(Config.SetSignetRing));
        DefineProperty(tb, RevertIds.Regalite, typeof(bool), nameof(Config.GetRegalite), nameof(Config.SetRegalite));
        DefineProperty(tb, RevertIds.BrilliantScarf, typeof(bool), nameof(Config.GetBrilliantScarf), nameof(Config.SetBrilliantScarf));
        DefineProperty(tb, RevertIds.MeatCleaver, typeof(bool), nameof(Config.GetMeatCleaver), nameof(Config.SetMeatCleaver));
        DefineProperty(tb, RevertIds.Null, typeof(bool), nameof(Config.GetNull), nameof(Config.SetNull));
        DefineProperty(tb, RevertIds.Synchronize, typeof(bool), nameof(Config.GetSynchronize), nameof(Config.SetSynchronize));
        DefineProperty(tb, RevertIds.WahSymphony, typeof(bool), nameof(Config.GetWahSymphony), nameof(Config.SetWahSymphony));
        DefineProperty(tb, RevertIds.RepeatShot, typeof(bool), nameof(Config.GetRepeatShot), nameof(Config.SetRepeatShot));
        DefineProperty(tb, RevertIds.MelodicShot, typeof(bool), nameof(Config.GetMelodicShot), nameof(Config.SetMelodicShot));
        DefineProperty(tb, RevertIds.SynchronizeVersionKey, typeof(SynchronizeCallbackVersion),
            nameof(Config.GetSynchronizeCallbackVersion), nameof(Config.SetSynchronizeCallbackVersion));

        Type created = tb.CreateType()!;
        object instance = Activator.CreateInstance(created)!;
        register.Invoke(null, new object[] { Config.ModId, instance });
        Log.Info("[CustomBalance] Optional BaseLib settings menu registered.", 2);
    }

    private static void DefineProperty(TypeBuilder tb, string name, Type type, string getterTarget, string setterTarget)
    {
        MethodInfo get = typeof(Config).GetMethod(getterTarget, BindingFlags.Public | BindingFlags.Static)!;
        MethodInfo set = typeof(Config).GetMethod(setterTarget, BindingFlags.Public | BindingFlags.Static)!;

        PropertyBuilder prop = tb.DefineProperty(name, PropertyAttributes.None, type, Type.EmptyTypes);
        MethodBuilder getter = tb.DefineMethod("get_" + name,
            MethodAttributes.Public | MethodAttributes.Static | MethodAttributes.SpecialName | MethodAttributes.HideBySig,
            type, Type.EmptyTypes);
        ILGenerator g = getter.GetILGenerator();
        g.Emit(OpCodes.Call, get);
        g.Emit(OpCodes.Ret);
        prop.SetGetMethod(getter);

        MethodBuilder setter = tb.DefineMethod("set_" + name,
            MethodAttributes.Public | MethodAttributes.Static | MethodAttributes.SpecialName | MethodAttributes.HideBySig,
            typeof(void), new[] { type });
        ILGenerator s = setter.GetILGenerator();
        s.Emit(OpCodes.Ldarg_0);
        s.Emit(OpCodes.Call, set);
        s.Emit(OpCodes.Ret);
        prop.SetSetMethod(setter);
    }
}

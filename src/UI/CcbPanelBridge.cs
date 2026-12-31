using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Screens.MainMenu;

namespace CustomBalance.UI;

/// <summary>
/// Optional, reflection-only integration with CustomCardBalance (Bruiser, workshop 3748762011).
/// Adds a third "回调选项 / Revert Options" tab to CCB's shared "平衡调整" panel, using
/// the same colors, fonts, spacing and page-tab behavior. No compile-time reference to CCB.
/// </summary>
internal static class CcbPanelBridge
{
    private const string CcbPanelNodeName = "CardBalanceSettingsPanel";
    private const string CcbTypeName = "CustomCardBalance.CardBalanceSettingsPanel";

    private static Type? _ccbPanelType;
    private static Control? _cardsPage;
    private static Control? _ascensionPage;
    private static Button? _ccbCardsButton;
    private static Button? _ccbAscensionButton;
    private static Button? _revertTabButton;
    private static RevertSettingsPanel? _revertPage;
    private static object? _selectedPage;
    private static bool _revertTabActive;

    public static bool TryResolve()
    {
        try
        {
            Assembly? ccb = AppDomain.CurrentDomain.GetAssemblies()
                .FirstOrDefault(a => string.Equals(a.GetName().Name, "CustomCardBalance", StringComparison.OrdinalIgnoreCase));
            if (ccb == null)
            {
                // Rule 3: never load DLLs at runtime. CustomCardBalance is already in the
                // AppDomain when the game initializes mods; if it loads later, stay standalone.
                return false;
            }
            _ccbPanelType = ccb.GetType(CcbTypeName, throwOnError: false);
            return _ccbPanelType != null && typeof(Control).IsAssignableFrom(_ccbPanelType);
        }
        catch (Exception ex)
        {
            Log.Warn($"[CustomBalance] Could not inspect CustomCardBalance: {ex.GetType().Name}: {ex.Message}", 2);
            return false;
        }
    }

    public static void Install(Harmony harmony)
    {
        if (_ccbPanelType == null) return;

        PatchPostfix(harmony, "BuildUi", nameof(BuildUiPostfix));
        PatchPrefix(harmony, "SelectPage", nameof(SelectPagePrefix));
        PatchPostfix(harmony, "UpdatePageVisibility", nameof(UpdatePageVisibilityPostfix));
        PatchPostfix(harmony, "SetPanelVisible", nameof(SetPanelVisiblePostfix));
    }

    public static bool OpenRevertTab()
    {
        try
        {
            NMainMenu? mainMenu = NGame.Instance?.MainMenu;
            Control? ccbPanel = mainMenu?.GetNodeOrNull<Control>(CcbPanelNodeName);
            if (ccbPanel == null || _ccbPanelType == null) return false;

            MethodInfo setPanelVisible = _ccbPanelType.GetMethod("SetPanelVisible",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                ?? throw new MissingMethodException("CardBalanceSettingsPanel.SetPanelVisible was not found");
            // Passing null page keeps CCB's own page selection untouched; we override visibility below.
            setPanelVisible.Invoke(ccbPanel, new object?[] { true, null });
            if (_revertPage == null)
            {
                InjectRevertTab(ccbPanel);
            }
            if (_revertPage == null) return false;

            _revertTabActive = true;
            ApplyTabVisibility();
            ccbPanel.MoveToFront();
            return true;
        }
        catch (Exception ex)
        {
            Log.Warn($"[CustomBalance] Could not open embedded revert tab: {ex.GetType().Name}: {ex.Message}", 2);
            return false;
        }
    }

    private static void PatchPostfix(Harmony harmony, string methodName, string patchName)
    {
        MethodInfo target = _ccbPanelType!.GetMethod(methodName,
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            ?? throw new MissingMethodException(_ccbPanelType.Name + "." + methodName + " was not found");
        harmony.Patch(target, postfix: new HarmonyMethod(typeof(CcbPanelBridge), patchName));
    }

    private static void PatchPrefix(Harmony harmony, string methodName, string patchName)
    {
        MethodInfo target = _ccbPanelType!.GetMethod(methodName,
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            ?? throw new MissingMethodException(_ccbPanelType.Name + "." + methodName + " was not found");
        harmony.Patch(target, prefix: new HarmonyMethod(typeof(CcbPanelBridge), patchName));
    }

    private static void BuildUiPostfix(object __instance)
    {
        try
        {
            InjectRevertTab((Control)__instance);
        }
        catch (Exception ex)
        {
            Log.Error($"[CustomBalance] Could not embed settings tab in CustomCardBalance: {ex.GetType().Name}: {ex.Message}", 2);
        }
    }

    private static void SelectPagePrefix(object?[]? __args)
    {
        _revertTabActive = false;
    }

    private static void UpdatePageVisibilityPostfix(object __instance)
    {
        try
        {
            _selectedPage = GetField(__instance, "_selectedPage");
            ApplyTabVisibility();
        }
        catch (Exception ex)
        {
            Log.Warn($"[CustomBalance] Tab visibility sync failed: {ex.GetType().Name}: {ex.Message}", 2);
        }
    }

    private static void SetPanelVisiblePostfix(object __instance, object?[]? __args)
    {
        try
        {
            bool visible = __args != null && __args.Length > 0 && __args[0] is bool b && b;
            if (!visible)
            {
                _revertTabActive = false;
            }
            _selectedPage = GetField(__instance, "_selectedPage");
            ApplyTabVisibility();
        }
        catch (Exception ex)
        {
            Log.Warn($"[CustomBalance] Panel visibility sync failed: {ex.GetType().Name}: {ex.Message}", 2);
        }
    }

    private static void InjectRevertTab(Control ccbPanel)
    {
        if (_revertPage != null) return;

        _cardsPage = (GetField(ccbPanel, "_cardsPage") as Control)
            ?? throw new MissingFieldException("CardBalanceSettingsPanel._cardsPage");
        _ascensionPage = (GetField(ccbPanel, "_ascensionPage") as Control)
            ?? throw new MissingFieldException("CardBalanceSettingsPanel._ascensionPage");
        _selectedPage = GetField(ccbPanel, "_selectedPage");

        VBoxContainer root = _cardsPage.GetParent() as VBoxContainer
            ?? throw new InvalidOperationException("Unexpected CustomCardBalance panel layout");
        HBoxContainer tabRow = root.GetChildren(false).OfType<HBoxContainer>()
            .FirstOrDefault(box => box.GetChildren(false).OfType<Button>().Count() >= 2)
            ?? throw new InvalidOperationException("Could not locate CustomCardBalance page tabs");

        List<Button> existingTabs = tabRow.GetChildren(false).OfType<Button>().ToList();
        _ccbCardsButton = existingTabs.Count > 0 ? existingTabs[0] : null;
        _ccbAscensionButton = existingTabs.Count > 1 ? existingTabs[1] : null;

        Button revertButton = new Button
        {
            Text = "回调选项",
            CustomMinimumSize = new Vector2(250f, 52f)
        };
        revertButton.AddThemeFontSizeOverride("font_size", 21);
        revertButton.Pressed += () =>
        {
            _revertTabActive = true;
            _revertPage?.RefreshDraft();
            ApplyTabVisibility();
        };
        tabRow.AddChild(revertButton, false, (Godot.Node.InternalMode)0);
        _revertTabButton = revertButton;

        RevertSettingsPanel page = new RevertSettingsPanel();
        page.Name = "CustomBalanceRevertPage";
        page.Initialize(embedded: true);
        page.RefreshDraft();
        page.OnCloseRequested = () =>
        {
            _revertTabActive = false;
            ApplyTabVisibility();
            try
            {
                MethodInfo setPanelVisible = _ccbPanelType!.GetMethod("SetPanelVisible",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                    ?? throw new MissingMethodException("CardBalanceSettingsPanel.SetPanelVisible was not found");
                setPanelVisible.Invoke(ccbPanel, new object?[] { false, null });
            }
            catch (Exception ex)
            {
                Log.Warn($"[CustomBalance] Could not close CustomCardBalance panel: {ex.GetType().Name}: {ex.Message}", 2);
            }
        };
        root.AddChild(page, false, (Godot.Node.InternalMode)0);
        if (_ascensionPage != null)
        {
            root.MoveChild(page, _ascensionPage.GetIndex(false) + 1);
        }
        _revertPage = page;

        ApplyTabVisibility();
        Log.Info("[CustomBalance] Embedded settings tab registered inside CustomCardBalance.", 2);
    }

    private static void ApplyTabVisibility()
    {
        if (_revertPage == null) return;

        if (_revertTabActive)
        {
            if (_cardsPage != null) _cardsPage.Visible = false;
            if (_ascensionPage != null) _ascensionPage.Visible = false;
            _revertPage.RefreshDraft();
            _revertPage.Visible = true;
            _revertPage.MouseFilter = (Godot.Control.MouseFilterEnum)0;
        }
        else
        {
            _revertPage.Visible = false;
            _revertPage.MouseFilter = (Godot.Control.MouseFilterEnum)2;
        }

        string? selectedName = _selectedPage?.ToString();
        StyleTab(_ccbCardsButton, !_revertTabActive && selectedName == "Cards");
        StyleTab(_ccbAscensionButton, !_revertTabActive && selectedName == "Ascension");
        StyleTab(_revertTabButton, _revertTabActive);
    }

    private static void StyleTab(Button? button, bool active)
    {
        if (button == null) return;
        button.AddThemeStyleboxOverride("normal", (StyleBox)(object)Box(
            active ? "475A54" : "4A484B", active ? "D8BD72" : "858585", active ? 2 : 1, 12));
        button.AddThemeStyleboxOverride("hover",
            (StyleBox)(object)Box("5B6763", "EFC851", 2, 12));
        button.AddThemeStyleboxOverride("pressed",
            (StyleBox)(object)Box("303E3A", "EFC851", 2, 12));
        button.AddThemeColorOverride("font_color",
            active ? StsColors.cream : StsColors.lightGray);
    }

    private static StyleBoxFlat Box(string background, string border, int borderWidth, int cornerRadius)
    {
        return new StyleBoxFlat
        {
            BgColor = new Color(background),
            BorderColor = new Color(border),
            BorderWidthLeft = borderWidth,
            BorderWidthTop = borderWidth,
            BorderWidthRight = borderWidth,
            BorderWidthBottom = borderWidth,
            CornerRadiusTopLeft = cornerRadius,
            CornerRadiusTopRight = cornerRadius,
            CornerRadiusBottomLeft = cornerRadius,
            CornerRadiusBottomRight = cornerRadius
        };
    }

    private static object? GetField(object instance, string name)
    {
        return _ccbPanelType?.GetField(name,
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(instance);
    }
}

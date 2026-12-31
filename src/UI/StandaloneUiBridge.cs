using System;
using System.Reflection;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;
using MegaCrit.Sts2.Core.Nodes.Screens.MainMenu;
using MegaCrit.Sts2.Core.Nodes.Screens.Settings;
using MegaCrit.Sts2.addons.mega_text;

namespace CustomBalance.UI;

/// <summary>
/// Standalone main-menu / settings-screen entry points, installed only when
/// CustomCardBalance is not present. When CustomCardBalance is installed,
/// <see cref="CcbPanelBridge"/> embeds the same panel into its shared UI instead.
/// </summary>
internal static class StandaloneUiBridge
{
    private const string PanelNodeName = "CustomBalanceSettingsPanel";
    private const string MenuButtonName = "CustomBalanceMainMenuButton";
    private const string SettingsRowName = "CustomBalanceSettings";

    public static RevertSettingsPanel? Panel { get; private set; }

    public static void Install(Harmony harmony)
    {
        harmony.Patch(typeof(NMainMenu).GetMethod("_Ready",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            ?? throw new MissingMethodException("NMainMenu._Ready was not found"),
            postfix: new HarmonyMethod(typeof(StandaloneUiBridge), nameof(MainMenuReadyPostfix)));

        harmony.Patch(typeof(NSettingsScreen).GetMethod("_Ready",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            ?? throw new MissingMethodException("NSettingsScreen._Ready was not found"),
            postfix: new HarmonyMethod(typeof(StandaloneUiBridge), nameof(SettingsScreenReadyPostfix)));
    }

    public static void ToggleFromHotkey()
    {
        if (Panel is not { } panel)
        {
            return;
        }
        if (panel.Visible)
        {
            panel.Close();
        }
        else
        {
            panel.Open();
        }
        panel.GetViewport().SetInputAsHandled();
    }

    private static void MainMenuReadyPostfix(NMainMenu __instance)
    {
        try
        {
            Panel = __instance.GetNodeOrNull<RevertSettingsPanel>(PanelNodeName);
            if (Panel == null)
            {
                Panel = new RevertSettingsPanel();
                Panel.Name = PanelNodeName;
                Panel.Initialize(embedded: false);
                __instance.AddChild(Panel, false, (Godot.Node.InternalMode)0);
            }

            Control buttons = __instance.GetNodeOrNull<Control>("MainMenuTextButtons");
            NMainMenuTextButton? settingsButton = buttons?.GetNodeOrNull<NMainMenuTextButton>("SettingsButton");
            if (buttons == null || settingsButton == null ||
                buttons.GetNodeOrNull(MenuButtonName) != null)
            {
                return;
            }

            NMainMenuTextButton menuButton = (NMainMenuTextButton)settingsButton.Duplicate(14);
            menuButton.Name = MenuButtonName;
            buttons.AddChild(menuButton, false, (Godot.Node.InternalMode)0);
            buttons.MoveChild(menuButton, settingsButton.GetIndex(false));
            if (menuButton.GetChildCount(false) > 0)
            {
                menuButton.GetChild<MegaLabel>(0, false).Text = "回调选项";
            }
            menuButton.Connect(MegaCrit.Sts2.Core.Nodes.GodotExtensions.NClickableControl.SignalName.Released,
                Callable.From<NClickableControl>(_ => Panel!.Open()), 0u);
        }
        catch (Exception ex)
        {
            Log.Error($"[CustomBalance] Standalone main-menu UI failed: {ex.GetType().Name}: {ex.Message}", 2);
        }
    }

    private static void SettingsScreenReadyPostfix(NSettingsScreen __instance)
    {
        try
        {
            NMainMenu? mainMenu = NGame.Instance?.MainMenu;
            RevertSettingsPanel? panel = mainMenu?.GetNodeOrNull<RevertSettingsPanel>(PanelNodeName);
            NSettingsPanel? general = __instance.GetNodeOrNull<NSettingsPanel>("%GeneralSettings");
            VBoxContainer? content = general?.Content;
            if (panel == null || content == null ||
                content.GetNodeOrNull(SettingsRowName) != null)
            {
                return;
            }

            ColorRect divider = content.GetNodeOrNull<ColorRect>("ModdingDivider");
            MarginContainer modding = content.GetNodeOrNull<MarginContainer>("Modding");
            if (divider == null || modding == null) return;

            ColorRect newDivider = (ColorRect)divider.Duplicate(15);
            newDivider.Name = "CustomBalanceSettingsDivider";
            newDivider.Visible = true;
            MarginContainer newRow = (MarginContainer)modding.Duplicate(15);
            newRow.Name = SettingsRowName;
            newRow.Visible = true;
            int index = modding.GetIndex(false) + 1;
            content.AddChild(newDivider, false, (Godot.Node.InternalMode)0);
            content.MoveChild(newDivider, index);
            content.AddChild(newRow, false, (Godot.Node.InternalMode)0);
            content.MoveChild(newRow, index + 1);
            newRow.GetNode<RichTextLabel>("Label").Text = "回调选项";
            NClickableControl openButton = newRow.GetNode<NClickableControl>("ModdingButton");
            openButton.Name = "OpenButton";
            newRow.GetNode<Label>("OpenButton/Label").Text = "打开";
            openButton.Connect(MegaCrit.Sts2.Core.Nodes.GodotExtensions.NClickableControl.SignalName.Released,
                Callable.From<NClickableControl>(_ => panel!.Open()), 0u);
        }
        catch (Exception ex)
        {
            Log.Error($"[CustomBalance] Standalone settings-screen UI failed: {ex.GetType().Name}: {ex.Message}", 2);
        }
    }
}

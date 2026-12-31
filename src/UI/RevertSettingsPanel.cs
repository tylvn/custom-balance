using System;
using System.Collections.Generic;
using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Runs;

namespace CustomBalance.UI;

/// <summary>
/// Settings UI styled to match CustomCardBalance's "平衡调整" panel.
/// Used standalone (as an own panel on the main menu) and embedded as an extra tab
/// inside CustomCardBalance's shared panel when that mod is installed.
/// </summary>
public class RevertSettingsPanel : Control
{
    private readonly Dictionary<string, CheckButton> _toggles = new(StringComparer.Ordinal);
    private Dictionary<string, bool> _draft = new(StringComparer.Ordinal);
    private SynchronizeCallbackVersion _syncVersion = SynchronizeCallbackVersion.V0_110;
    private OptionButton? _syncOption;
    private Label? _multiplayerLockHint;
    private Button? _saveButton;
    private Button? _resetButton;
    private bool _uiBuilt;
    private bool _embedded;

    public Action? OnCloseRequested { get; set; }

    public void Initialize(bool embedded)
    {
        _embedded = embedded;
        if (embedded)
        {
            // Embedded inside CustomCardBalance's VBoxContainer page stack: expand to fill.
            SizeFlagsHorizontal = (SizeFlags)3;
            SizeFlagsVertical = (SizeFlags)3;
            CustomMinimumSize = new Vector2(1100f, 620f);
        }
        else
        {
            this.SetAnchorsAndOffsetsPreset((LayoutPreset)15, (LayoutPresetMode)0, 0);
        }
        this.MouseFilter = (Godot.Control.MouseFilterEnum)2;
        this.Visible = false;
    }

    public void RefreshDraft()
    {
        EnsureUiBuilt();
        _draft = new Dictionary<string, bool>(Config.Snapshot(), StringComparer.Ordinal);
        _syncVersion = Config.SnapshotSynchronizeVersion();
        RenderDraft();
        UpdateLockState();
    }

    public void Open()
    {
        EnsureUiBuilt();
        RefreshDraft();
        this.Visible = true;
        this.MouseFilter = (Godot.Control.MouseFilterEnum)0;
        this.MoveToFront();
    }

    public void Close()
    {
        this.Visible = false;
        this.MouseFilter = (Godot.Control.MouseFilterEnum)2;
        OnCloseRequested?.Invoke();
    }

    public bool IsMultiplayerLocked()
    {
        try
        {
            return RunManager.Instance.IsInProgress &&
                NetGameTypeExtensions.IsMultiplayer(RunManager.Instance.NetService.Type);
        }
        catch (Exception)
        {
            return false;
        }
    }

    private void EnsureUiBuilt()
    {
        if (_uiBuilt) return;
        BuildUi();
        _uiBuilt = true;
    }

    private void BuildUi()
    {
        PanelContainer root = new PanelContainer();
        if (_embedded)
        {
            root.AnchorRight = 1f;
            root.AnchorBottom = 1f;
            root.SizeFlagsHorizontal = (SizeFlags)3;
            root.SizeFlagsVertical = (SizeFlags)3;
        }
        else
        {
            root.AnchorLeft = 0.055f;
            root.AnchorTop = 0.075f;
            root.AnchorRight = 0.945f;
            root.AnchorBottom = 0.925f;
            root.OffsetLeft = -16f;
            root.OffsetRight = 16f;
        }
        root.AddThemeStyleboxOverride("panel",
            (StyleBox)(object)Box("201D20F5", "A58B50", 2, 24));
        this.AddChild(root, false, (Godot.Node.InternalMode)0);

        MarginContainer margin = new MarginContainer
        {
            SizeFlagsHorizontal = (SizeFlags)3,
            SizeFlagsVertical = (SizeFlags)3
        };
        margin.AddThemeConstantOverride("margin_left", 34);
        margin.AddThemeConstantOverride("margin_top", 26);
        margin.AddThemeConstantOverride("margin_right", 34);
        margin.AddThemeConstantOverride("margin_bottom", 22);
        root.AddChild(margin, false, (Godot.Node.InternalMode)0);

        VBoxContainer column = new VBoxContainer
        {
            SizeFlagsHorizontal = (SizeFlags)3,
            SizeFlagsVertical = (SizeFlags)3
        };
        column.AddThemeConstantOverride("separation", 12);
        margin.AddChild(column, false, (Godot.Node.InternalMode)0);

        HBoxContainer titleRow = new HBoxContainer();
        titleRow.AddThemeConstantOverride("separation", 12);
        column.AddChild(titleRow, false, (Godot.Node.InternalMode)0);
        titleRow.AddChild(Label("平衡调整 · 回调选项", 40, StsColors.cream), false, (Godot.Node.InternalMode)0);
        titleRow.AddChild(Spacer(), false, (Godot.Node.InternalMode)0);
        titleRow.AddChild(Label("F2 回调 / F1 卡牌 / F3 进阶", 24, StsColors.gold), false, (Godot.Node.InternalMode)0);

        HBoxContainer hintRow = new HBoxContainer();
        column.AddChild(hintRow, false, (Godot.Node.InternalMode)0);
        hintRow.AddChild(Label("逐项选择要启用的原版回调。关闭开关时，保持当前游戏版本的效果。", 20, StsColors.lightGray), false, (Godot.Node.InternalMode)0);
        hintRow.AddChild(Spacer(), false, (Godot.Node.InternalMode)0);
        Label saveHint = Label("保存后立即生效，无需重启", 20, StsColors.gold);
        saveHint.AddThemeStyleboxOverride("normal",
            (StyleBox)(object)Box("332714CC", "A67F2C", 1, 14));
        hintRow.AddChild(saveHint, false, (Godot.Node.InternalMode)0);

        _multiplayerLockHint = Label("多人模式中设置由房主决定，当前无法调整。", 20, StsColors.gold);
        _multiplayerLockHint.Visible = false;
        column.AddChild(_multiplayerLockHint, false, (Godot.Node.InternalMode)0);

        PanelContainer table = new PanelContainer();
        table.SizeFlagsHorizontal = (SizeFlags)3;
        table.SizeFlagsVertical = (SizeFlags)3;
        table.CustomMinimumSize = new Vector2(0f, 300f);
        table.AddThemeStyleboxOverride("panel",
            (StyleBox)(object)Box("11131BE8", "6B5A38", 1, 18));
        column.AddChild(table, false, (Godot.Node.InternalMode)0);

        MarginContainer tableMargin = new MarginContainer
        {
            SizeFlagsHorizontal = (SizeFlags)3,
            SizeFlagsVertical = (SizeFlags)3
        };
        tableMargin.AddThemeConstantOverride("margin_left", 18);
        tableMargin.AddThemeConstantOverride("margin_top", 16);
        tableMargin.AddThemeConstantOverride("margin_right", 18);
        tableMargin.AddThemeConstantOverride("margin_bottom", 14);
        table.AddChild(tableMargin, false, (Godot.Node.InternalMode)0);

        VBoxContainer tableColumn = new VBoxContainer
        {
            SizeFlagsHorizontal = (SizeFlags)3,
            SizeFlagsVertical = (SizeFlags)3
        };
        tableColumn.AddThemeConstantOverride("separation", 6);
        tableMargin.AddChild(tableColumn, false, (Godot.Node.InternalMode)0);

        HBoxContainer header = new HBoxContainer();
        header.AddThemeConstantOverride("separation", 8);
        tableColumn.AddChild(header, false, (Godot.Node.InternalMode)0);
        header.AddChild(Cell("名称", 260f, StsColors.gold, 20, 40f), false, (Godot.Node.InternalMode)0);
        header.AddChild(Cell("分类", 210f, StsColors.gold, 20, 40f), false, (Godot.Node.InternalMode)0);
        header.AddChild(Cell("回调效果", 560f, StsColors.gold, 20, 40f), false, (Godot.Node.InternalMode)0);
        header.AddChild(Cell("开关", 120f, StsColors.gold, 20, 40f), false, (Godot.Node.InternalMode)0);

        ScrollContainer scroll = new ScrollContainer
        {
            SizeFlagsHorizontal = (SizeFlags)3,
            SizeFlagsVertical = (SizeFlags)3,
            CustomMinimumSize = new Vector2(0f, 240f),
            HorizontalScrollMode = (Godot.ScrollContainer.ScrollMode)0,
            VerticalScrollMode = (Godot.ScrollContainer.ScrollMode)2,
            ScrollDeadzone = 12
        };
        scroll.GetVScrollBar().CustomMinimumSize = new Vector2(18f, 0f);
        scroll.GetVScrollBar().AddThemeStyleboxOverride("grabber",
            (StyleBox)(object)Box("A58B50", "A58B50", 0, 9));
        tableColumn.AddChild(scroll, false, (Godot.Node.InternalMode)0);

        MarginContainer scrollMargin = new MarginContainer { SizeFlagsHorizontal = (SizeFlags)3 };
        scrollMargin.AddThemeConstantOverride("margin_right", 12);
        scroll.AddChild(scrollMargin, false, (Godot.Node.InternalMode)0);

        VBoxContainer rows = new VBoxContainer { SizeFlagsHorizontal = (SizeFlags)3 };
        rows.AddThemeConstantOverride("separation", 4);
        scrollMargin.AddChild(rows, false, (Godot.Node.InternalMode)0);

        foreach (RevertIds.RevertEntry entry in RevertIds.Entries)
        {
            rows.AddChild(BuildRow(entry), false, (Godot.Node.InternalMode)0);
        }

        rows.AddChild(BuildSynchronizeVersionRow(), false, (Godot.Node.InternalMode)0);

        HBoxContainer buttons = new HBoxContainer();
        buttons.Alignment = (Godot.BoxContainer.AlignmentMode)2;
        buttons.AddThemeConstantOverride("separation", 20);
        column.AddChild(buttons, false, (Godot.Node.InternalMode)0);

        _resetButton = ActionButton("恢复全部默认", () =>
        {
            if (IsMultiplayerLocked()) return;
            _draft.Clear();
            foreach (RevertIds.RevertEntry entry in RevertIds.Entries)
            {
                _draft[entry.Id] = true;
            }
            _syncVersion = SynchronizeCallbackVersion.V0_110;
            RenderDraft();
        }, primary: false);
        buttons.AddChild(_resetButton, false, (Godot.Node.InternalMode)0);
        buttons.AddChild(ActionButton("取消", Close, primary: false), false, (Godot.Node.InternalMode)0);
        _saveButton = ActionButton("保存并退出", SaveAndClose, primary: true);
        buttons.AddChild(_saveButton, false, (Godot.Node.InternalMode)0);
    }

    private Control BuildRow(RevertIds.RevertEntry entry)
    {
        bool disabled = IsMultiplayerLocked();
        PanelContainer panel = new PanelContainer
        {
            SizeFlagsHorizontal = (SizeFlags)3,
            MouseFilter = (Godot.Control.MouseFilterEnum)1
        };
        panel.AddThemeStyleboxOverride("panel",
            (StyleBox)(object)Box("151720E8", "2D3038", 1, 8));

        HBoxContainer row = new HBoxContainer { SizeFlagsHorizontal = (SizeFlags)3 };
        panel.AddChild(row, false, (Godot.Node.InternalMode)0);
        row.AddChild(Cell(entry.Name, 260f, StsColors.cream, 19, 64f), false, (Godot.Node.InternalMode)0);
        row.AddChild(Cell(entry.Category, 210f, StsColors.gold, 17, 64f), false, (Godot.Node.InternalMode)0);
        row.AddChild(Cell(entry.Effect, 560f, StsColors.cream, 16, 64f, wrap: true), false, (Godot.Node.InternalMode)0);
        row.AddChild(Spacer(), false, (Godot.Node.InternalMode)0);

        CheckButton toggle = new CheckButton
        {
            ButtonPressed = _draft.TryGetValue(entry.Id, out bool enabled) && enabled,
            Text = "启用",
            Disabled = disabled,
            CustomMinimumSize = new Vector2(110f, 64f)
        };
        toggle.AddThemeFontSizeOverride("font_size", 19);
        toggle.Toggled += enabled =>
        {
            _draft[entry.Id] = enabled;
            toggle.Text = enabled ? "启用" : "关闭";
            toggle.AddThemeColorOverride("font_color",
                enabled ? StsColors.cream : StsColors.lightGray);
        };
        toggle.AddThemeColorOverride("font_color",
            toggle.ButtonPressed ? StsColors.cream : StsColors.lightGray);
        row.AddChild(toggle, false, (Godot.Node.InternalMode)0);
        _toggles[entry.Id] = toggle;
        return panel;
    }

    private Control BuildSynchronizeVersionRow()
    {
        PanelContainer panel = new PanelContainer
        {
            SizeFlagsHorizontal = (SizeFlags)3,
            MouseFilter = (Godot.Control.MouseFilterEnum)1
        };
        panel.AddThemeStyleboxOverride("panel",
            (StyleBox)(object)Box("1D1826E8", "A58B50", 1, 8));

        HBoxContainer row = new HBoxContainer { SizeFlagsHorizontal = (SizeFlags)3 };
        panel.AddChild(row, false, (Godot.Node.InternalMode)0);
        row.AddChild(Cell("同步 · 历史版本", 260f, StsColors.gold, 19, 72f), false, (Godot.Node.InternalMode)0);
        row.AddChild(Cell("卡牌 · 故障机器人", 210f, StsColors.gold, 17, 72f), false, (Godot.Node.InternalMode)0);
        row.AddChild(Cell("V0_110：2/3 集中无消耗 · V0_104：2 集中消耗（升级移除） · Vanilla：1/2 集中无消耗",
            560f, StsColors.cream, 16, 72f, wrap: true), false, (Godot.Node.InternalMode)0);
        row.AddChild(Spacer(), false, (Godot.Node.InternalMode)0);

        OptionButton option = new OptionButton
        {
            Disabled = IsMultiplayerLocked(),
            CustomMinimumSize = new Vector2(220f, 64f)
        };
        option.AddThemeFontSizeOverride("font_size", 18);
        option.AddItem("V0_110 (默认)", (int)SynchronizeCallbackVersion.V0_110);
        option.AddItem("V0_104", (int)SynchronizeCallbackVersion.V0_104);
        option.AddItem("Vanilla", (int)SynchronizeCallbackVersion.Vanilla);
        option.ItemSelected += index => _syncVersion = (SynchronizeCallbackVersion)index;
        row.AddChild(option, false, (Godot.Node.InternalMode)0);
        _syncOption = option;
        return panel;
    }

    private void RenderDraft()
    {
        foreach (KeyValuePair<string, CheckButton> kv in _toggles)
        {
            bool enabled = _draft.TryGetValue(kv.Key, out bool value) && value;
            kv.Value.ButtonPressed = enabled;
            kv.Value.Text = enabled ? "启用" : "关闭";
            kv.Value.AddThemeColorOverride("font_color",
                enabled ? StsColors.cream : StsColors.lightGray);
        }
        if (_syncOption != null)
        {
            _syncOption.Select((int)_syncVersion);
        }
    }

    private void UpdateLockState()
    {
        bool locked = IsMultiplayerLocked();
        if (_multiplayerLockHint != null) _multiplayerLockHint.Visible = locked;
        foreach (CheckButton toggle in _toggles.Values) toggle.Disabled = locked;
        if (_syncOption != null) _syncOption.Disabled = locked;
        if (_resetButton != null) _resetButton.Disabled = locked;
        if (_saveButton != null) _saveButton.Disabled = locked;
    }

    private void SaveAndClose()
    {
        if (IsMultiplayerLocked()) return;
        foreach (KeyValuePair<string, CheckButton> kv in _toggles)
        {
            _draft[kv.Key] = kv.Value.ButtonPressed;
        }
        Config.Save(_draft, _syncVersion);
        Close();
    }

    private static Label Cell(string text, float width, Color color, int fontSize, float height, bool wrap = false)
    {
        Label label = Label(text, fontSize, color);
        label.CustomMinimumSize = new Vector2(width, height);
        label.AutowrapMode = (Godot.TextServer.AutowrapMode)(wrap ? 3 : 0);
        label.VerticalAlignment = (VerticalAlignment)1;
        label.ClipText = !wrap;
        return label;
    }

    private static Label Label(string text, int fontSize, Color color)
    {
        Label label = new Label { Text = text };
        label.AddThemeFontSizeOverride("font_size", fontSize);
        label.AddThemeColorOverride("font_color", color);
        return label;
    }

    private static Control Spacer()
    {
        Control spacer = new Control { SizeFlagsHorizontal = (SizeFlags)3 };
        return spacer;
    }

    private static Button ActionButton(string text, Action action, bool primary)
    {
        Button button = new Button
        {
            Text = text,
            CustomMinimumSize = new Vector2(primary ? 230f : 176f, 56f)
        };
        button.AddThemeFontSizeOverride("font_size", 24);
        button.AddThemeColorOverride("font_color", StsColors.cream);
        button.AddThemeStyleboxOverride("normal", (StyleBox)(object)Box(
            primary ? "24515C" : "24444C", primary ? "EFC851" : "4A8794", primary ? 3 : 2, 12));
        button.AddThemeStyleboxOverride("hover",
            (StyleBox)(object)Box("2D6571", "EFC851", 3, 12));
        button.AddThemeStyleboxOverride("pressed",
            (StyleBox)(object)Box("193C44", "EFC851", 2, 12));
        button.Pressed += action;
        return button;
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
}

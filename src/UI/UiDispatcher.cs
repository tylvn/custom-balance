using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Nodes;

namespace CustomBalance.UI;

/// <summary>
/// F2 opens the revert tab: inside CustomCardBalance's shared panel when installed,
/// otherwise the standalone panel. F1/F3 continue to work via CustomCardBalance.
/// </summary>
[HarmonyPatch(typeof(NGame), nameof(NGame._Input))]
internal static class UiDispatcher
{
    private const long F2KeyCode = 4194333L;

    [HarmonyPrefix]
    public static void Prefix(InputEvent inputEvent)
    {
        if (inputEvent is not InputEventKey key || !key.Pressed || key.Echo ||
            (long)key.Keycode != F2KeyCode)
        {
            return;
        }

        if (CcbPanelBridge.OpenRevertTab())
        {
            NGame.Instance?.GetViewport().SetInputAsHandled();
            return;
        }

        StandaloneUiBridge.ToggleFromHotkey();
    }
}

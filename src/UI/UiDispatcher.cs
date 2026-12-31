using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Screens.FeedbackScreen;

namespace CustomBalance.UI;

/// <summary>
/// F2 opens the revert tab: inside CustomCardBalance's shared panel when installed,
/// otherwise the standalone panel. F1/F3 continue to work via CustomCardBalance.
/// </summary>
[HarmonyPatch(typeof(NGame), nameof(NGame._Input))]
internal static class UiDispatcher
{
    internal const long F2KeyCode = 4194333L;

    [HarmonyPrefix]
    public static bool Prefix(InputEvent inputEvent)
    {
        if (inputEvent is not InputEventKey key || !key.Pressed || key.Echo ||
            (long)key.Keycode != F2KeyCode)
        {
            return true;
        }

        // Consume F2 entirely: the vanilla _Input handler also binds F2 to the
        // Feedback screen, which would otherwise pop up over the settings panel.
        if (CcbPanelBridge.OpenRevertTab())
        {
            NGame.Instance?.GetViewport().SetInputAsHandled();
            return false;
        }

        StandaloneUiBridge.ToggleFromHotkey();
        NGame.Instance?.GetViewport().SetInputAsHandled();
        return false;
    }
}

/// <summary>
/// Vanilla NFeedbackScreenOpener also listens to F2. Suppress it so F2 exclusively
/// opens Custom Balance's settings panel without the pink feedback popup on top.
/// </summary>
[HarmonyPatch(typeof(NFeedbackScreenOpener), nameof(NFeedbackScreenOpener._Input))]
internal static class FeedbackHotkeyGuard
{
    [HarmonyPrefix]
    public static bool Prefix(InputEvent inputEvent)
    {
        return inputEvent is not InputEventKey key || !key.Pressed || key.Echo ||
               (long)key.Keycode != UiDispatcher.F2KeyCode;
    }
}

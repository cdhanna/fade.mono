using System;

namespace Fade.MonoGame.Core;

/// <summary>
/// A touch screen, in a browser. The page turns a finger into the mouse (see index.html in Fade.MonoGame.Web2), so a
/// game reads a finger as it reads the mouse; this says whether it is a finger, so that the game can show what a finger
/// needs (bigger buttons, buttons for what the mouse does with its wheel or its right button), and tells the page when
/// a long press should be the right button. Off the web, and on a page with no touch, there is no finger: the hooks
/// are null and the answers are no.
/// </summary>
public static class TouchSystem
{
    /// <summary>Set by the browser host: whether the last thing the player pointed with was a finger.</summary>
    public static Func<bool> LastInputWasTouch;

    /// <summary>Set by the browser host: whether a finger held still should press the right button.</summary>
    public static Action<bool> LongPressIsRight;

    private static int _longPress = -1;

    public static bool IsTouch() => LastInputWasTouch != null && LastInputWasTouch();

    /// <summary>Tells the page, only when it changes: a game can say it every frame.</summary>
    public static void SetLongPress(bool on)
    {
        var value = on ? 1 : 0;
        if (value == _longPress) return;
        _longPress = value;
        LongPressIsRight?.Invoke(on);
    }
}

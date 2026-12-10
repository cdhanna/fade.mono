using System;
using System.Diagnostics;

namespace Fade.MonoGame.Core;

/// <summary>
/// Opens a web page outside the game, for <c>open url</c>.
///
/// On the desktop it is handed to the system, which opens it in the player's browser. In the
/// browser the page itself has to do it (window.open, in a new tab), and only the WebAssembly
/// project can reach that, so it sets <see cref="BrowserOpen"/> when it starts. A browser only
/// lets a page open a tab just after the player clicked or pressed a key; anything else, a
/// controller's button included, is blocked, and that comes back as false.
/// </summary>
public static class UrlSystem
{
    /// <summary>Set by the browser host: opens the url in a new tab, and says whether the browser let it.</summary>
    public static Func<string, bool> BrowserOpen;

    public static bool Open(string url)
    {
        if (string.IsNullOrWhiteSpace(url)) return false;
        if (!url.StartsWith("https://", StringComparison.OrdinalIgnoreCase) &&
            !url.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
        {
            Console.Error.WriteLine($"[fade] open url: only http and https pages can be opened, not '{url}'");
            return false;
        }

        if (BrowserOpen != null) return BrowserOpen(url);
        if (OperatingSystem.IsBrowser()) return false;

        try
        {
            using var _ = Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            return true;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[fade] open url: could not open '{url}': {ex.Message}");
            return false;
        }
    }
}

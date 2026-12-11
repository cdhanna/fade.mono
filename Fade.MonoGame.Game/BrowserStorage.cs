#if WEB2
using System;
using System.Reflection;
using System.Runtime.InteropServices.JavaScript;

namespace Fade.MonoGame.Core;

// The JSObject calls below are browser-only (CA1416). This file is only compiled for Web2, and
// every one of them goes through Store(), which is null anywhere OperatingSystem.IsBrowser() is not.
#pragma warning disable CA1416

/// <summary>
/// What a Web2 build keeps between visits, in the browser's localStorage: text under a key.
///
/// The page's file system is in memory and starts empty on every load, so anything written to
/// a file is gone the next time the game is opened. localStorage is not. It belongs to the
/// origin the page was served from, and several games can share an origin (itch.io serves
/// every HTML game from the same one), so every key starts with the name of the game's
/// assembly: <c>FishFishPop/prefs.json</c>.
///
/// It is reached as properties of the global localStorage object, which the browser treats the
/// same as getItem and setItem, so the page needs no script of its own for it. There is about
/// 5 MB of it for the whole origin; a write that does not fit fails, and is reported by the
/// caller, with the old value left as it was.
/// </summary>
public static class BrowserStorage
{
    private static JSObject _store;
    private static bool _unavailable;

    /// <summary>The key a name is kept under: the game's name, a slash, and the name.</summary>
    public static string KeyFor(string name)
    {
        var game = Assembly.GetEntryAssembly()?.GetName().Name;
        return string.IsNullOrEmpty(game) ? name : game + "/" + name;
    }

    /// <summary>The text kept under the key, or null when there is none.</summary>
    public static string Read(string key)
    {
        var store = Store();
        if (store == null) return null;
        var text = store.GetPropertyAsString(key);
        return string.IsNullOrEmpty(text) ? null : text;
    }

    /// <summary>Keep text under the key. Throws when the browser refuses it, most likely for want of room.</summary>
    public static void Write(string key, string text)
    {
        var store = Store() ?? throw new InvalidOperationException("this browser has no localStorage");
        store.SetProperty(key, text);
    }

    /// <summary>
    /// Forget the key. Written as empty, which <see cref="Read"/> gives back as nothing: a
    /// property of localStorage cannot be deleted through JSObject.
    /// </summary>
    public static void Remove(string key)
    {
        Store()?.SetProperty(key, "");
    }

    private static JSObject Store()
    {
        if (_store != null || _unavailable) return _store;
        try
        {
            if (OperatingSystem.IsBrowser())
                _store = JSHost.GlobalThis.GetPropertyAsJSObject("localStorage");
        }
        catch (Exception ex)
        {
            // A page with storage turned off (some private windows) throws on the first touch.
            Console.Error.WriteLine($"[fade] localStorage is not available, so nothing will be kept between visits: {ex.Message}");
        }
        _unavailable = _store == null;
        return _store;
    }
}
#endif

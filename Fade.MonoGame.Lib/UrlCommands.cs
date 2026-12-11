using Fade.MonoGame.Core;
using FadeBasic.SourceGenerators;

namespace Fade.MonoGame.Lib;

public partial class FadeMonoGameCommands
{
    /// <summary>
    /// <para>Opens a web page in the player's browser.</para>
    /// <para>Returns <c>1</c> when the page was opened, <c>0</c> when it could not be.</para>
    /// </summary>
    /// <remarks>
    /// Only <c>http://</c> and <c>https://</c> pages can be opened.
    ///
    /// On the desktop the page opens in the player's own browser, beside the game. When the game
    /// itself runs in a browser, the page opens in a new tab. A browser only allows that just after
    /// the player clicked or pressed a key, so open the page when a click or a key picks it. A
    /// button on a controller does not count: the browser blocks the tab, and this returns
    /// <c>0</c>, so the game can say where to find the page instead.
    /// </remarks>
    /// <example>
    /// Open a page when the player presses space:
    /// <code>
    /// font 1, "font"
    /// text 1, 470, 200, 1, "press space for the website"
    ///
    /// do
    ///   IF new key down(scancode("Space"))
    ///     opened = open url("https://example.com")
    ///   ENDIF
    ///   sync
    /// loop
    /// </code>
    /// </example>
    /// <param name="url">The address of the page.</param>
    /// <returns><c>1</c> if the page was opened, <c>0</c> if not.</returns>
    [FadeBasicCommand("open url")]
    public static int OpenUrl(string url)
    {
        return UrlSystem.Open(url) ? 1 : 0;
    }
}

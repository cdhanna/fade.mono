using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using Fade.MonoGame.Core;
using MonoGame.Runtime.Browser.WebGL2;

[assembly: SupportedOSPlatform("browser")]

// Fish Fish Pop in the browser. See Fade.MonoGame.Web2.csproj.
//
// The desktop Program.cs does a great deal this does not: no hot reload, no tests, no debugger,
// no Steam, no log file, no launch options. What is left is to say what this build is and run
// the program that was compiled into it.

// The program reads these the way it reads the ones the desktop Program.cs sets:
//   FISH_WEB         this is the web build: no Steam, no leaderboards, no achievements, no quitting.
//   FISH_STEAM_DEMO  and it is the demo: STEAM_DEMO_ROUNDS rounds, then the page that sends the
//                    player to the store page to wishlist the full game. see fish_headers_web.
//   FISH_VERSION     the version in the corner of the menu.
Environment.SetEnvironmentVariable("FISH_WEB", "1");
Environment.SetEnvironmentVariable("FISH_STEAM_DEMO", "1");
Environment.SetEnvironmentVariable("FISH_VERSION", "web");
// the sounds through SoLoud (built for the page by build/soloud-wasm.sh), with the filters the desktop Debug build
// has: the muffle and the reverb under the sea. ?audio=monogame on the address is MonoGame's own sound, without them.
var audio = LoadingScreen.Option("audio");
Environment.SetEnvironmentVariable("FADE_AUDIO", audio == "" ? "soloud" : audio);
// SoLoud's buffer, in frames (a power of 2, 256 to 16384): a sound is heard about two of them after it is played, so
// 1024 is ~46 ms at 44.1 kHz. it is mixed on the page's one thread, between frames, so one much smaller crackles when
// a frame is slow. ?audiobuffer=512 on the address tries another.
var audioBuffer = LoadingScreen.Option("audiobuffer");
Environment.SetEnvironmentVariable("FADE_AUDIO_BUFFER", audioBuffer == "" ? "1024" : audioBuffer);

// FOR MEASURING. ?perf=1 on the address turns on the frame timing log (FADE_PERF_LOG in Game1; a number is its
// slow-frame threshold in ms), which goes to the console and to the box index.html shows in the corner.
// ?effectscale=N runs the screen effect on a buffer N times the render size (FADE_SCREEN_EFFECT_SCALE; see RenderSystem).
var perf = LoadingScreen.Option("perf");
if (perf != "") Environment.SetEnvironmentVariable("FADE_PERF_LOG", perf);
// THE BACK BUFFER: 1140 x 640, the size the game draws everything at before the screen effect (see fish.fbasic).
// ?screen=1920x1080 tries another.
var screen = LoadingScreen.Option("screen").Split('x');
Environment.SetEnvironmentVariable("FISH_SCREEN_W", screen.Length == 2 ? screen[0] : "1140");
Environment.SetEnvironmentVariable("FISH_SCREEN_H", screen.Length == 2 ? screen[1] : "640");
var effectScale = LoadingScreen.Option("effectscale");
if (effectScale != "") Environment.SetEnvironmentVariable("FADE_SCREEN_EFFECT_SCALE", effectScale);
// ?skipempty=1 passes over render targets with nothing showing on them (FADE_SKIP_EMPTY_OUTPUTS; see RenderSystem).
var skipEmpty = LoadingScreen.Option("skipempty");
if (skipEmpty != "") Environment.SetEnvironmentVariable("FADE_SKIP_EMPTY_OUTPUTS", skipEmpty);
// ?renderscale=1 draws the world with one pixel per pixel, not 2 by 2 (FISH_RENDER_SCALE in fish.fbasic): every
// render target a quarter of the size.
var renderScale = LoadingScreen.Option("renderscale");
if (renderScale != "") Environment.SetEnvironmentVariable("FISH_RENDER_SCALE", renderScale);

// `open url` opens the page in a new tab. see UrlSystem.
UrlSystem.BrowserOpen = BrowserWindow.OpenTab;
// `touch input` and `set touch long press`: the page's finger, which it sends to the game as the mouse. see TOUCH in index.html.
TouchSystem.LastInputWasTouch = PageTouch.IsTouch;
TouchSystem.LongPressIsRight = PageTouch.SetLongPressRight;

// THE PACK. every content file comes in one download, Content/fish.pack (see the project), which the page starts
// as it opens (index.html). it goes back into the page's file system here, where the game opens them, before
// anything opens one.
LoadingScreen.Message("Downloading game data…");
await GamePack.Ready();
LoadingScreen.Message("Unpacking…");
await LoadingScreen.NextFrame();
var pack = new byte[GamePack.Length()];
GamePack.CopyTo(pack);
ContentPack.Unpack(pack, "/Content");
pack = null;

var game = new Game1(new GeneratedFade());

// The same as the game that ships on the desktop; see Program.cs there.
game.SetGcSettings(4096, paranoid: false);

// THE SOUNDS OF THE FIRST FRAME. the game decodes its sounds a little at a time once it is running (THE DECODE
// QUEUE, in AudioSystem), but these it starts playing in its setup, before its first frame, so they would be decoded
// there, with the page frozen. so they are decoded here first, behind the loading screen, which counts them, with a
// frame for the page to show it between pieces. the list is what the game played before its first frame on
// 2026-12-10: AudioSystem logs "was played before its turn to decode" for any sound that this misses.
string[] firstFrameSounds =
{
    "Fish/Audio/swap-swell-soft",
    "Fish/Audio/Music/loop-rumble",
    "Fish/Audio/Music/loop-wash",
    "Fish/Audio/Music/loop-current",
    "Fish/Audio/Music/loop-deep",
    "Fish/Audio/Music/loop-trickle",
    "Fish/Audio/Music/loop-crackle",
    "Fish/Audio/Music/loop-surf-above",
    "Fish/Audio/Music/loop-ambience",
    "Fish/Audio/Music/loop-ambience-low",
    "Fish/Audio/Music/loop-pad-dm",
    "Fish/Audio/Music/loop-pad-bb",
};
// (SoLoud reads the Ogg sounds itself, quickly enough that there is nothing to decode first.)
if (!SoLoudAudio.On && game.Content is FadeContentManager content)
{
    for (var i = 0; i < firstFrameSounds.Length; i++)
    {
        LoadingScreen.Message($"Decoding audio… {i + 1} / {firstFrameSounds.Length}");
        LoadingScreen.Progress((double)i / firstFrameSounds.Length);
        await LoadingScreen.NextFrame();
        var job = content.StartOggDecode(firstFrameSounds[i]);
        if (job == null) continue; // not an .ogg: the game loads it the usual way
        try
        {
            while (!job.Step(40)) await LoadingScreen.NextFrame();
            AudioSystem.AddPredecoded(firstFrameSounds[i], job.Finish());
        }
        catch (Exception ex)
        {
            job.Dispose();
            Console.Error.WriteLine($"[fade] could not decode '{firstFrameSounds[i]}' before the game: {ex.Message}");
        }
    }
    LoadingScreen.Message("Starting Fish Fish Pop…");
    LoadingScreen.Progress(null);
    await LoadingScreen.NextFrame();
}

// The browser drives the frames (requestAnimationFrame, through Emscripten), so this returns to
// it at once and the game runs one Tick per frame until it exits.
await BrowserGame.RunAsync(game);

// the page's loading screen, which stays until the game's first frame. see index.html.
static partial class LoadingScreen
{
    [JSImport("globalThis.fishLoading.message")]
    public static partial void Message(string text);

    [JSImport("globalThis.fishLoading.nextFrame")]
    public static partial Task NextFrame();

    // how full the bar is, 0 to 1; null for the bar that goes back and forth, for a wait with no measure.
    [JSImport("globalThis.fishLoading.option")]
    public static partial string Option(string name);

    [JSImport("globalThis.fishLoading.progress")]
    public static partial void Progress(double? fraction);
}

// the finger. see TOUCH in index.html.
static partial class PageTouch
{
    [JSImport("globalThis.fishTouch.isTouch")]
    public static partial bool IsTouch();

    [JSImport("globalThis.fishTouch.setLongPressRight")]
    public static partial void SetLongPressRight(bool on);
}

// the download index.html started. see THE PACK there.
static partial class GamePack
{
    [JSImport("globalThis.fishPack.ready")]
    public static partial Task Ready();

    [JSImport("globalThis.fishPack.length")]
    public static partial int Length();

    [JSImport("globalThis.fishPack.copyTo")]
    private static partial void CopyTo([JSMarshalAs<JSType.MemoryView>] Span<byte> into);

    public static void CopyTo(byte[] into) => CopyTo(into.AsSpan());
}

static class ContentPack
{
    // "FPK1", the number of files, each one's path and length, then the files. FishWritePack writes it.
    public static void Unpack(byte[] pack, string root)
    {
        var started = System.Diagnostics.Stopwatch.StartNew();
        int count;
        using (var r = new BinaryReader(new MemoryStream(pack, writable: false)))
        {
            if (new string(r.ReadChars(4)) != "FPK1") throw new InvalidDataException("Content/fish.pack is not a content pack");
            count = r.ReadInt32();
            var names = new string[count];
            var lengths = new int[count];
            for (var i = 0; i < count; i++)
            {
                names[i] = r.ReadString();
                lengths[i] = r.ReadInt32();
            }
            for (var i = 0; i < count; i++)
            {
                var path = Path.Combine(root, names[i]);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllBytes(path, r.ReadBytes(lengths[i]));
            }
        }
        Console.WriteLine($"[fade] unpacked {count} content files in {started.ElapsedMilliseconds} ms");
    }
}

static partial class BrowserWindow
{
    [JSImport("globalThis.open")]
    private static partial JSObject Open(string url, string target);

    // window.open gives back nothing when the browser blocked the tab: it only allows one just
    // after a click or a key, and a controller's button is neither.
    public static bool OpenTab(string url)
    {
        try
        {
            using var tab = Open(url, "_blank");
            if (tab == null) return false;
            // the store page gets no handle back on the game's page
            try { tab.SetProperty("opener", (JSObject)null); } catch (JSException) { }
            return true;
        }
        catch (JSException ex)
        {
            Console.Error.WriteLine($"[fade] open url: the browser refused '{url}': {ex.Message}");
            return false;
        }
    }
}

using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
#if !BROWSER
using ImGuiNET;
#endif
using FadeBasic.Launch;
using FadeBasic.Sdk;
using FadeBasic.Testing;
using FadeBasic.Virtual;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
#if !BROWSER
using Microsoft.Xna.Framework.Content.Pipeline.Extra;
#endif
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Graphics.Fade;
using GamePad = Microsoft.Xna.Framework.Input.GamePad;
using GamePadState = Microsoft.Xna.Framework.Input.GamePadState;
using Keyboard = Microsoft.Xna.Framework.Input.Keyboard;
using Keys = Microsoft.Xna.Framework.Input.Keys;
using SpriteBatch = Microsoft.Xna.Framework.Graphics.Fade.SpriteBatch;

using Mouse = Microsoft.Xna.Framework.Input.Mouse;

namespace Fade.MonoGame.Core;

public class Game1 : Microsoft.Xna.Framework.Game
{
    public ConcurrentQueue<QueuedTest> queuedTests = new ConcurrentQueue<QueuedTest>();
    public QueuedTest currentTest = null;
    // Set by MonoGameTestHost.AfterAllTestsAsync once MTP has dispatched every
    // test. Until then, an empty queue means "MTP hasn't enqueued the next one
    // yet" — not "we're done" — so the testMode branch must idle, not Quit.
    public volatile bool allTestsDone = false;

    public class QueuedTest
    {
        public FadeTestRunContext ctx;
        public CancellationToken ct;
        public FadeTestResult result;
        public TaskCompletionSource source;
    }
    // Runs while a test runs; a test that takes longer than FADE_TEST_TIMEOUT fails.
    private readonly Stopwatch _testClock = new Stopwatch();

    /// <summary>
    /// Ends the running test as failed and moves on to the next one. A runtime error, an exception
    /// from the game, or a timeout used to stop the program (or the whole process) with the test
    /// never reported, so a suite run hung or died with no test name.
    /// </summary>
    void FailCurrentTest(string message)
    {
        if (currentTest == null) return;
        currentTest.result.passed = false;
        currentTest.result.failureMessage = message;
        Console.Error.WriteLine($"[test] {currentTest.result.testName} failed: {message}");
        FileLog.WriteLine($"TEST FAILED {currentTest.result.testName}: {message}");
        currentTest.source.TrySetResult();
        currentTest = null;
        _fatal = null;
    }

    public async Task<FadeTestResult> QueueTest(FadeTestRunContext ctx, CancellationToken ct)
    {
        // return new FadeTestResult
        // {
        //     passed = true
        // };
        // add the data
        FileLog.WriteLine("Queue Test " + ctx.Entry.name);
        var q = new QueuedTest
        {
            ctx = ctx,
            ct = ct,
            result = new FadeTestResult
            {
                testName = ctx.Entry.name
            },
            // RunContinuationsAsynchronously: SetResult() is called from the
            // game's Update tick (main thread). With the default TCS options,
            // MTP's continuation would run inline on main, processing the
            // result and looping into the next test's RunTestAsync — all while
            // hijacking the thread that needs to be free to run the next
            // Update. This flag posts continuations to the ThreadPool, so the
            // game thread returns immediately after SetResult.
            source = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously)
        };
        queuedTests.Enqueue(q);
        await q.source.Task;
        return q.result;
    }
    
    private ILaunchable _fadeProgram;
    private GraphicsDeviceManager _graphics;
    private SpriteBatch _spriteBatch;
    public VirtualMachine _vm;
    // What actually runs the program each frame. With a launchable built with
    // FadeBackend=CSharp this is the compiled program (unless FADE_BACKEND=vm); otherwise
    // a VmRunner over _vm. _vm always exists: the debug session, F2 module reload and the
    // in-game console are VM features, and only work when the VM is the runner.
    public IFadeRunner Runner => _runner;
    private IFadeRunner _runner;
    private bool _runnerStarted;
    private bool RunningCompiled => _runner != null && !(_runner is VmRunner);
// Public so the browser JS bridge (Pages/Index.razor.cs) can drive
    // step/pause/breakpoint requests + drain outbound messages. Desktop
    // uses its TCP socket and never accesses this from outside.
    public DebugSession DebugSession => _debugSession;
    private DebugSession _debugSession;
#if BROWSER
    // Surfaces the BrowserDebugSession subclass for JS-bridged callers
    // that need its extra public helpers (Enqueue/DrainOutbound/DebugDataAccess).
    // Same instance as _debugSession — just typed more specifically.
    public BrowserDebugSession BrowserDebugSession => (BrowserDebugSession)_debugSession;
#endif
    private LaunchOptions _options;
#if !BROWSER
    public ImGuiRenderer _imguiRenderer;
    public ContentWatcher ContentWatcher;
#endif

    private Texture2D _pixel;

    // GC knobs funneled from fade.json's `settings.gc` block via SetGcSettings
    // (the Playground sends them; standalone exports read fade-manifest.json).
    // Applied to each VM in ResetFade. sweepInterval 0 → keep the VM default;
    // paranoid poisons freed memory + disables reuse so a use-after-free
    // surfaces immediately (diagnostic for GC-liveness bugs).
    private int _gcSweepInterval = ReadEnvInt("FADE_BASIC_GC_SWEEP");

    // Whether the Fade program runs under the debug session: breakpoints, stepping, and the
    // debug server that an editor attaches to. It checks for a breakpoint on every instruction,
    // which more than doubles what a frame of the program costs, so a game that is shipping
    // sets this to false before Run(). The FADE_NO_DEBUG environment variable turns it off
    // without a rebuild, for measuring.
    public bool DebugProgram { get; set; } = true;
    private bool _gcParanoid;

    // Frame timing log, for hunting stalls on a machine that has no profiler on it. Set the
    // FADE_PERF_LOG environment variable and the game writes one line a second to the console
    // (and so to log.txt in a shipped build): how long the Fade program and the drawing took per
    // frame, on average and at worst, and how many .NET collections ran. A frame that takes
    // more than FADE_PERF_LOG milliseconds of work (default 14, which leaves little of a 60 Hz
    // frame) gets a line of its own.
    //
    // A frame here is one drawn picture. With a fixed timestep MonoGame may run several updates
    // before it draws one (see PerfKnobs), so a frame's "program" is the Fade program across all
    // of its updates, and "updates" is the whole of every update, the program and the rest of the
    // engine's work. "other" is what is left of the time since the last frame: handing the picture
    // to the screen, waiting for it, and MonoGame sleeping while the window is behind others.
    private static readonly bool _perfLog = Environment.GetEnvironmentVariable("FADE_PERF_LOG") != null;
    private static readonly double _perfSpikeMs = Math.Max(ReadEnvInt("FADE_PERF_LOG"), 0) > 1 ? ReadEnvInt("FADE_PERF_LOG") : 14;
    private long _perfVmStart, _perfDrawStart, _perfWindowStart, _perfLastFrame;
    private double _perfVmSum, _perfVmMax, _perfDrawSum, _perfDrawMax, _perfFrameMax, _perfFrameVm;
    private int _perfFrames, _perfGc0, _perfGc1, _perfGc2;
    private double _perfGcPauseMs, _perfAudioSum, _perfAudioMax;
    private int _perfWindows;
    private int _perfFrameUpdates, _perfUpdatesSum, _perfUpdatesMax;
    private double _perfFrameUpdateMs, _perfUpdateMsSum, _perfOtherSum;
    private long _perfDrawCallsSum, _perfDrawCallsMax, _perfTexturesSum, _perfTargetsSum;

    private static int ReadEnvInt(string name)
    {
        return int.TryParse(Environment.GetEnvironmentVariable(name), out var value) ? value : 0;
    }

    private static double PerfMs(long from, long to)
    {
        return (to - from) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
    }

    private void PerfEndFrame()
    {
        var now = System.Diagnostics.Stopwatch.GetTimestamp();
        var drawMs = PerfMs(_perfDrawStart, now);
        var frameMs = _perfLastFrame == 0 ? 0 : PerfMs(_perfLastFrame, now);
        var otherMs = Math.Max(0, frameMs - _perfFrameUpdateMs - drawMs);
        _perfLastFrame = now;

        // What MonoGame sent to the graphics card for this picture, so far: Present() has not
        // happened yet, and it is what starts the counts again.
        var metrics = GraphicsDevice.Metrics;

        PerfSections.EndFrame();

        _perfFrames++;
        _perfVmSum += _perfFrameVm;
        _perfDrawSum += drawMs;
        _perfUpdatesSum += _perfFrameUpdates;
        _perfUpdateMsSum += _perfFrameUpdateMs;
        _perfOtherSum += otherMs;
        _perfDrawCallsSum += metrics.DrawCount;
        _perfTexturesSum += metrics.TextureCount;
        _perfTargetsSum += metrics.TargetCount;
        if (_perfFrameVm > _perfVmMax) _perfVmMax = _perfFrameVm;
        if (drawMs > _perfDrawMax) _perfDrawMax = drawMs;
        if (frameMs > _perfFrameMax) _perfFrameMax = frameMs;
        if (_perfFrameUpdates > _perfUpdatesMax) _perfUpdatesMax = _perfFrameUpdates;
        if (metrics.DrawCount > _perfDrawCallsMax) _perfDrawCallsMax = metrics.DrawCount;

        // A frame is slow when its work is, or when it came late for any other reason: the time
        // between frames also covers handing the picture to the screen, which is where a graphics
        // card that cannot keep up shows, and anything else the engine does outside of the two.
        // A collection by .NET stops everything, wherever it lands, so its pause is given too.
        var audioMs = AudioInstanceSystem.perfTicks * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        var audioPlays = AudioInstanceSystem.perfPlays;
        AudioInstanceSystem.perfTicks = 0;
        AudioInstanceSystem.perfPlays = 0;
        _perfAudioSum += audioMs;
        if (audioMs > _perfAudioMax) _perfAudioMax = audioMs;
        var gcPauseMs = GC.GetTotalPauseDuration().TotalMilliseconds;
        var gcMs = gcPauseMs - _perfGcPauseMs;
        _perfGcPauseMs = gcPauseMs;

        // The numbers are written the same way whatever language the machine is set to, so that a
        // log from anywhere reads, and parses, alike.
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        if (_perfFrameVm + drawMs > _perfSpikeMs || frameMs > _perfSpikeMs * 2)
        {
            Console.WriteLine(string.Create(inv,
                $"[perf] slow frame at {PerfMs(0, now) / 1000:F2} s: {_perfFrameUpdates} updates {_perfFrameUpdateMs:F1} ms" +
                $" (program {_perfFrameVm:F1} ms, of which {audioMs:F1} starting {audioPlays} sounds)" +
                $", draw {drawMs:F1} ms ({metrics.DrawCount} draw calls), other {otherMs:F1} ms" +
                $", .NET gc pause {gcMs:F1} ms, {frameMs:F1} ms since the last frame"));
        }
        _perfFrameVm = 0;
        _perfFrameUpdates = 0;
        _perfFrameUpdateMs = 0;

        if (_perfWindowStart == 0) _perfWindowStart = now;
        if (PerfMs(_perfWindowStart, now) >= 1000 && _perfFrames > 0)
        {
            var gc0 = GC.CollectionCount(0);
            var gc1 = GC.CollectionCount(1);
            var gc2 = GC.CollectionCount(2);
            var memory = GC.GetGCMemoryInfo();
            var n = (double)_perfFrames;
            var knobs = PerfKnobs.updateDelayMs > 0 || PerfKnobs.drawDelayMs > 0 || PerfKnobs.maxCatchUp != PerfKnobs.DefaultMaxCatchUp
                ? string.Create(inv, $" | knobs: update +{PerfKnobs.updateDelayMs:F1} ms, draw +{PerfKnobs.drawDelayMs:F1} ms, catch-up {(PerfKnobs.maxCatchUp > 0 ? PerfKnobs.maxCatchUp.ToString() : "MonoGame's own")}")
                : "";
            // MonoGame sleeps InactiveSleepTime (20 ms) on every frame while the window is not
            // in front, so a second in the background reads as about 40 frames.
            var background = IsActive ? "" : " | in background";
            var skipped = RenderSystem.skipEmptyOutputs
                ? string.Create(inv, $", {RenderSystem.outputsSkipped / (double)n:F1} empty skipped") : "";
            Console.WriteLine(string.Create(inv,
                $"[perf] {_perfFrames} frames, worst {_perfFrameMax:F1} ms" +
                $" | updates {_perfUpdatesSum / n:F1} per frame, max {_perfUpdatesMax}, {_perfUpdateMsSum / n:F2} ms" +
                $" | program avg {_perfVmSum / n:F2} max {_perfVmMax:F1}" +
                $" | draw avg {_perfDrawSum / n:F2} max {_perfDrawMax:F1}" +
                $", {_perfDrawCallsSum / n:F0} draw calls (max {_perfDrawCallsMax}), {_perfTexturesSum / n:F0} textures, {_perfTargetsSum / n:F0} targets{skipped}" +
                $" | other avg {_perfOtherSum / n:F2}" +
                $" | audio avg {_perfAudioSum / n:F2} max {_perfAudioMax:F1} | gc {gc0 - _perfGc0}/{gc1 - _perfGc1}/{gc2 - _perfGc2}" +
                $" | heap {GC.GetTotalMemory(false) >> 20} MB, memory load {memory.MemoryLoadBytes * 100 / Math.Max(memory.TotalAvailableMemoryBytes, 1)}%" +
                $" | sprites {SpriteSystem.spriteCount} texts {TextSystem.textSpriteCount} tweens {TweenSystem.tweenCount}{knobs}{background}"));
            _perfGc0 = gc0;
            _perfGc1 = gc1;
            _perfGc2 = gc2;
            _perfWindowStart = now;
            _perfFrames = 0;
            _perfVmSum = _perfVmMax = _perfDrawSum = _perfDrawMax = _perfFrameMax = 0;
            _perfAudioSum = _perfAudioMax = 0;
            _perfUpdatesSum = _perfUpdatesMax = 0;
            _perfUpdateMsSum = _perfOtherSum = 0;
            _perfDrawCallsSum = _perfDrawCallsMax = _perfTexturesSum = _perfTargetsSum = 0;
            RenderSystem.outputsSkipped = 0;

            // Where the program's time went, every 10 seconds. It used to be every 600 frames,
            // which at the 2 frames a second of a machine that cannot keep up is 5 minutes.
            if (++_perfWindows % 10 == 0)
            {
                var sections = PerfSections.Report();
                if (sections != null) Console.Write(sections);
            }
        }
    }

    private bool _autoAcceptNewBuilds;
    private bool _reloadRequestedFromUi;
    // Non-null while a host system is refusing reloads; surfaced in the debug UI so
    // an inert F1 has a visible explanation.
    private string _hostReloadBlockedReason;
    // State-preserving "module reload" (F2 / blue bar), distinct from F1's full
    // restart (red bar). See ModuleReloader.
    private readonly ModuleReloader _moduleReloader = new ModuleReloader();
    private bool _f2WasDown;
    // Parent-driven (Playground iframe) state-preserving reload. The editor's
    // Reload button arms a build via ReloadArm → ArmModuleReload; unlike the F2
    // path we auto-accept, so the frame safepoint applies it without a keypress.
    private FadeRuntimeContext _pendingWebReload;
    private bool _webReloadAutoAccept;

 
    /// <param name="windowWidth">
    /// Optional initial window width, applied BEFORE the device is created. 0 keeps the
    /// MonoGame default.
    /// </param>
    /// <param name="windowHeight">Optional initial window height. See <paramref name="windowWidth"/>.</param>
    public Game1(ILaunchable fadeProgram, bool autoAcceptNewBuilds=false, bool testMode=false,
        int windowWidth = 0, int windowHeight = 0)
    {
        _testMode = testMode;
        _autoAcceptNewBuilds = autoAcceptNewBuilds;
        _fadeProgram = fadeProgram;



        _graphics = new GraphicsDeviceManager(this);

        // WINDOW SIZE BELONGS HERE, before the device exists. Setting PreferredBackBuffer*
        // now makes the window be CREATED at that size; doing the same thing later means
        // ApplyChanges, which repositions an existing window -- on macOS that left the window
        // stuck and undraggable, and no amount of clamping or guarding the call fixed it.
        // A game program (which always runs after the window exists) therefore cannot do this;
        // it has to be handed in.
        //
        // The .csproj's window settings apply either way; a size handed in only takes the place
        // of its width and height (fullscreen is still the monitor's size).
        var sizeGiven = windowWidth > 0 && windowHeight > 0;
        if (sizeGiven)
        {
            _graphics.PreferredBackBufferWidth = windowWidth;
            _graphics.PreferredBackBufferHeight = windowHeight;
        }
#if !BROWSER
        ApplyBakedWindowSettings(keepSize: sizeGiven);
#endif
        Content.RootDirectory = "Content";
#if WEB2
        IsFixedTimeStep = false; // the steps are counted in Update instead: see THE BROWSER'S FIXED STEP
#endif
#if !KNI
        // Stock behaviour for every .xnb; also loads the .ogg sounds of a release built with
        // $(FadeMonoEncodeAudioToOgg). See FadeContentManager. Web2 as well: MonoGame's browser
        // host stages Content/ into the page's in-memory file system before the game starts, so
        // the files are read the same way as on the desktop.
        Content = new FadeContentManager(Services, "Content");
#endif
#if !BROWSER || WEB2
        // MonoGame's sound or SoLoud's, as $(FadeAudioBackend) or FADE_AUDIO says. See SoLoudAudio.
        // In the browser only on Web2, which links a SoLoud built for WebAssembly (build/soloud-wasm.sh); KNI has none.
#if BROWSER
        SoLoudAudio.Configure(null); // FADE_AUDIO, which the page's Program.cs sets
#else
        SoLoudAudio.Configure(BakedSetting("FadeAudioBackend"));
#endif
#endif
#if KNI
        // Browser has no filesystem to serve XNBs from. Swap the default
        // ContentManager for one backed by a dict the page fills via
        // RegisterAsset() before LoadProgram. The base Game.Content setter
        // disposes the old one for us.
        Content = new BrowserContentManager(Services) { RootDirectory = "Content" };
        _browserContent = (BrowserContentManager)Content;
#endif
        IsMouseVisible = true;
    }

#if KNI
    // Cached strongly-typed handle to the BrowserContentManager that
    // Content was swapped to in the ctor. JS-bridged callers
    // (WebRuntime.MonoGame Index.razor.cs RegisterContent) reach the
    // RegisterAsset API through this property.
    private BrowserContentManager _browserContent;
    public BrowserContentManager BrowserContent => _browserContent;

    // Convenience for the JS bridge: register a single asset by name.
    public void RegisterAsset(string name, byte[] bytes) =>
        _browserContent?.RegisterAsset(name, bytes);

    // microui renders the browser debug UI in the canvas. Context +
    // renderer are owned by DebugUISystem (browser flavor) — see
    // DebugUISystem.Browser.cs. Game1 just initializes them and ticks
    // the per-frame render in Draw.
#endif

#if !BROWSER
    /// <summary>
    /// The window the game's .csproj asked for: $(FadeWindowMode), $(FadeWindowWidth),
    /// $(FadeWindowHeight) and $(FadeWindowResizable), baked into the entry assembly as
    /// [AssemblyMetadata] by FadeBasic.MonoGame.App.targets. Applied here, before the window
    /// exists, for the same reason as the size above. Fade code can change all of it later.
    /// With <paramref name="keepSize"/>, the size the game handed in stands instead of
    /// $(FadeWindowWidth) and $(FadeWindowHeight); the mode and resizing still apply.
    ///
    /// Fullscreen is the same as `set fullscreen 1`: the back buffer is the size of the
    /// monitor. A test run never goes fullscreen; it would cover the screen of whoever ran it.
    /// </summary>
    /// <summary>One [AssemblyMetadata] value FadeBasic.MonoGame.App.targets baked into the exe, or null.</summary>
    private static string BakedSetting(string key)
    {
        var entry = System.Reflection.Assembly.GetEntryAssembly();
        if (entry == null) return null;
        foreach (var attribute in System.Reflection.CustomAttributeExtensions
                     .GetCustomAttributes<System.Reflection.AssemblyMetadataAttribute>(entry))
        {
            if (attribute.Key == key) return attribute.Value;
        }
        return null;
    }

    private void ApplyBakedWindowSettings(bool keepSize = false)
    {
        var entry = System.Reflection.Assembly.GetEntryAssembly();
        if (entry == null) return;

        string mode = null, width = null, height = null, resizable = null;
        foreach (var attribute in System.Reflection.CustomAttributeExtensions
                     .GetCustomAttributes<System.Reflection.AssemblyMetadataAttribute>(entry))
        {
            switch (attribute.Key)
            {
                case "FadeWindowMode": mode = attribute.Value; break;
                case "FadeWindowWidth": width = attribute.Value; break;
                case "FadeWindowHeight": height = attribute.Value; break;
                case "FadeWindowResizable": resizable = attribute.Value; break;
            }
        }

        if (!keepSize && int.TryParse(width, out var w) && int.TryParse(height, out var h) && w > 0 && h > 0)
        {
            _graphics.PreferredBackBufferWidth = w;
            _graphics.PreferredBackBufferHeight = h;
        }

        if (bool.TryParse(resizable, out var canResize))
        {
            Window.AllowUserResizing = canResize;
        }

        if (!_testMode && string.Equals(mode, "Fullscreen", StringComparison.OrdinalIgnoreCase))
        {
            var display = GraphicsAdapter.DefaultAdapter.CurrentDisplayMode;
            _graphics.IsFullScreen = true;
            _graphics.PreferredBackBufferWidth = display.Width;
            _graphics.PreferredBackBufferHeight = display.Height;
        }
    }

    /// <summary>
    /// The window's client area changed size, usually because the player dragged an edge.
    ///
    /// The platform has already resized the back buffer by the time this fires. What it has
    /// NOT done is tell the GraphicsDeviceManager, and PreferredBackBufferWidth/Height are
    /// what the rest of the engine treats as "the size of the window": the letterbox fit,
    /// the mouse mapping and `screen width` all read them. Left stale, the image keeps its
    /// old size and position inside the new window and every mouse coordinate is off.
    ///
    /// Deliberately no ApplyChanges. The device is already the right size, and ApplyChanges
    /// would resize the window to match the preferred size -- raising this event again, in
    /// the middle of the player's drag.
    /// </summary>
    private void OnWindowClientSizeChanged(object sender, EventArgs e)
    {
        var bounds = Window.ClientBounds;
        FitImageToWindow(bounds.Width, bounds.Height);

        // This is the size the window has settled at (a drag reports here once, when it is
        // let go), so it is the one worth remembering. Never the fullscreen size: that is
        // the monitor's, not one the player picked for the window.
        if (_graphics != null && !_graphics.IsFullScreen)
        {
            WindowMemorySystem.NoteSize(bounds.Width, bounds.Height);
        }
    }

#endif

    /// <summary>
    /// Record a new window size and re-fit the letterboxed image to it. Every platform: the
    /// browser's canvas changes size under the game the way a dragged window does.
    /// </summary>
    private void FitImageToWindow(int width, int height)
    {
        if (_graphics == null || _graphics.IsFullScreen) return;

        // A minimised window reports a zero-sized client area. Fitting the image into that
        // would divide by zero in the mouse mapping; keep the last real size instead.
        if (width <= 0 || height <= 0) return;

        if (width == _graphics.PreferredBackBufferWidth &&
            height == _graphics.PreferredBackBufferHeight) return;

        _graphics.PreferredBackBufferWidth = width;
        _graphics.PreferredBackBufferHeight = height;

        // No main buffer until the program's first `set render size` (or the default one).
        if (RenderSystem.mainBuffer != null)
        {
            RenderSystem.ResetRenderPositioning();
        }
    }

#if !BROWSER
    /// <summary>
    /// Run one whole frame at a window size the platform has not told MonoGame about yet.
    /// Called by <see cref="LiveResize"/> while the player is still dragging an edge.
    ///
    /// The back buffer size is borrowed for the one frame and then PUT BACK. MonoGame's own
    /// resize handling starts by comparing the new size with the one it has, and does nothing
    /// if they match -- including not updating the window's own record of its size and not
    /// raising ClientSizeChanged. Leaving the new size in place would make every resize the
    /// drag queued up look like a no-op when MonoGame finally gets to them, and the window
    /// would be left believing it is the size it was before the drag.
    /// </summary>
    internal void TickAtWindowSize(int width, int height)
    {
        if (_graphics == null || _graphics.IsFullScreen) return;
        if (width <= 0 || height <= 0) return;
        if (_spriteBatch == null) return; // still starting up

        var pp = GraphicsDevice.PresentationParameters;
        var oldWidth = pp.BackBufferWidth;
        var oldHeight = pp.BackBufferHeight;

        pp.BackBufferWidth = width;
        pp.BackBufferHeight = height;
        FitImageToWindow(width, height);
        try
        {
            Tick();
        }
        finally
        {
            pp.BackBufferWidth = oldWidth;
            pp.BackBufferHeight = oldHeight;
        }
    }
#endif

    protected override void Initialize()
    {
        // initialize calls Load Content
        base.Initialize();

        // Pick up an optional content builder the host registered in
        // Game.Services (the template does this in Debug desktop builds) so
        // ContentSystem can build/hot-reload assets in-process. Null otherwise.
        ContentSystem.ResolveContentBuilder(Services);

        // Optional host-supplied systems (netcode, custom overlays), same
        // Game.Services seam as the content builder above. See IFadeHostSystem.
        HostSystemRegistry.Resolve(this);

#if !BROWSER
        // A release that ships its sounds as .ogg decodes them all here, before the VM exists, so
        // the program never waits on a decode. Nothing to do (and nothing found) in a dev build.
        (Content as FadeContentManager)?.PreloadOggSounds();
#endif

        ResetFade();
        RecordSystem.ApplyTurbo(this, GameSystem.graphicsDeviceManager);

#if !BROWSER
        // A window the player can drag to a new size (see `set window resizable`). Subscribed
        // unconditionally: the event only fires while resizing is allowed, or when something
        // else changes the client area, and both want the same bookkeeping.
        Window.ClientSizeChanged += OnWindowClientSizeChanged;

        // And keep drawing WHILE an edge is being dragged, instead of only once it is let go.
        LiveResize.Install(this);
#endif

#if !BROWSER
        // Desktop: prefer a project-local Content/FadeSpriteBatchEffect.xnb
        // (compiled from a local FadeSpriteBatchEffect shader) so shader edits
        // hot-reload. Otherwise load the engine shader baked into this assembly
        // at build time, so a packaged consumer with no content pipeline still
        // gets the real Fade sprite effect.
        if (HasLocalContent("FadeSpriteBatchEffect"))
        {
            _customSpriteEffect = ContentWatcher.Watch<Effect>("FadeSpriteBatchEffect");
            _fadeEffect = new FadeSpriteEffect(_customSpriteEffect.Asset);
        }
        else
        {
            _usingEmbeddedSpriteEffect = true;
            _fadeEffect = new FadeSpriteEffect(LoadEmbeddedEffect("FadeSpriteBatchEffect"));
        }
        _spriteBatch = new SpriteBatch(GraphicsDevice, _fadeEffect);

        _imguiRenderer = new ImGuiRenderer(this);
        _imguiRenderer.RebuildFontAtlas();
#else
        // Browser: load the engine FadeSpriteBatchEffect baked into this
        // assembly (patched for KNI BlazorGL at build time — MGFX v10) so Fade's
        // custom sprite shader works on the web. Previously this fell back to
        // KNI's feature-less built-in SpriteEffect, which silently dropped the
        // per-sprite custom-effect features a bunch of sprite commands rely on.
        var fadeEffect = new FadeSpriteEffect(LoadEmbeddedEffect("FadeSpriteBatchEffect"));
        _spriteBatch = new SpriteBatch(GraphicsDevice, fadeEffect);

        // Browser debug UI flows through DebugRegistry → Playground
        // Tweakpane Inspector (provider-driven, HTML overlay). See
        // Debug/IDebugProvider.cs + the [JSInvokable] DebugListTypes
        // surface in WebRuntime.MonoGame/Pages/Index.razor.cs.
#endif

        // Cross-platform: register IDebugProvider instances so the
        // browser JS bridge (Pages/Index.razor.cs's JSInvokables) can
        // route generic inspector RPC calls — "list sprites", "get
        // sprite 5", "set sprite 5 position.X 42.5" — to the matching
        // game system. Registry replaces by TypeName so hot-reload
        // doesn't leak stale providers.
        Core.Debug.DebugRegistry.Register(new Core.Debug.MetadataDebugProvider());
        Core.Debug.DebugRegistry.Register(new Core.Debug.SpriteDebugProvider());
        Core.Debug.DebugRegistry.Register(new Core.Debug.TransformDebugProvider());
        Core.Debug.DebugRegistry.Register(new Core.Debug.TweenDebugProvider());
        Core.Debug.DebugRegistry.Register(new Core.Debug.ColliderDebugProvider());
        Core.Debug.DebugRegistry.Register(new Core.Debug.TextDebugProvider());
        Core.Debug.DebugRegistry.Register(new Core.Debug.SfxDebugProvider());
        Core.Debug.DebugRegistry.Register(new Core.Debug.TextureDebugProvider());
        // Core.Debug.DebugRegistry.Register(new Core.Debug.RenderOutputDebugProvider());
        Core.Debug.DebugRegistry.Register(new Core.Debug.EffectDebugProvider());
    }

    private static DateTimeOffset _dbgTime;
    private static void StartTracking() => _dbgTime = DateTimeOffset.Now;

    private static void PrintTracking(string title)
    {
        Console.WriteLine($"{title} took {(DateTimeOffset.Now - _dbgTime).TotalMilliseconds}");
        _dbgTime = DateTimeOffset.Now;
    }

    public void Restart()
    {
        // UnloadContent();
        //
        // LoadContent();
        ResetFade();

    }

    /// <summary>
    /// The program asked to be started again from the top (`restart program`). It happens at the
    /// start of the next update, the same way the F1 restart does, so the frame that asked finishes
    /// first. A test run never restarts: the test platform owns which program runs.
    /// </summary>
    public bool RequestRestart()
    {
        if (_testMode) return false;
        _reloadRequestedFromUi = true;
        return true;
    }

    // Public entry point for swapping in a newly-compiled Fade program at
    // runtime (browser hot-reload, desktop test runner). Sets the new
    // ILaunchable and flags a reload — the Update loop picks it up on the
    // next tick, mirroring how F1 reload + `requestReload` flow today.
    // Funnel for fade.json's `settings.gc` block. The Playground reads the
    // manifest and calls this (through the JS bridge / [JSInvokable]) before/at
    // run time; standalone exports call it from their self-boot. Stored on the
    // game so it survives ResetFade's `_options` reassignment, and applied to
    // the live VM immediately so toggling paranoid mid-session takes effect on
    // the next collection.
    public void SetGcSettings(int sweepInterval, bool paranoid)
    {
        _gcSweepInterval = sweepInterval;
        _gcParanoid = paranoid;
        if (_vm != null)
        {
            if (sweepInterval > 0) _vm.sweepInterval = sweepInterval;
            ApplyParanoidGc(_vm, paranoid);
        }
    }

    // `VmHeap.paranoid` (poison freed memory + no reuse) is a newer engine
    // field. This project builds against the PUBLISHED FadeBasic.Lang.Core,
    // which may predate it — so set it via reflection: a no-op on an older
    // engine, live once FadeBasic is republished with the field. `sweepInterval`
    // is long-standing and set directly. Reflection cost is irrelevant (called
    // once per program load), and boxing the heap struct is required to write a
    // struct field that lives on the VM.
    private static void ApplyParanoidGc(VirtualMachine vm, bool paranoid)
    {
        try
        {
            var heapField = typeof(VirtualMachine).GetField("heap");
            if (heapField == null) return;
            var heapBox = heapField.GetValue(vm);
            var paranoidField = heapBox?.GetType().GetField("paranoid");
            if (paranoidField == null) return; // older engine without the diagnostic
            paranoidField.SetValue(heapBox, paranoid);
            heapField.SetValue(vm, heapBox); // write the mutated struct back
        }
        catch { /* diagnostic knob only — never break a run over it */ }
    }

    public void LoadProgram(ILaunchable program)
    {
        _fadeProgram = program;
        if (program is FadeRuntimeContext ctx)
        {
            GameReloader.SetBuild(ctx);
        }
        _reloadRequestedFromUi = true;
    }

    // Parent-driven state-preserving reload (Playground iframe Reload button).
    // Classifies the supplied build against the LIVE VM right now and, unless
    // it's PermanentlyRude, stashes it for the next frame safepoint to apply
    // live (state preserved). Distinct from LoadProgram, which does a FULL swap
    // (rebuilds the VM, resets state). Returns the verdict; rudeReason is set
    // when the edit can't apply live (the caller should offer a full Run).
    public FadeBasic.Virtual.HotReload.Verdict ArmModuleReload(FadeRuntimeContext ctx, string source, out string rudeReason)
    {
        var verdict = _moduleReloader.ArmAndClassify(ctx, source);
        rudeReason = _moduleReloader.RudeReason;
        Console.WriteLine($"[module-reload:web] arm verdict={verdict} enabled={_moduleReloader.IsEnabled}"
            + (verdict == FadeBasic.Virtual.HotReload.Verdict.PermanentlyRude ? $" rude={rudeReason}" : "")
            + " — commit is driven per-frame via TryCommitPending until it lands");
        if (verdict == FadeBasic.Virtual.HotReload.Verdict.PermanentlyRude)
        {
            // Never applies live — don't leave it pending (no blue bar, no
            // wasted per-frame reclassify). The caller restarts via Run.
            _pendingWebReload = null;
            _webReloadAutoAccept = false;
        }
        else
        {
            _pendingWebReload = ctx;
            _webReloadAutoAccept = true;
        }
        return verdict;
    }

#if BROWSER
    // Flip the game in/out of test mode at runtime. Desktop sets these via
    // ctor + LaunchOptions env vars at boot; the browser doesn't have that
    // option, so we expose a single atomic setter the page calls before
    // invoking a test through MonoGameTestHost.
    //
    //  - `_testMode` controls the Update-loop's dequeue-and-run branch.
    //  - `_options.debug` controls whether the DebugSession arms breakpoint
    //    / pause handling. Tests-with-debug need this set; test-only-run
    //    doesn't, but leaving it on is harmless because no debug client
    //    will issue pauses.
    //  - `suppressExitOnProgramEnd` keeps `_debugSession` alive across
    //    test-VM completions; without it, the first finished test would
    //    SendExitedMessage and drop the debugger.
    //
    // When the page wants to resume normal play, it calls
    // SetTestMode(false) and then LoadProgram(userSource) — ResetFade
    // re-evaluates `_options.debug` against `_testMode`, and the dequeue
    // branch is skipped on each tick.
    public void SetTestMode(bool enabled, bool withDebug = false)
    {
        _testMode = enabled;
        _testModeWithDebug = withDebug;
        if (_options != null)
        {
            // Force-enable debug on opt-in; never force-off — a previously
            // armed Run session shouldn't have its debug surface stripped
            // just because we flipped into test mode.
            if (withDebug) _options.debug = true;
        }
        if (_debugSession != null)
        {
            _debugSession.suppressExitOnProgramEnd = enabled;
        }
    }
#endif

    bool IsNewBuildAvailable()
    {
        return GameReloader.LatestBuild != null && GameReloader.LatestBuild != _fadeProgram;
    }
    
    public void ResetFade(Action<VirtualMachine> customize=null, TestManifestEntry testEntry=null)
    {

        // var x = Content.GetRootDirectoryFullPath();
        // Console.WriteLine("CONTENT DIR: " + x);
        // Console.WriteLine("CURR DIR: " + GameReloader.GetRoot());
        // Environment.Exit(0);
        // _vm = GameReloader.LatestMachine;
        // if (_vm == null)
        var oldVm = _vm;
        {
            // A FadeBackend=CSharp build carries no bytecode. The VM is then only a stand-in for the
            // VM-side features (debug session, module reload), which are off while compiled code runs.
            _vm = FadeRunners.HasBytecode(_fadeProgram)
                ? new VirtualMachine(_fadeProgram.Bytecode)
                {
                    hostMethods = HostMethodTable.FromCommandCollection(_fadeProgram.CommandCollection)
                }
                : VirtualMachine.CreateHostContext();
        }
        // Apply GC knobs from fade.json settings (funneled in via SetGcSettings)
        // to the freshly-built VM. sweepInterval 0 → keep the VM default.
        if (_gcSweepInterval > 0) _vm.sweepInterval = _gcSweepInterval;
        ApplyParanoidGc(_vm, _gcParanoid);
        customize?.Invoke(_vm);

        // Bind the module reloader to the newly-built VM. Baseline source comes
        // from the running program's SourceMap (desktop runtime context); a
        // no-op if the program can't provide source.
        _moduleReloader.Bind(_vm, _fadeProgram.CommandCollection, _fadeProgram as FadeRuntimeContext);

        // Pick the backend. The compiled program starts a test by name; the VM was already
        // positioned at the test's entry by `customize`.
        _runnerStarted = false;
        if (FadeRunners.UseCompiled(_fadeProgram))
        {
            var program = ((ICompiledLaunchable)_fadeProgram).CreateCompiledProgram();
            if (testEntry != null && !program.StartTest(testEntry.name))
            {
                throw new InvalidOperationException($"the compiled program has no test named {testEntry.name}");
            }
            _runner = program;
            Console.WriteLine(FadeRunners.HasBytecode(_fadeProgram)
                ? "[fade] running the compiled C# program (set FADE_BACKEND=vm for the bytecode VM)"
                : "[fade] running the compiled C# program (build with -p:FadeBackend=VM for the bytecode VM)");
        }
        else
        {
            _runner = new VmRunner(_vm);
        }

        // LaunchOptions had a static initializer that allocated a TCP port
        // for DAP — System.Net.Sockets is unavailable in WASM, so touching
        // LaunchOptions crashed the type permanently in browser. The local
        // FadeBasic source (ProjectReferenced from this csproj's browser
        // TFM) wraps the allocation in try/catch, so DefaultOptions stays
        // usable in WASM. We still skip StartServer in browser — there's
        // no socket; the JS-bridged DebugBridge wraps StartDebugging
        // directly instead.
        _options = LaunchOptions.DefaultOptions;

        // Enable debug for normal runs and for test-debug runs.
        // Plain test runs (withDebug=false) stay non-debug so the Execute2
        // path runs without breakpoint overhead.
        // The Fade debugger steps the VM, so it is off while the compiled program runs.
        if ((!_testMode || _testModeWithDebug) && DebugProgram && Environment.GetEnvironmentVariable("FADE_NO_DEBUG") == null
            && !RunningCompiled)
        {
            _options.debug = true;
            _options.debugWaitForConnection = false;
        }

        if (_debugSession != null)
        {
            _debugSession.Restart(_vm, _fadeProgram.DebugData, _fadeProgram.CommandCollection);
#if BROWSER
            // Restart() resets debuggerSaidHello=0 + debuggerReset=1,
            // which would make the next StartDebugging enter a
            // Thread.Sleep wait loop expecting a TCP-side PROTO_HELLO.
            // Browser has no socket; re-mark connected so the wait
            // short-circuits.
            ((BrowserDebugSession)_debugSession).MarkConnected();
#endif
        }
        else
        {
#if BROWSER
            // Browser uses a subclass that exposes the queues + helpers
            // for the JS bridge (Pages/Index.Debug.cs).
            _debugSession = new BrowserDebugSession(_vm, _fadeProgram.DebugData, _fadeProgram.CommandCollection,
                _options, "Fade.Mono");
#else
            _debugSession = new DebugSession(_vm, _fadeProgram.DebugData, _fadeProgram.CommandCollection, _options,
                "Fade.Mono");
#endif
            // Tests run multiple programs through one debug session and rely on
            // Restart() between them; auto-EXITED at end-of-program would drop
            // the debugger before the next test's Restart fires.
            _debugSession.suppressExitOnProgramEnd = _testMode;
#if !BROWSER
            // Desktop: open a real DAP socket. Browser uses JS-bridged
            // tick/drain (Pages/Index.razor.cs's DebugBridge surface) and
            // never opens a socket — no StartServer needed.
            if (_options.debug)
            {
                _debugSession.StartServer();
            }
#endif
        }
#if !BROWSER
        DebugUISystem.debugSession = _debugSession;
        DebugUISystem.commandCollection = _fadeProgram.CommandCollection;
        DebugUISystem.isNewBuildAvailable = IsNewBuildAvailable;
        DebugUISystem.requestReload = () => _reloadRequestedFromUi = true;
#endif

        StartTracking();
        GameSystem.ResetAll();
        PrintTracking("Reset All Systems");

        ContentSystem.BuildContent();
        
        GameSystem.game = this;
        GameSystem.graphicsDeviceManager = _graphics;
        TransformSystem.GetTransformIndex(0, out _, out _); // create a blank index-0 
        RenderSystem.SetMainRenderSize(1920, 1080);
        TextureSystem.GetTextureIndex(0, out var pixelIndex, out var pixelTex);
        pixelTex.descriptor = new TextureDescriptor(); // TODO: maybe add a frame dev?
        pixelTex.SetComputedTexture(_pixel);
        TextureSystem.textures[pixelIndex] = pixelTex;

        FileLog.WriteLine("Finsihed resetting...");
    }
    

    // KNI's Game.OnExiting takes (object, EventArgs); upstream MonoGame
    // ships a (object, ExitingEventArgs) overload. Both compile against the
    // same logical signature when guarded.
#if !BROWSER
    protected override void OnExiting(object sender, ExitingEventArgs args)
    {
        RecordSystem.Finish();
        HostSystemRegistry.Shutdown();
        SoLoudAudio.Shutdown();
        Content.Dispose();
        // In test mode the debug session's auto-EXITED at end-of-program is
        // suppressed (so individual tests don't drop the debugger), so emit
        // it explicitly now that the whole test run is wrapping up.
        // ShutdownServer below waits for outboundMessages to drain, so the
        // client reliably receives this before the socket closes.
        if (_testMode) _debugSession?.SendExitedMessage();
        _debugSession?.ShutdownServer();
        Console.WriteLine("Game exited...");
        base.OnExiting(sender, args);
    }
#endif
    // Browser: KNI's Game.OnExiting has a different signature than
    // upstream MonoGame's and there's no window to close anyway — JS owns
    // shutdown via the rAF loop returning. Skip the override entirely.

    protected override void LoadContent()
    {
#if !BROWSER
        ContentWatcher = new ContentWatcher(Content);
        ContentWatcher.Init();
#endif

        _pixel = new Texture2D(GraphicsDevice, 1, 1);
        _pixel.SetData(new Color[]{Color.White});
        GizmoSystem.pixelTexture = _pixel;
    }

    private bool _justReloaded = false;
#if !BROWSER
    private WatchedAsset<Effect> _customSpriteEffect;
    private FadeSpriteEffect _fadeEffect;
    // True when the sprite effect came from the baked-in resource rather than a
    // live-watched local Content/FadeSpriteBatchEffect.xnb — skip hot-reload.
    private bool _usingEmbeddedSpriteEffect;
#endif
    // Holds loaded embedded content (e.g. the baked sprite shader) alive;
    // disposing a ContentManager unloads its assets, so this is never disposed.
    private ContentManager _embeddedContentManager;

#if !BROWSER
    // A project-local Content/<name>.xnb (built from a local shader of the same
    // name) overrides the baked engine copy and is hot-reloaded. ContentWatcher
    // resolves against the title content root (AppContext.BaseDirectory/Content).
    // An .xnb.br is the same asset in a release built with $(FadeMonoCompressContent); the content
    // manager inflates it when it is loaded.
    private static bool HasLocalContent(string assetName) =>
        File.Exists(Path.Combine(AppContext.BaseDirectory, "Content", assetName + ".xnb")) ||
        File.Exists(Path.Combine(AppContext.BaseDirectory, "Content", assetName + Fade.MonoGame.Content.CompressedContent.Suffix));
#endif

    // Loads an Effect from an XNB baked into this assembly as an embedded
    // resource (LogicalName "<assetName>.xnb", produced by the
    // BakeEngineSpriteEffect build target). Works on desktop and KNI browser.
    private Effect LoadEmbeddedEffect(string assetName)
    {
        var asm = typeof(Game1).Assembly;

        // This assembly is backend-agnostic and carries a baked shader for EACH
        // desktop backend, because which one is loaded is the app's choice and is
        // not knowable when this assembly is compiled. Ask the MonoGame that is
        // actually running: DesktopGL embeds its stock effects as *.ogl.mgfxo,
        // Native compiles them into its native runtime library and embeds none.
        //
        // Preferred first, then any variant — a Web build bakes only the one, and
        // an older single-variant assembly still resolves through the fallback.
        var preferred = GraphicsBackend.Suffix + ".xnb";
        var resourceName =
            FindResource(asm, assetName + "." + preferred)
            ?? FindResource(asm, assetName + ".xnb")
            ?? asm.GetManifestResourceNames()
                  .FirstOrDefault(n => n.Contains(assetName + ".", StringComparison.Ordinal)
                                    && n.EndsWith(".xnb", StringComparison.Ordinal))
            ?? throw new InvalidOperationException(
                    $"Baked content '{assetName}' not found in {asm.GetName().Name} " +
                    $"(wanted the {preferred} variant). " +
                    "Ensure the BakeEngineSpriteEffect build target ran.");

        var manager = (EmbeddedResourceContentManager)(_embeddedContentManager ??=
            new EmbeddedResourceContentManager(Services, asm));
        manager.Map(assetName, resourceName);
        return manager.Load<Effect>(assetName);
    }

    // Exact match, or a name ending in ".<wanted>" for a namespace-qualified resource.
    private static string FindResource(Assembly asm, string wanted) =>
        asm.GetManifestResourceInfo(wanted) != null
            ? wanted
            : asm.GetManifestResourceNames()
                 .FirstOrDefault(n => n.EndsWith("." + wanted, StringComparison.Ordinal));


    // ContentManager that serves Load<T>(assetName) from embedded-resource
    // streams instead of files. Never disposed (see _embeddedContentManager).
    private sealed class EmbeddedResourceContentManager : ContentManager
    {
        private readonly Assembly _assembly;
        private readonly System.Collections.Generic.Dictionary<string, string> _resourceByAsset = new();

        public EmbeddedResourceContentManager(IServiceProvider services, Assembly assembly)
            : base(services) => _assembly = assembly;

        public void Map(string assetName, string resourceName) =>
            _resourceByAsset[assetName] = resourceName;

        protected override Stream OpenStream(string assetName)
        {
            if (!_resourceByAsset.TryGetValue(assetName, out var resourceName))
                throw new ContentLoadException($"No embedded resource mapped for asset '{assetName}'.");
            return _assembly.GetManifestResourceStream(resourceName)
                ?? throw new ContentLoadException($"Embedded resource '{resourceName}' missing.");
        }
    }
    private VirtualRuntimeException _fatal;
    private Task<int?> _t;
    private bool _testMode;
    private bool _testModeWithDebug;

    // Around the real update (UpdateFrame, which has a dozen ways out), for what has to happen on
    // every one of them: the frame timing log counts them and times the whole of each, and
    // PerfKnobs can make each one slower, and limit how many MonoGame runs before it draws.
#if WEB2
    // how long a frame spends decoding the sounds that are waiting, out of the 16.7 ms of a frame at 60
    private const double DecodeBudgetMs = 6;
#endif

#if WEB2
    // THE BROWSER'S FIXED STEP. the game is written for MonoGame's fixed timestep: every update is one step of
    // TargetElapsedTime. MonoGame keeps to it by waiting, when a frame comes before a step has gone by, and in the
    // browser it cannot sleep, so it spun on the clock: 60% of the page's one thread, measured 2026-12-10, which is
    // the thread SoLoud mixes the sound on too. so here MonoGame's step is off (IsFixedTimeStep, in the constructor)
    // and the steps are counted here instead: each browser frame runs as many whole steps as have gone by (none, and
    // it is not drawn; at most MaxWebSteps), with a frame within a millisecond of one step taken as exactly one, so a
    // 60 Hz display does one step a frame without drifting.
    private TimeSpan _webOwed, _webTotal;
    private const int MaxWebSteps = 4;

    protected override void Update(GameTime gameTime)
    {
        var step = TargetElapsedTime;
        var elapsed = gameTime.ElapsedGameTime;
        if (Math.Abs((elapsed - step).TotalMilliseconds) < 1) elapsed = step;
        _webOwed += elapsed;
        if (_webOwed > step * MaxWebSteps) _webOwed = step * MaxWebSteps;
        var steps = 0;
        while (_webOwed >= step)
        {
            _webOwed -= step;
            _webTotal += step;
            steps++;
            UpdateStep(new GameTime(_webTotal, step));
        }
        if (steps == 0) SuppressDraw();
    }

    private void UpdateStep(GameTime gameTime)
#else
    protected override void Update(GameTime gameTime)
#endif
    {
        var maxElapsed = PerfKnobs.MaxElapsedTime(TargetElapsedTime);
        if (MaxElapsedTime != maxElapsed) MaxElapsedTime = maxElapsed;

        var start = _perfLog ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
        try
        {
            UpdateFrame(gameTime);
        }
        catch (Exception ex) when (_testMode && currentTest != null)
        {
            // an exception from the game itself (not the Fade program) fails this test, not the run
            FailCurrentTest($"the game threw {ex.GetType().Name}: {ex.Message}");
        }
        PerfKnobs.BusyWait(PerfKnobs.updateDelayMs);
        PerfKnobs.CountUpdate();
        if (_perfLog)
        {
            _perfFrameUpdates++;
            _perfFrameUpdateMs += PerfMs(start, System.Diagnostics.Stopwatch.GetTimestamp());
        }
    }

    private void UpdateFrame(GameTime gameTime)
    {
        // a recording steps the clock by one frame of the video per frame. see RecordSystem.
        gameTime = RecordSystem.Clock(gameTime, advance: true);

        // a string table edited on disk (Debug) is reloaded here, on the game's thread
        LocalizationSystem.Poll();
#if !BROWSER
        // Escape to quit only makes sense on desktop. Browser closes the tab.
        // A game can turn it off with `disable escape quit`, to use the key for something else.
        if (InputSystem.escapeQuits && Keyboard.GetState().IsKeyDown(Keys.Escape) )
        {
            Exit();
        }
#endif

        // TODO: need to let the current test run to completion.
        if (_testMode)
        {
            if (currentTest == null)
            {
                if (queuedTests.TryDequeue(out var nextTest))
                {
                    FileLog.WriteLine("DEQUEED TEST");
                    _justReloaded = true;
                    _reloadRequestedFromUi = false;
                    _fadeProgram = nextTest.ctx.Launchable;

                    FileLog.WriteLine("FadeProgram: " + nextTest.ctx.Launchable.Bytecode.Length);
                    currentTest = nextTest;
                    _testClock.Restart();
                    ResetFade(testEntry: nextTest.ctx.Entry, customize: vm =>
                    {
                        vm.instructionIndex = nextTest.ctx.Entry.entryPointAddress;
                        // Without this, ASSERT_FAIL ops take the
                        // "main-program execution" branch in
                        // VirtualMachine.Execute2 (line 1436+), which
                        // treats the assert as a hard runtime error and
                        // *never sets* vm.assertionFailure — the result
                        // collector below then reports the test as
                        // passed. The test-execution branch (line 1408+)
                        // populates vm.assertionFailure with the
                        // sourceText / reason / call-stack we need.
                        vm.isTestExecution = true;
                    });
                    return;
                }
                if (allTestsDone)
                {
                    Quit();
                    return;
                }
                // wait for a test to start. 
                return;
            }
            else
            {
                // is the current test cancelled?
                if (currentTest.ct.IsCancellationRequested)
                {
                    FileLog.WriteLine("TRYING TO CANCEL EARLY");
                    currentTest.source.TrySetCanceled(currentTest.ct);
                    currentTest = null;
                    return;
                }

                if (FadeTestExecutor.Timeout is TimeSpan limit && _testClock.Elapsed > limit)
                {
                    FailCurrentTest($"timed out after {limit.TotalSeconds:0.#} s ({FadeTestExecutor.ENV_TEST_TIMEOUT})");
                    return;
                }
            }
        }
        
   
        // F1 restarts the program, which is for working on a game. A shipped game turns
        // DebugProgram off (see Program.cs), and a player who leans on F1 must not lose a run.
        var f1Down = DebugProgram && Keyboard.GetState().IsKeyDown(Keys.F1);
        if ((!_justReloaded && f1Down) || _reloadRequestedFromUi)
        {
            // A host system may hold state a restart would invalidate -- a live
            // lockstep session being the motivating case, where reloading only our
            // copy of the program desyncs us from every peer. Bail out entirely
            // rather than falling through to Restart().
            if (!HostSystemRegistry.CanReload(Fade.MonoGame.Contracts.ReloadKind.FullRestart, out var blockReason))
            {
                _reloadRequestedFromUi = false;
                _justReloaded = true;   // debounce, so this doesn't retry every frame
                if (_hostReloadBlockedReason != blockReason)
                {
                    _hostReloadBlockedReason = blockReason;
                    Console.WriteLine("[host-system] reload blocked: " + blockReason);
                }
                return;
            }
            _hostReloadBlockedReason = null;

            if (GameReloader.LatestBuild != null)
            {
                _fadeProgram = GameReloader.LatestBuild;
            }

            _justReloaded = true;
            _reloadRequestedFromUi = false;

            Restart();
            return;
        }

        if (_justReloaded && !f1Down)
        {
            _fatal = null;
            _justReloaded = false;
        }


        GameSystem.currentFrameNumber++;
        var keyState = Keyboard.GetState();
        var mouseState = Mouse.GetState();

#if !BROWSER
        // when ImGui is capturing keyboard/mouse, feed blank state to the game's InputSystem
        var io = ImGui.GetIO();
        if (io.WantCaptureKeyboard)
            keyState = default;
        // over an ImGui window, the computer's pointer shows, so that the window can be used, and the program's own pointer
        // sprite does not. away from it, the pointer is what the program asked for.
        IsMouseVisible = io.WantCaptureMouse || GameSystem.pointerWanted;
        RenderSystem.pointerOverDebug = io.WantCaptureMouse;
        if (io.WantCaptureMouse)
        {
            // no buttons, but the mouse stays where it was, and so does its wheel. a blank state put the wheel at 0,
            // which the game read as the wheel turned all the way back from where it was (an undo, in the fish game,
            // where the wheel is undo and redo), and all the way forward again when ImGui let go of it.
            var held = InputSystem.mouseState;
            mouseState = new Microsoft.Xna.Framework.Input.MouseState(held.X, held.Y, held.ScrollWheelValue,
                Microsoft.Xna.Framework.Input.ButtonState.Released, Microsoft.Xna.Framework.Input.ButtonState.Released, Microsoft.Xna.Framework.Input.ButtonState.Released,
                Microsoft.Xna.Framework.Input.ButtonState.Released, Microsoft.Xna.Framework.Input.ButtonState.Released, held.HorizontalScrollWheelValue);
        }
#endif

        InputSystem.ApplyNewMouse(ref mouseState, ref keyState);

        // The first controller that is plugged in is the one the game hears. Unlike the keyboard, a
        // controller keeps reporting while the window is in the background, so that is blanked here.
        GamePadState padState = default;
        if (IsActive)
        {
            for (var playerIndex = PlayerIndex.One; playerIndex <= PlayerIndex.Four; playerIndex++)
            {
                var candidate = GamePad.GetState(playerIndex);
                if (!candidate.IsConnected) continue;
                padState = candidate;
                break;
            }
        }
        InputSystem.ApplyNewGamePad(ref padState);

        TweenSystem.currentTime = AudioInstanceSystem.currentTime = gameTime.TotalGameTime.TotalMilliseconds;
        TweenSystem.ProcessTweens();
        AudioInstanceSystem.HandleAudio();
#if WEB2
        // the sounds that were loaded and not decoded yet, a few milliseconds of them a frame. see THE DECODE QUEUE in AudioSystem.
        AudioSystem.DecodeSome(DecodeBudgetMs);
#endif
        TextureSystem.RefreshTextures();

        // RefreshEffects branches internally — the !BROWSER side runs
        // ContentWatcher.TryRefreshAsset against the file-system watcher;
        // the BROWSER side drains BrowserContentManager.ConsumeReloadedAssets
        // and re-Content.Load's any user effect whose source the playground
        // just re-pushed. Both need to fire every frame, so the call lives
        // outside the `#if !BROWSER` block. Previously it was wrapped on
        // browser too, which meant the reloaded-asset set never drained:
        // BrowserContentManager.UnregisterAsset had already disposed the
        // old Effect instance via reflection-eviction, but the RuntimeEffect
        // slot still pointed at that disposed reference — every subsequent
        // frame's SpriteBatch.End() threw ObjectDisposedException('effect').
        //
        // The `fadeFx` parameter is currently unused inside RefreshEffects,
        // and `_fadeEffect` itself is desktop-only (wrapped in
        // `#if !BROWSER`), so the browser call passes null — kept as a
        // parameter for now in case the desktop path needs it later.
#if !BROWSER
        RenderSystem.RefreshEffects(_fadeEffect);

        if (!_usingEmbeddedSpriteEffect && ContentWatcher.TryRefreshAsset(ref _customSpriteEffect))
        {
            _fadeEffect?.Dispose(); // get rid of old one?
            _fadeEffect = new FadeSpriteEffect(_customSpriteEffect.Asset);
            _spriteBatch.ResetEffect(_fadeEffect);
        }
#else
        RenderSystem.RefreshEffects(null);
#endif

        GameSystem.latestTime = gameTime;
#if !BROWSER
        DebugUISystem.renderer = _imguiRenderer;
#endif
        if (_runner.IsComplete)
        {
            // if we are testing, then mark the current test as complete. 
            if (currentTest != null)
            {
                FileLog.WriteLine("CURRENT TEST IS NOW OVER");
               
                currentTest.result.passed = true; // TODO;

                var assertionFailure = _runner.AssertionFailure;
                if (assertionFailure != null)
                {
                    currentTest.result.passed = false;

                    currentTest.result.failureInstructionIndex = assertionFailure.instructionIndex;
                    currentTest.result.failureSourceText = assertionFailure.sourceText;
                    currentTest.result.failureMessage = "Failed Assert: " + assertionFailure.sourceText;
                    var runtime = GameReloader.LatestRuntime;
                    if (assertionFailure.instructionIndex >= 0)
                    {
                        var map = new IndexCollection(_fadeProgram.DebugData.statementTokens);
                        if (map.TryFindClosestTokenBeforeIndex(assertionFailure.instructionIndex, out var token)
                            && runtime?.SourceMap != null)
                        {
                            var local = runtime.SourceMap.GetOriginalLocation(token.token);
                            currentTest.result.failureMessage += Environment.NewLine + "\t" +
                                                                 $"source location: {local.fileName} - {local.startLine}:{local.startChar}";
                        }
                    }
                    else if (assertionFailure.sourceLine >= 0 && runtime?.SourceMap != null)
                    {
                        // the compiled program reports the failing statement's line
                        var local = runtime.SourceMap.GetOriginalLocation(assertionFailure.sourceLine, 0);
                        currentTest.result.failureMessage += Environment.NewLine + "\t" +
                                                             $"source location: {local.fileName} - {local.startLine}:{local.startChar}";
                    }

                }
                
                currentTest.source.SetResult();
                currentTest = null;
                return; // loop around
            }
            else
            {
                Quit();
            }
        }

        
        { // handle debug ui drawing...
            // GraphicsDevice.SetRenderTarget(RenderSystem.dbgBuffer);
            // GraphicsDevice.Clear(Color.Transparent);

            // Browser uses the same queue+state surface as desktop — only
            // Render() (ImGui rendering) is desktop-only. See
            // DebugUISystem.Browser.cs; EndDebug there serializes the queue
            // and posts to the parent Playground for Tweakpane rendering.
            DebugUISystem.StartDebug();
        }
        
        if (_fatal == null)
        {


            // Fixed-rate host work runs BEFORE the Fade program's frame, so anything
            // it publishes is visible to commands the program calls this same frame.
            HostSystemRegistry.BeforeVmTick(gameTime);

            if (_perfLog)
            {
                _perfVmStart = System.Diagnostics.Stopwatch.GetTimestamp();
                PerfSections.enabled = true;
                PerfSections.BeginFrame();
            }
            try
            {
                // Both desktop and browser route through DebugSession now.
                // _options.debug is true unless in test mode. Browser pulls
                // the JS-bridged debug surface in Pages/Index.razor.cs;
                // desktop has its DAP socket. The StartDebugging path
                // handles breakpoints, pause, step, and ticking when no
                // debug state is active (just keeps ticking).
                if (RunningCompiled)
                {
                    // the compiled program runs until it suspends (`sync`) or ends
                    _runner.Run();
                    _runnerStarted = true;
                }
                else if (_options.debug)
                {
                    _debugSession._vm.isSuspendRequested = false;
                    while (!_debugSession._vm.isSuspendRequested && _vm.instructionIndex < _vm.program.Length)
                    {
#if BROWSER
                        // Budgeted call so the outer while inside StartDebugging
                        // *always* returns within ~1000 spins, even while it's
                        // spin-waiting on a paused state. Without a budget,
                        // StartDebugging spins forever calling ReadMessage —
                        // and on WASM's single thread, JS can't deliver the
                        // REQUEST_PLAY/STEP message that would resume it.
                        _debugSession.StartDebugging(1000);
                        // When the session is paused (hit breakpoint, manual
                        // pause, step landed), break so the rAF tick returns
                        // to JS — the next frame's TickDotNet will re-enter
                        // and pick up any inbound debug messages. Desktop
                        // doesn't need this because StartDebugging sits on
                        // a thread that receives socket data concurrently.
                        if (_debugSession.IsPaused) break;
#else
                        _debugSession.StartDebugging();
#endif
                    }
                }
                else
                {
#if BROWSER
                    // Cooperative-pump integration: prompt$ and wait ms
                    // route through FadeBasic.Sdk.CooperativePump
                    // (wired by WebRuntime.MonoGame's Index page). Skip
                    // the per-frame VM tick while the pump is waiting
                    // on a host reply or a wait-ms deadline. The canvas
                    // keeps rendering the last frame either way.
                    if (FadeBasic.Sdk.CooperativePump.IsBusyWaiting())
                    {
                        // Skip this frame's VM tick — but do not return,
                        // so transform/render systems below still run.
                    }
                    else
#endif
                    {
                        _vm.isSuspendRequested = false;
                        while (!_vm.isSuspendRequested && _vm.instructionIndex < _vm.program.Length)
                        {
                            _vm.Execute2();
                        }
                    }
                }

                // += : MonoGame can run several updates before it draws, and the frame is all of them.
                if (_perfLog) _perfFrameVm += PerfMs(_perfVmStart, System.Diagnostics.Stopwatch.GetTimestamp());

                // and host work that drains or follows what the program just did this frame
                HostSystemRegistry.AfterVmTick(gameTime);

                // Frame safepoint — runs after EITHER the debug or non-debug tick.
                // Module reload swaps bytecode under the VM, so it only applies when the VM runs.
                // (The fish game runs with _options.debug = true, so the module
                // reload MUST live outside the non-debug branch.) Arm/classify a
                // newer build; F2 applies the state-preserving reload live.
                {
                    var f2Now = Keyboard.GetState().IsKeyDown(Keys.F2);
                    var reloadCommitted = false;
                    // A parent-armed web reload (Playground) is driven EVERY frame
                    // via TryCommitPending — it re-classifies + applies as soon as
                    // the VM leaves the edited statement (drains like the web path),
                    // instead of relying on SyncPoint's one-shot arm-time verdict.
                    if (RunningCompiled)
                    {
                    }
                    else if (_webReloadAutoAccept && _pendingWebReload != null)
                    {
                        if (_moduleReloader.TryCommitPending())
                        {
                            // Committed live — realign the "current program" AND
                            // GameReloader's latest-build pointers to the reloaded
                            // build. Without syncing GameReloader, IsNewBuildAvailable()
                            // stays true (LatestBuild != _fadeProgram) → a spurious RED
                            // "press F1 to restart" border, and the F2 fallback branch
                            // below would re-arm the pre-reload build.
                            _fadeProgram = _pendingWebReload;
                            GameReloader.SetBuild(_pendingWebReload);
                            _pendingWebReload = null;
                            _webReloadAutoAccept = false;
                            reloadCommitted = true;
                        }
                        else if (!_moduleReloader.HasPendingReload)
                        {
                            // Resolved without a commit (no-op diff / dropped) —
                            // stop retrying every frame.
                            _pendingWebReload = null;
                            _webReloadAutoAccept = false;
                        }
                    }
                    // F2 file-watcher path (desktop / standalone). The accept
                    // keypress is gated on host systems: a module reload still
                    // swaps the running program, which is exactly what a live
                    // lockstep session cannot survive. SyncPoint is still called so
                    // classification (blue/red bar) keeps working while blocked.
                    else if (_moduleReloader.SyncPoint(
                                 GameReloader.LatestRuntime,
                                 f2Now && !_f2WasDown && HostSystemRegistry.CanReload(
                                     Fade.MonoGame.Contracts.ReloadKind.ModuleReload, out _))
                             && GameReloader.LatestBuild != null)
                    {
                        _fadeProgram = GameReloader.LatestBuild;
                        reloadCommitted = true;
                    }
                    _f2WasDown = f2Now;

                    // Keep an attached debugger alive across the reload: rebind it
                    // to the new program on the SAME (reloaded-in-place) VM, so
                    // state is preserved and breakpoints re-verify — the exact
                    // Restart handshake F1 uses (see ResetFade), minus the VM
                    // rebuild. REV_REQUEST_RESTART drives the client to re-send
                    // breakpoints; MarkConnected clears the re-HELLO gate in-browser.
                    if (reloadCommitted && _options.debug && _debugSession != null)
                    {
                        var newDbg = _moduleReloader.CurrentDebugData ?? _fadeProgram.DebugData;
#if BROWSER
                        // Browser (Playground): rebind AND preserve the paused state
                        // so an accepted reload doesn't resume a paused program.
                        ((BrowserDebugSession)_debugSession).RestartPreservingPause(_vm, newDbg, _fadeProgram.CommandCollection);
#else
                        // Desktop: F2 reload is used while running; plain Restart
                        // (resets to running) is fine. Pause-preservation on desktop
                        // would need RestartAfterReload from a newer Lang.Core.
                        _debugSession.Restart(_vm, newDbg, _fadeProgram.CommandCollection);
#endif
                        Console.WriteLine("[module-reload] debug session rebound (attached, breakpoints re-verifying)");
                    }
                }
            }
            catch (FadeBasic.Compiled.CompiledFadeRuntimeException ex)
            {
                // the compiled program knows the failing statement's line, not an instruction
                var runtime = GameReloader.LatestRuntime;
                if (ex.SourceLine >= 0 && runtime?.SourceMap != null)
                {
                    var local = runtime.SourceMap.GetOriginalLocation(ex.SourceLine, 0);
                    Console.Error.WriteLine($"source location: {local.fileName} - {local.startLine + 1}");
                }
                else
                {
                    Console.Error.WriteLine($"source line (concatenated program): {ex.SourceLine + 1}");
                }
                Console.Error.WriteLine(ex.Message);
                _fatal = ex;
                if (currentTest != null)
                {
                    var where = ex.SourceLine >= 0 && runtime?.SourceMap != null
                        ? runtime.SourceMap.GetOriginalLocation(ex.SourceLine, 0)
                        : default;
                    FailCurrentTest($"runtime error: {ex.Message}" +
                                    (where.fileName != null ? $" at {where.fileName}:{where.startLine + 1}" : ""));
                }
            }
            catch (VirtualRuntimeException ex)
            {
                string failedAt = null;
                var map = new IndexCollection(_fadeProgram.DebugData.statementTokens);
                if (map.TryFindClosestTokenBeforeIndex(ex.Error.insIndex, out var token))
                {
                    if (GameReloader.LatestRuntime != null)
                    {
                        var local = GameReloader.LatestRuntime.SourceMap.GetOriginalLocation(token.token);
                        failedAt = $"{local.fileName}:{local.startLine + 1}";
                        Console.Error.WriteLine(
                            $"source location: {local.fileName} - {local.startLine+1}:{local.startChar}");
                    }
                    else
                    {
                        Console.Error.WriteLine($"need to reload with source for exact area. raw={token.token.raw}");
                    }
                }
                else
                {
                    Console.Error.WriteLine("Unknown source location");
                }
                Console.Error.WriteLine(ex.Message);
                _fatal = ex;
                if (currentTest != null)
                {
                    FailCurrentTest($"runtime error: {ex.Message}" + (failedAt != null ? $" at {failedAt}" : ""));
                }
            }
        }


        DebugUISystem.EndDebug();
        TransformSystem.CalculateTransforms();

        
        base.Update(gameTime);
    }

    protected override void Draw(GameTime gameTime)
    {
        gameTime = RecordSystem.Clock(gameTime, advance: false);
        // the program hasn't started yet; so don't draw anything...
        if (RunningCompiled ? !_runnerStarted : _vm.instructionIndex <= 4) return;
        if (_perfLog) _perfDrawStart = System.Diagnostics.Stopwatch.GetTimestamp();

        // the final image will be stored in the mainBuffer...
        // RenderSystem.RenderAllStages(_spriteBatch);
        RenderSystem.RenderAll2(_spriteBatch);

        var screenEffect = RenderSystem.screenEffectIndex > -1
            ? RenderSystem.effects[RenderSystem.screenEffectIndex].effect
            : null;

        // The picture that goes to the window, and how much it is stretched to get there. With
        // `set screen effect scale`, the effect is run here, on a buffer of its own that is a
        // few times the size of the picture, and what goes to the window below is that buffer
        // with no effect. Otherwise the effect runs on the way to the window, once per pixel of it.
        // mainBufferScale is per pixel of the game, and the buffer has renderScale of those per pixel
        Texture2D screenSource = RenderSystem.mainBuffer;
        var screenSourceScale = RenderSystem.mainBufferScale / RenderSystem.renderScale;
        var screenSampler = SamplerState.PointClamp;
        var screenBuffer = screenEffect != null ? RenderSystem.GetScreenBuffer() : null;
        if (screenBuffer != null)
        {
            GraphicsDevice.SetRenderTarget(screenBuffer);
            _spriteBatch.Begin(
                sortMode: SpriteSortMode.Immediate,
                blendState: BlendState.Opaque,
                samplerState: SamplerState.PointClamp,
                effect: screenEffect
                );
            _spriteBatch.Draw(RenderSystem.mainBuffer, Vector2.Zero, null, Color.White, 0f, Vector2.Zero, RenderSystem.screenEffectScale / (float)RenderSystem.renderScale, SpriteEffects.None, 0);
            _spriteBatch.End();

            screenSource = screenBuffer;
            screenSourceScale = RenderSystem.mainBufferScale / RenderSystem.screenEffectScale;
            screenEffect = null;

            // A stretch by a whole number keeps its hard pixels. Any other would make some
            // pixels wider than their neighbours, so it is smoothed.
            if (Math.Abs(screenSourceScale - MathF.Round(screenSourceScale)) > 0.001f) screenSampler = SamplerState.LinearClamp;
        }

        // `set screen sampling` has the last word on how that stretch is sampled
        switch (RenderSystem.screenSampling)
        {
            case RenderSystem.SCREEN_SAMPLING_POINT: screenSampler = SamplerState.PointClamp; break;
            case RenderSystem.SCREEN_SAMPLING_LINEAR: screenSampler = SamplerState.LinearClamp; break;
            // shrunk to fit, hard pixels would drop whole rows and columns of the picture
            case RenderSystem.SCREEN_SAMPLING_AUTO: screenSampler = screenSourceScale < 0.999f ? SamplerState.LinearClamp : SamplerState.PointClamp; break;
        }

        // the same picture, at the recording's own size, before anything that is only for the window
        RecordSystem.Capture(GraphicsDevice, _spriteBatch, screenSource, screenEffect);

        GraphicsDevice.SetRenderTarget(null);
        GraphicsDevice.Clear(Color.Black);

        // The picture is fitted to the window as it really is, every frame. The resize event is
        // the usual way to hear of a new size, but a backend can raise it late, at another size,
        // or not at all (the Vulkan one is not built on the SDL that raises it on OpenGL), and a
        // stale fit leaves the picture stretched or off centre, and the mouse off with it. The
        // viewport here is the back buffer's, so it is the size that is drawn into.
        var windowView = GraphicsDevice.Viewport;
#if !BROWSER
        LiveResize.EnsureWindowHook();
#endif
        if (!_graphics.IsFullScreen && windowView.Width > 0 && windowView.Height > 0 &&
            (windowView.Width != _graphics.PreferredBackBufferWidth ||
             windowView.Height != _graphics.PreferredBackBufferHeight))
        {
            Console.WriteLine($"[fade] the window is {windowView.Width}x{windowView.Height}, not the {_graphics.PreferredBackBufferWidth}x{_graphics.PreferredBackBufferHeight} it was fitted to: fitting again");
            FitImageToWindow(windowView.Width, windowView.Height);
        }

        // screenShakeOffsetTarget.X = (Random.Shared.NextSingle()-.5f) * screenShakeMag;
        // screenShakeOffsetTarget.Y = (Random.Shared.NextSingle()-.5f) * screenShakeMag;
        // var screenDelta = screenShakeOffsetTarget - screenShakeOffset;
        // screenShakeOffset += screenDelta * screenShakeElastic;
        // var mat2 = Matrix.Identity * Matrix.CreateTranslation(new Vector3(screenShakeOffset.X, screenShakeOffset.Y, 0));
        //
        _spriteBatch.Begin(
            sortMode: SpriteSortMode.Immediate,
            blendState: BlendState.Opaque,
            samplerState: screenSampler,
            transformMatrix: RenderSystem.shakeMat,
            effect: screenEffect
            );

        _spriteBatch.Draw(screenSource, RenderSystem.mainBufferPosition, null, Color.White, 0f, Vector2.Zero, screenSourceScale, SpriteEffects.None, 0);
        _spriteBatch.End();

        // Gizmos draw in world-space (mainBuffer pixels) but to the
        // back-buffer after the screen-effect composite, so debug overlays
        // aren't part of the post-process and always render on top.
        GizmoSystem.Render(_spriteBatch, RenderSystem.mainBufferPosition, RenderSystem.mainBufferScale);

        _spriteBatch.Begin(blendState: BlendState.NonPremultiplied);
#if !BROWSER
        // Renders the debug UI and, inside the same ImGui frame, any host-supplied
        // system overlays. See DebugUISystem.Render.
        DebugUISystem.Render();
#endif
#if !BROWSER
        // Blue border = a state-preserving module reload is ready (press F2).
        // Red border  = a new build is available but can't apply live (rude edit
        //               / not source-carrying) — press F1 for a full restart.
        // Desktop/standalone only: these are F1/F2 key affordances. In the
        // browser (Playground) reload is driven by the editor's Reload button —
        // the border would just be meaningless chrome around the canvas.
        Color? borderColor =
            _moduleReloader.IsModuleReloadReady ? Color.Blue :
            IsNewBuildAvailable() ? Color.Red :
            (Color?)null;
        if (borderColor.HasValue)
        {
            var c = borderColor.Value;
            _spriteBatch.Draw(_pixel, new Rectangle(0, 0, GraphicsDevice.Viewport.Width, 20), c);
            _spriteBatch.Draw(_pixel, new Rectangle(0, 20, 20, GraphicsDevice.Viewport.Height - 40), c);
            _spriteBatch.Draw(_pixel, new Rectangle(GraphicsDevice.Viewport.Width - 20, 20, 20, GraphicsDevice.Viewport.Height - 40), c);
            _spriteBatch.Draw(_pixel, new Rectangle(0, GraphicsDevice.Viewport.Height - 20, GraphicsDevice.Viewport.Width, 20), c);
        }
#endif

        _spriteBatch.End();
        base.Draw(gameTime);
        PerfKnobs.BusyWait(PerfKnobs.drawDelayMs);
        PerfKnobs.CountDraw();
        if (_perfLog) PerfEndFrame();
    }

    public void Quit()
    {
        FileLog.WriteLine("TRYING TO QUIT");
#if !BROWSER
        Exit();
#endif
        // Browser: there's no window to close. The JS rAF loop owns the
        // game lifecycle — leaving the VM idle is enough; the next
        // LoadProgram call will swap in new bytecode.
    }

}
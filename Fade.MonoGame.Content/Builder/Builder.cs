using Fade.MonoGame.Content;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content.Pipeline;
using Microsoft.Xna.Framework.Content.Pipeline.Audio;
using Microsoft.Xna.Framework.Content.Pipeline.Processors;
using MonoGame.Framework.Content.Pipeline.Builder;

public static class FadeContentSystem
{
    // ── Platform-aware build (used by CLI and export pipeline) ───────────────

    // Maps a $(FadeMonoGamePlatform) value onto the MonoGame pipeline target.
    //
    //   Desktop / Web → DesktopGL: GLSL via MGFXC (needs Wine off Windows), SM 3.0.
    //                   Web then patches the XNBs in place for KNI (below).
    //   DesktopVK     → DesktopVK: SPIR-V via DXC (native binaries, no Wine), SM 6.0.
    //
    // Web rides the DesktopGL pipeline deliberately — KNI is a WebGL runtime and
    // has no idea what SPIR-V is.
    //
    //   Web2          → WebGL2: MonoGame's own browser platform (3.8.7). Named through
    //                   Enum.Parse because TargetPlatform.WebGL2 is only in the 3.8.7 pipeline,
    //                   which only the Web2 build of this tool is compiled against (see
    //                   Directory.Build.props); the desktop builds of it are on 3.8.6 and must
    //                   still compile. Asking the 3.8.6 one for Web2 fails here, loudly.
    public static TargetPlatform TargetFor(string platform)
    {
        if (string.Equals(platform, "DesktopVK", StringComparison.OrdinalIgnoreCase))
            return TargetPlatform.DesktopVK;
        if (string.Equals(platform, "Web2", StringComparison.OrdinalIgnoreCase))
        {
            if (Enum.TryParse<TargetPlatform>("WebGL2", out var webGl2)) return webGl2;
            throw new InvalidOperationException(
                "This build of the content tool has no WebGL2 target: it was compiled against a MonoGame "
                + "pipeline older than 3.8.7. Build it with -p:FadeMonoGamePlatform=Web2.");
        }
        return TargetPlatform.DesktopGL;
    }

    // Builds all assets in assetsFolder for the given platform. When
    // platform="Web", the DesktopGL output is post-processed in place for KNI
    // BlazorGL (sound loopLength + MGFX v11→v10).
    public static void Build(string assetsFolder, string platform, string outputDir = "",
                             string intermediateDir = "", IContentRules? rules = null)
    {
        // Callers today hand this a per-backend output directory, so this is belt and
        // braces — but pointing two platforms at one directory is exactly the mistake
        // that produced silently-wrong shaders on the live-reload path below, and the
        // platform STRING is what is stamped here because Desktop and Web share a
        // TargetPlatform while producing different bytes (Web is patched for KNI).
        DiscardContentBuiltForAnotherTarget(
            string.IsNullOrEmpty(outputDir) ? AppContext.BaseDirectory : outputDir, platform);

        // ── XNB COMPRESSION: WIRED, MEASURED, AND DELIBERATELY OFF ──────────────────────────
        //
        // ContentBuilderParams.CompressContent turns on the XNB format's own lossless, file-level
        // compression (LZ4, header bit 0x40). It is NOT the `texture compression` macro, which
        // picks a DXT/BC pixel format and is lossy.
        //
        // The prize is real: content here is mostly sprite atlases, and even a trimmed atlas is
        // largely transparent. Measured on a 160-frame character sheet, 70 MB of raw RGBA went to
        // 2 MB with zlib, and the built Content/ folder went 76 MB -> 2.1 MB with this flag on.
        // It buys nothing in VRAM -- textures are decompressed on the way to the GPU either way.
        //
        // IT DOES NOT LOAD. With CompressContent = true the files are written correctly
        // (flags = 0x41, i.e. LZ4 | HiDef) and MonoGame.Framework does carry a decoder
        // (Lz4DecoderStream and ContentCompressedLz4 are both present in the assembly), but the
        // game then dies at the first Draw:
        //
        //     System.NullReferenceException
        //       at RenderSystem.RenderAll2  -> TextureSystem.GetSourceRect
        //
        // which is a NULL texture: the asset silently failed to load. Verified by isolation --
        // identical build with the flag off passes the packaged smoke test, with it on it aborts.
        // Nothing is logged on the failing path, which is why it presents as a rendering crash
        // rather than a content error.
        //
        // So this stays FALSE until someone works out whether the reader is broken on
        // MonoGame.Framework.Native or the writer emits a stream it will not take. Left wired
        // rather than deleted so the next person does not rediscover the same dead end.
        //
        // If it is ever enabled: NOT FOR WEB. PatchXnbsForKni below rewrites the MGFX version
        // byte in place and TryReadXnbObjectStart bails on a compressed file
        // (`if ((bytes[5] & 0xC0) != 0) return false`), so compressing the Web output would make
        // every patch a silent no-op and ship v11 MGFX that KNI rejects -- green build, broken
        // browser. Hence the `&& !web` below rather than a bare toggle.
        const bool EnableXnbCompression = false;
        var web = string.Equals(platform, "Web", StringComparison.OrdinalIgnoreCase);

        var contentBuilderParams = new ContentBuilderParams
        {
            Mode             = ContentBuilderMode.Builder,
            WorkingDirectory = AppContext.BaseDirectory,
            OutputDirectory  = outputDir,
            SourceDirectory  = assetsFolder,
            Platform         = TargetFor(platform),
            CompressContent  = EnableXnbCompression && !web,
        };

        var builder = new FadeContentBuilder(Array.Empty<ContentEntry>(), -1, rules);
        builder.Run(contentBuilderParams);

        if (web)
            PatchXnbsForKni(string.IsNullOrEmpty(outputDir) ? AppContext.BaseDirectory : outputDir);
    }

    // ── Debug live-reload build (used by Game project in Debug/Desktop) ──────
    //
    // This path runs in-process behind IContentBuilder and gets no platform
    // argument, so it asks the MonoGame assembly ACTUALLY LOADED in this process
    // which backend it is. That is the one source that cannot be wrong: whatever
    // shaders this compiles are handed straight to that device.
    //
    // It used to be an MSBuild define instead, which meant the answer depended on
    // $(FadeMonoGamePlatform) reaching THIS project — and it does not reliably.
    // Forwarding it as AdditionalProperties on the ProjectReference builds fine but
    // breaks `dotnet publish -r <rid>`: NuGet's restore walks a different graph and
    // never generates project.assets.json for that property set (NETSDK1004/1047).
    // Leaving it off instead made an IDE build compile OpenGL shaders for a Vulkan
    // runtime. Detection sidesteps the whole propagation question.
    //
    // The tell is embedded effect resources: DesktopGL carries the stock effects as
    // *.ogl.mgfxo, while Native compiles them into its native runtime library and
    // embeds nothing. (Desktop only — KNI/Browser never reaches this code.)
    public static readonly TargetPlatform LiveReloadTarget = DetectRuntimeTarget();

    static TargetPlatform DetectRuntimeTarget()
    {
        try
        {
            var monoGame = typeof(Microsoft.Xna.Framework.Graphics.GraphicsDevice).Assembly;
            var isOpenGl = monoGame.GetManifestResourceNames()
                                   .Any(n => n.EndsWith(".ogl.mgfxo", StringComparison.OrdinalIgnoreCase));
            return isOpenGl ? TargetPlatform.DesktopGL : TargetPlatform.DesktopVK;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[fadecontent] could not identify the MonoGame backend " +
                                    $"({ex.Message}); assuming DesktopGL");
            return TargetPlatform.DesktopGL;
        }
    }

    public static void Build(string assetsFolder, ContentEntry[] entries, int entriesCount)
    {
        Build(assetsFolder, entries, entriesCount, null, null);
    }

    public static void Build(string assetsFolder, ContentEntry[] entries, int entriesCount,
                             List<string>? onlyPaths, IContentRules? rules = null)
    {
        DiscardContentBuiltForAnotherTarget(AppContext.BaseDirectory, LiveReloadTarget.ToString());

        // Deliberately UNCOMPRESSED on this path. It runs in-process at startup on every Debug
        // run and rebuilds whatever changed, so compression would be paid on every iteration to
        // shrink files that never ship. Release, which is what ships, compresses above.
        var contentBuilderParams = new ContentBuilderParams
        {
            Mode             = ContentBuilderMode.Builder,
            WorkingDirectory = AppContext.BaseDirectory,
            OutputDirectory  = "",
            SourceDirectory  = assetsFolder,
            Platform         = LiveReloadTarget,
            CompressContent  = false,
        };

        var builder = new FadeContentBuilder(entries, entriesCount, rules);
        builder.Run(contentBuilderParams);
    }

    // The name of the target the XNBs beside the executable were built for.
    const string TargetStampFile = ".fade-content-target";

    /// <summary>
    /// Throws away content compiled for a different graphics backend.
    ///
    /// This build writes its XNBs — and keeps its incremental state — next to the
    /// executable, in bin/, which is deliberately SHARED between backends so the
    /// packaging and peer scripts keep one path. The pipeline decides what to
    /// rebuild from source-vs-output timestamps, and switching backend changes
    /// neither: it reports every asset as up to date and leaves the previous
    /// backend's shaders sitting there.
    ///
    /// What that looks like is not an error. The effect fails to load, `load effect`
    /// logs and continues, and the g-buffer pass falls back to the default sprite
    /// shader — which under OpenGL writes one colour to EVERY attached target, so
    /// the normal, height and world buffers all come back holding the albedo and the
    /// scene simply renders unlit. Release never hit it because its content output
    /// and intermediate both live under the per-backend obj/.
    ///
    /// So the stamp is the only thing that can tell these apart, and a mismatch has
    /// to invalidate the whole Content tree rather than just the shaders: the
    /// pipeline's own up-to-date records live in there too.
    /// </summary>
    static void DiscardContentBuiltForAnotherTarget(string outputRoot, string want)
    {
        var stampPath = Path.Combine(outputRoot, TargetStampFile);

        string? have = null;
        try { if (File.Exists(stampPath)) have = File.ReadAllText(stampPath).Trim(); }
        catch { /* unreadable stamp is treated as a mismatch below */ }

        if (have == want) return;

        var contentDir = Path.Combine(outputRoot, "Content");
        if (have != null && Directory.Exists(contentDir))
            Console.WriteLine($"[fadecontent] content in {contentDir} was built for {have}, " +
                              $"rebuilding for {want}");

        try
        {
            if (Directory.Exists(contentDir)) Directory.Delete(contentDir, recursive: true);
            File.WriteAllText(stampPath, want);
        }
        catch (Exception ex)
        {
            // Better to rebuild noisily every launch than to load the wrong bytes.
            Console.Error.WriteLine($"[fadecontent] could not reset content for {want}: {ex.Message}");
        }
    }

    // ── KNI XNB patchers ──────────────────────────────────────────────────────
    //
    // We build XNBs with MonoGame's DesktopGL pipeline and adapt the output for
    // KNI's BlazorGL runtime in place. Two fixes are needed:
    //   • SoundEffect — KNI misreads loopLength (too small); rewrite it to the
    //     true frame count (dataSize / bytesPerFrame).
    //   • Effect (.fx) — desktop MGCB emits MGFX version 11; KNI 4.2.9001 caps at
    //     v10 and throws on anything higher. The v10→v11 bump only added two
    //     per-shader strings (SourceFile, Entrypoint), so splicing those out and
    //     stamping the version byte to 10 yields a valid v10 blob.
    // Both patchers are idempotent and skip anything they don't recognize.

    private const byte MgfxVersionKni = 10;

    public static void PatchXnbsForKni(string outputDir)
    {
        if (!Directory.Exists(outputDir)) return;
        // The content builder writes XNBs into a "Content/" subfolder under
        // outputDir (MonoGame convention), so scan recursively — a top-level
        // scan silently patches nothing and ships v11 MGFX that KNI rejects.
        foreach (var path in Directory.GetFiles(outputDir, "*.xnb", SearchOption.AllDirectories))
        {
            var original = File.ReadAllBytes(path);
            var patched  = PatchXnbForKni(original);
            if (!ReferenceEquals(patched, original))
                File.WriteAllBytes(path, patched);
        }
    }

    public static byte[] PatchXnbForKni(byte[] bytes)
    {
        if (!TryReadXnbObjectStart(bytes, out var rootReader, out var objectDataOffset))
            return bytes;
        if (rootReader.Contains("SoundEffectReader"))
            return PatchSoundEffectXnb(bytes, objectDataOffset);
        if (rootReader.Contains("EffectReader"))
            return PatchEffectMgfxVersion(bytes, objectDataOffset);
        return bytes;
    }

    // Parses the XNB header + type-reader manifest, returning the root reader
    // name and the byte offset where the primary object's data begins.
    internal static bool TryReadXnbObjectStart(byte[] bytes, out string rootReader, out int objectDataOffset)
    {
        rootReader = "";
        objectDataOffset = -1;
        if (bytes.Length < 10) return false;
        if (bytes[0] != 'X' || bytes[1] != 'N' || bytes[2] != 'B') return false;
        if ((bytes[5] & 0xC0) != 0) return false; // compressed — skip

        try
        {
            using var ms = new MemoryStream(bytes, writable: false);
            using var br = new BinaryReader(ms, System.Text.Encoding.UTF8, leaveOpen: true);
            ms.Seek(10, SeekOrigin.Begin);  // past the fixed XNB header

            int readerCount = Read7BitInt(br);
            if (readerCount <= 0) return false;
            rootReader = Read7BitString(br);
            br.ReadInt32();                 // root reader version
            for (int i = 1; i < readerCount; i++) { Read7BitString(br); br.ReadInt32(); }
            Read7BitInt(br);                // sharedResourceCount
            Read7BitInt(br);                // rootObjectTypeId
            objectDataOffset = (int)ms.Position;
            return true;
        }
        catch { return false; }
    }

    private static byte[] PatchSoundEffectXnb(byte[] bytes, int objectDataOffset)
    {
        try
        {
            using var ms = new MemoryStream(bytes, writable: false);
            using var br = new BinaryReader(ms, System.Text.Encoding.UTF8, leaveOpen: true);
            ms.Seek(objectDataOffset, SeekOrigin.Begin);

            // WAVE format header (WAVEFORMATEX layout)
            int headerSize = br.ReadInt32();
            if (headerSize < 16) return bytes;
            br.ReadUInt16();                          // wFormatTag       (offset 0)
            short channels      = br.ReadInt16();     // nChannels        (offset 2)
            br.ReadUInt32();                          // nSamplesPerSec   (offset 4)
            br.ReadUInt32();                          // nAvgBytesPerSec  (offset 8)
            br.ReadInt16();                           // nBlockAlign      (offset 12)
            short bitsPerSample = br.ReadInt16();     // wBitsPerSample   (offset 14)
            if (headerSize > 16) ms.Seek(headerSize - 16, SeekOrigin.Current);

            int dataSize = br.ReadInt32();
            ms.Seek(dataSize, SeekOrigin.Current);    // skip audio data
            ms.Seek(4, SeekOrigin.Current);            // loopStart

            long loopLengthPos = ms.Position;
            int  loopLength    = br.ReadInt32();

            int bytesPerFrame = (bitsPerSample / 8) * channels;
            if (bytesPerFrame <= 0) return bytes;
            int totalFrames = dataSize / bytesPerFrame;
            if (loopLength >= totalFrames) return bytes;  // already correct

            var patched = (byte[])bytes.Clone();
            WriteInt32LE(patched, (int)loopLengthPos, totalFrames);
            return patched;
        }
        catch { return bytes; }
    }

    // Splices the v11-only (SourceFile, Entrypoint) strings out of every shader
    // record and stamps the MGFX version byte to 10. Ported from the Playground's
    // patchEffectMgfxVersionForKni (src/xnb/xnb-previews.ts).
    private static byte[] PatchEffectMgfxVersion(byte[] bytes, int od)
    {
        // objectData: int32 dataSize | 'MGFX' | byte version | byte profile |
        //             int32 effectKey | MGFX body…
        if (bytes.Length < od + 14) return bytes;
        if (bytes[od + 4] != (byte)'M' || bytes[od + 5] != (byte)'G' ||
            bytes[od + 6] != (byte)'F' || bytes[od + 7] != (byte)'X') return bytes;
        byte version = bytes[od + 8];
        if (version == MgfxVersionKni) return bytes;   // already v10
        if (version != 11) return bytes;               // only v11 → v10 implemented

        var removeRanges = new List<(int start, int end)>(); // objectData-relative
        try
        {
            using var ms = new MemoryStream(bytes, writable: false);
            using var br = new BinaryReader(ms, System.Text.Encoding.UTF8, leaveOpen: true);
            ms.Seek(od + 14, SeekOrigin.Begin);        // MGFX body

            int cbufferCount = br.ReadInt32();
            for (int c = 0; c < cbufferCount; c++)
            {
                Read7BitString(br);                    // name
                br.ReadUInt16();                       // sizeInBytes (int16)
                int paramCount = br.ReadInt32();
                for (int p = 0; p < paramCount; p++) { br.ReadInt32(); br.ReadUInt16(); }
            }

            int shaderCount = br.ReadInt32();
            for (int s = 0; s < shaderCount; s++)
            {
                br.ReadByte();                         // isVertexShader
                int removeStart = (int)(ms.Position - od);
                Read7BitString(br);                    // SourceFile (v11)
                Read7BitString(br);                    // Entrypoint (v11)
                removeRanges.Add((removeStart, (int)(ms.Position - od)));

                int shaderLength = br.ReadInt32();
                ms.Seek(shaderLength, SeekOrigin.Current);  // bytecode

                int samplerCount = br.ReadByte();
                for (int i = 0; i < samplerCount; i++)
                {
                    br.ReadByte(); br.ReadByte(); br.ReadByte();
                    if (br.ReadByte() != 0) ms.Seek(20, SeekOrigin.Current); // sampler state
                    Read7BitString(br);                // name
                    br.ReadByte();                     // parameter index
                }

                int cbufRefCount = br.ReadByte();
                ms.Seek(cbufRefCount, SeekOrigin.Current);

                int attrCount = br.ReadByte();
                for (int i = 0; i < attrCount; i++)
                {
                    Read7BitString(br);                // name
                    br.ReadByte();                     // usage
                    br.ReadByte();                     // index
                    br.ReadUInt16();                   // location (int16)
                }
            }
        }
        catch { return bytes; }

        int totalRemoved = 0;
        foreach (var (a, b) in removeRanges) totalRemoved += b - a;

        var outBuf = new byte[bytes.Length - totalRemoved];
        int inOff = 0, outOff = 0;
        foreach (var (relStart, relEnd) in removeRanges)
        {
            int absStart = od + relStart, absEnd = od + relEnd;
            int span = absStart - inOff;
            Array.Copy(bytes, inOff, outBuf, outOff, span);
            outOff += span;
            inOff = absEnd;
        }
        Array.Copy(bytes, inOff, outBuf, outOff, bytes.Length - inOff);

        outBuf[od + 8] = MgfxVersionKni;                                  // version byte
        WriteInt32LE(outBuf, od, ReadInt32LE(bytes, od) - totalRemoved);  // EffectReader dataSize
        WriteInt32LE(outBuf, 6,  ReadInt32LE(bytes, 6)  - totalRemoved);  // XNB header fileSize
        return outBuf;
    }

    private static int Read7BitInt(BinaryReader br)
    {
        int value = 0, shift = 0;
        for (int i = 0; i < 5; i++)
        {
            byte b = br.ReadByte();
            value |= (b & 0x7F) << shift;
            if ((b & 0x80) == 0) return value;
            shift += 7;
        }
        throw new InvalidDataException("Malformed 7-bit encoded int in XNB");
    }

    private static string Read7BitString(BinaryReader br)
    {
        int len = Read7BitInt(br);
        return System.Text.Encoding.UTF8.GetString(br.ReadBytes(len));
    }

    private static void WriteInt32LE(byte[] buf, int offset, int value)
    {
        buf[offset]     = (byte) value;
        buf[offset + 1] = (byte)(value >>  8);
        buf[offset + 2] = (byte)(value >> 16);
        buf[offset + 3] = (byte)(value >> 24);
    }

    private static int ReadInt32LE(byte[] buf, int offset)
        => buf[offset] | (buf[offset + 1] << 8) | (buf[offset + 2] << 16) | (buf[offset + 3] << 24);
}

public class FadeContentBuilder : ContentBuilder
{
    private readonly int            _entryCount;
    private readonly ContentEntry[] _entries;
    private readonly IContentRules? _rules;

    public FadeContentBuilder(ContentEntry[] entries, int entryCount, IContentRules? rules = null)
    {
        _entries    = entries;
        _entryCount = entryCount;
        _rules      = rules;
    }

    public override IContentCollection GetContentCollection()
    {
        var contentCollection = new ContentCollection();

        contentCollection.Include<WildcardRule>("*");
        contentCollection.Include<WildcardRule>("*.mp3", contentProcessor: new SoundEffectProcessor());
        // Fonts draw the accented letters their font file lacks (Polish ą ć ę...). See ComposedGlyphFontProcessor.
        contentCollection.Include<WildcardRule>("*.spritefont", contentProcessor: new ComposedGlyphFontProcessor());
        contentCollection.Exclude<WildcardRule>("*.ttf");

        // Localization string tables (LocalizationSystem) ship as the CSV snapshots themselves.
        // The sheet config is only for the strings tool.
        contentCollection.IncludeCopy<WildcardRule>("*.csv");
        contentCollection.Exclude<WildcardRule>("*.sheet.json");


        // Per-entry overrides supplied by the caller (e.g. live-reload from Game).
        for (var i = _entryCount; i >= 0; i--)
        {
            var entry     = _entries[i];
            var processor = GetProcessor(ref entry);
            var importer  = GetImporter(ref entry);
            contentCollection.Include(entry.path, entry.name, importer, processor);
        }

        // The GAME's rules, last, so they win over anything above. This is where a project states
        // conventions the engine has no business knowing -- for example that its packed atlases
        // keep normal data in alpha and must not be premultiplied.
        _rules?.Configure(contentCollection);

        return contentCollection;
    }

    public static FontDescriptionProcessor GetFontProcessor(ref ContentEntry entry)
    {
        var p = new ComposedGlyphFontProcessor();
        if (entry.parameters.TryGetValue(nameof(p.TextureFormat), out var x) &&
            Enum.TryParse(typeof(TextureProcessorOutputFormat), x, true, out var format))
            p.TextureFormat = (TextureProcessorOutputFormat)format;
        else
            p.TextureFormat = TextureProcessorOutputFormat.NoChange;

        if (entry.parameters.TryGetValue(nameof(p.PremultiplyAlpha), out x) && bool.TryParse(x, out var b))
            p.PremultiplyAlpha = b;
        else
            p.PremultiplyAlpha = true;

        return p;
    }

    public static SoundEffectProcessor GetSfxProcessor(ref ContentEntry entry)
    {
        var p = new SoundEffectProcessor();
        if (entry.parameters.TryGetValue(nameof(p.Quality), out var x) &&
            Enum.TryParse(typeof(ConversionQuality), x, true, out var format))
            p.Quality = (ConversionQuality)format;
        return p;
    }

    public static TextureProcessor GetTextureProcessor(ref ContentEntry entry)
    {
        var p = new TextureProcessor();
        if (entry.parameters.TryGetValue(nameof(p.ColorKeyEnabled),    out var x) && bool.TryParse(x, out var b)) p.ColorKeyEnabled    = b;
        if (entry.parameters.TryGetValue(nameof(p.GenerateMipmaps),    out x)     && bool.TryParse(x, out b))     p.GenerateMipmaps    = b;
        if (entry.parameters.TryGetValue(nameof(p.PremultiplyAlpha),   out x)     && bool.TryParse(x, out b))     p.PremultiplyAlpha   = b;
        if (entry.parameters.TryGetValue(nameof(p.ResizeToPowerOfTwo), out x)     && bool.TryParse(x, out b))     p.ResizeToPowerOfTwo = b;
        if (entry.parameters.TryGetValue(nameof(p.MakeSquare),         out x)     && bool.TryParse(x, out b))     p.MakeSquare         = b;

        // Fade-level "Compression" parameter (set by the `texture
        // compression` / `default texture compression` macros). Mapped to
        // MGCB's TextureProcessorOutputFormat — we collapse Dxt{1,3,5}
        // into DxtCompressed because the MGCB enum doesn't distinguish
        // them; the playground encoder honours the finer choice on its
        // side. The legacy TextureFormat parameter below still wins if
        // the user supplies one, so older content scripts keep working.
        if (entry.parameters.TryGetValue(ContentParameterKeys.Compression, out var compStr))
        {
            switch ((compStr ?? string.Empty).Trim().ToLowerInvariant())
            {
                case "none":
                case "color":
                // Alpha8 / Bgra4444 have no direct equivalent in MGCB's
                // TextureProcessorOutputFormat. The playground encoder
                // emits them natively; the desktop builder falls back to
                // Color so the asset still loads (just bigger on disk).
                case "alpha8":
                case "bgra4444": p.TextureFormat = TextureProcessorOutputFormat.Color;         break;
                case "dxt1":
                case "dxt3":
                case "dxt5":     p.TextureFormat = TextureProcessorOutputFormat.DxtCompressed; break;
                case "auto":     p.TextureFormat = TextureProcessorOutputFormat.NoChange;      break;
            }
        }

        if (entry.parameters.TryGetValue(nameof(p.TextureFormat), out x) &&
            Enum.TryParse(typeof(TextureProcessorOutputFormat), x, true, out var format))
            p.TextureFormat = (TextureProcessorOutputFormat)format;

        if (entry.parameters.TryGetValue(nameof(p.ColorKeyColor), out x))
        {
            var parts = x.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                         .Select(int.Parse).ToArray();
            p.ColorKeyColor = new Color(parts[0], parts[1], parts[2], parts[3]);
        }
        return p;
    }

    public static IContentProcessor GetProcessor(ref ContentEntry entry, string ext)
    {
        return ext switch
        {
            ".mp3"        => GetSfxProcessor(ref entry),
            ".png"        => GetTextureProcessor(ref entry),
            ".fx"         => new EffectProcessor(),
            ".spritefont" => GetFontProcessor(ref entry),
            _             => throw new NotSupportedException("no auto processor for " + ext),
        };
    }

    public static IContentProcessor GetProcessor(ref ContentEntry entry)
    {
        return entry.processr switch
        {
            ContentProcessorType.Auto       => GetProcessor(ref entry, Path.GetExtension(entry.path)),
            ContentProcessorType.Effect     => new EffectProcessor(),
            ContentProcessorType.SoundEffect => GetSfxProcessor(ref entry),
            ContentProcessorType.SpriteFont => GetFontProcessor(ref entry),
            ContentProcessorType.Texture    => GetTextureProcessor(ref entry),
            _                               => throw new InvalidOperationException("no processor for " + entry.path),
        };
    }

    public static IContentImporter GetImporter(ref ContentEntry entry, string ext)
    {
        return ext switch
        {
            ".fx"         => new EffectImporter(),
            ".mp3"        => new Mp3Importer(),
            ".png"        => new TextureImporter(),
            ".spritefont" => new FontDescriptionImporter(),
            _             => throw new NotSupportedException("no importer for ext " + ext),
        };
    }

    public static IContentImporter GetImporter(ref ContentEntry entry)
    {
        return entry.importer switch
        {
            ContentImporterType.Auto       => GetImporter(ref entry, Path.GetExtension(entry.path)),
            ContentImporterType.Effect     => new EffectImporter(),
            ContentImporterType.Mp3        => new Mp3Importer(),
            ContentImporterType.SpriteFont => new FontDescriptionImporter(),
            ContentImporterType.Texture    => new TextureImporter(),
            _                              => throw new InvalidOperationException("no importer for " + entry.path),
        };
    }
}

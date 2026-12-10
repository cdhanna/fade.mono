#if !KNI
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace Fade.MonoGame.Core;

/// <summary>
/// THE SOLOUD BACKEND. A desktop game can play its sounds through SoLoud
/// (https://solhsa.com/soloud/) instead of MonoGame's SoundEffect, and then a group of sounds can
/// also go through filters: a muffle (low-pass), a reverb, an echo, a wobble (flanger) and grit
/// (lo-fi). The `sfx` commands are the same either way; AudioCommands hands each one here when
/// <see cref="On"/>.
///
/// Which backend a game uses is $(FadeAudioBackend) in its .csproj (MonoGame, the default, or
/// SoLoud), baked into the exe as [AssemblyMetadata] by FadeBasic.MonoGame.App.targets. The
/// FADE_AUDIO environment variable (monogame or soloud) overrides it for one run. If SoLoud cannot
/// start (no native library, no audio device) the game falls back to MonoGame and says so.
///
/// How the engine's sound model maps onto SoLoud:
///   a clip  (load sfx clip)  a SoLoud Wav, made from the bytes of the same SoundEffect XNB that
///                            MonoGame would load (FadeContentManager gives the stream, so a
///                            compressed or Ogg release works too). The XNB's sound is a WAVEFORMATEX
///                            and its data, so it is handed to SoLoud as a .wav in memory.
///   an sfx id (sfx)          one voice at a time, as a SoundEffectInstance is: `play sfx` stops the
///                            one it had and starts another. Its volume, pitch and pan are kept here
///                            and applied to each voice it plays.
///   a group                  a SoLoud bus with the chain of filters on it, made the first time a
///                            sound of the group plays or a filter of the group is set. The group's
///                            volume, pitch and pan are still mixed into each sound's own, as
///                            AudioMixSystem does for MonoGame; only the filters live on the bus.
///
/// The chain of every bus, in this order (so the tails of the echo and reverb are muffled too):
///   slot 0 wobble (flanger) -> 1 echo -> 2 reverb (freeverb) -> 3 muffle (low-pass) -> 4 grit (lo-fi)
/// All of them start dry, so a bus that nothing has set changes nothing.
/// </summary>
public static class SoLoudAudio
{
    public const uint SLOT_WOBBLE = 0, SLOT_ECHO = 1, SLOT_REVERB = 2, SLOT_MUFFLE = 3, SLOT_GRIT = 4;
    const int SLOTS = 5;
    public const uint WET = 0;
    public const uint WOBBLE_DELAY = 1, WOBBLE_FREQ = 2;
    public const uint ECHO_DELAY = 1, ECHO_DECAY = 2, ECHO_FILTER = 3;
    public const uint REVERB_FREEZE = 1, REVERB_ROOM = 2, REVERB_DAMP = 3, REVERB_WIDTH = 4;
    public const uint MUFFLE_TYPE = 1, MUFFLE_FREQ = 2, MUFFLE_RESONANCE = 3;
    public const uint GRIT_RATE = 1, GRIT_BITS = 2;

    /// <summary>The longest echo there can be. An echo makes its buffer on the first block a bus
    /// mixes, from the delay it has then, so every bus starts with this one.</summary>
    public const float ECHO_MAX_SECONDS = 1.5f;

    /// <summary>How many voices can be heard at once (SoLoud's own default is 16).</summary>
    const uint MAX_ACTIVE_VOICES = 128;

    /// <summary>Whether the sounds go through SoLoud. Set once, at start-up, by <see cref="Configure"/>.</summary>
    public static bool On { get; private set; }

    /// <summary>"SoLoud (MiniAudio)", or "MonoGame".</summary>
    public static string BackendName { get; private set; } = "MonoGame";

    static IntPtr _engine;

    class Voice
    {
        public int clip;
        public uint handle;
        public bool looped;
        public double delayedUntil;
        public float volume = 1, pitch, pan;
        public int group;
    }

    class Bus
    {
        public IntPtr bus;
        public uint handle;
        public readonly IntPtr[] filters = new IntPtr[SLOTS];
        public readonly Stopwatch age = Stopwatch.StartNew();
    }

    static readonly Dictionary<int, IntPtr> _clips = new();
    /// <summary>The clips that are WavStreams, not Wavs: decoded as they play. Only in the browser; see LoadClip.</summary>
    static readonly HashSet<int> _streams = new();
    static readonly Dictionary<int, Voice> _voices = new();
    static readonly Dictionary<int, Bus> _buses = new();

    // ---- start and stop --------------------------------------------------------------------

    /// <summary>
    /// Reads which backend the game asked for and, for SoLoud, starts it. Game1 calls this once,
    /// before the program runs. <paramref name="baked"/> is $(FadeAudioBackend) from the exe.
    /// </summary>
    public static void Configure(string baked)
    {
        var want = Environment.GetEnvironmentVariable("FADE_AUDIO");
        if (string.IsNullOrWhiteSpace(want)) want = baked;
        if (!string.Equals(want?.Trim(), "SoLoud", StringComparison.OrdinalIgnoreCase)) return;

        try
        {
            var engine = SoLoudNative.Soloud_create();
            // the size of the buffer it mixes into, in frames; 0 is SoLoud's own choice. the browser's Program.cs sets a
            // small one, as a sound waits for about two of them there (build/soloud-wasm.sh).
            uint.TryParse(Environment.GetEnvironmentVariable("FADE_AUDIO_BUFFER"), out var bufferFrames);
            var err = SoLoudNative.Soloud_initEx(engine, SoLoudNative.CLIP_ROUNDOFF, SoLoudNative.BACKEND_AUTO, 0, bufferFrames, 2);
            if (err != 0)
            {
                Console.Error.WriteLine($"[fade] SoLoud did not start (error {err}); the sounds play through MonoGame");
                SoLoudNative.Soloud_destroy(engine);
                return;
            }
            SoLoudNative.Soloud_setMaxActiveVoiceCount(engine, MAX_ACTIVE_VOICES);
            _engine = engine;
            BackendName = "SoLoud (" + (Marshal.PtrToStringAnsi(SoLoudNative.Soloud_getBackendString(engine)) ?? "?") + ")";
            On = true;
            Console.WriteLine($"[fade] sounds play through {BackendName}");
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            Console.Error.WriteLine($"[fade] SoLoud is not available ({ex.Message}); the sounds play through MonoGame");
        }
    }

    /// <summary>The game is closing.</summary>
    public static void Shutdown()
    {
        if (!On) return;
        ResetVoices();
        ResetClips();
        ResetBuses();
        SoLoudNative.Soloud_deinit(_engine);
        SoLoudNative.Soloud_destroy(_engine);
        _engine = IntPtr.Zero;
        On = false;
    }

    // ---- clips ------------------------------------------------------------------------------

    /// <summary>Loads a clip from the content, as `load sfx clip` does. Returns whether it loaded.</summary>
    public static unsafe bool LoadClip(int clipId, string path)
    {
#if BROWSER
        // IN THE BROWSER the sounds are Ogg (the Web2 build converts them), and SoLoud reads an Ogg itself, in native
        // code, many times faster than NVorbis decodes one into an XNB. A short sound is decoded whole now, as on the
        // desktop; a long one (the music) is a WavStream, decoded as it plays, so that it costs nothing to load and
        // little memory: SoLoud keeps a decoded sound as floats, and the game's music alone would be hundreds of MB.
        if (GameSystem.game?.Content is FadeContentManager browserContent && browserContent.ReadOgg(path) is { } ogg)
            return LoadOgg(clipId, path, ogg);
#endif
        byte[] wavBytes;
        try
        {
            using var xnb = OpenContent(path);
            wavBytes = XnbSoundToWav(xnb, path);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[fade] sfx load failed: '{path}': {ex.Message}");
            return false;
        }
        if (wavBytes == null) return false;

        var wav = SoLoudNative.Wav_create();
        int err;
        fixed (byte* mem = wavBytes)
            err = SoLoudNative.Wav_loadMemEx(wav, mem, (uint)wavBytes.Length, 1, 0);
        if (err != 0)
        {
            Console.Error.WriteLine($"[fade] sfx load failed: '{path}': SoLoud could not read it (error {err})");
            SoLoudNative.Wav_destroy(wav);
            return false;
        }
        // a sound keeps going when it can't be heard (its group at volume 0, say), as MonoGame's
        // do, so `is sfx done` comes true when it would have
        SoLoudNative.Wav_setInaudibleBehavior(wav, 1, 0);

        DestroyClip(clipId);
        _clips[clipId] = wav;
        return true;
    }

#if BROWSER
    /// <summary>An Ogg longer than this (in bytes; about 20 s of a sound at the build's quality) is streamed.</summary>
    const int STREAM_OVER_BYTES = 256 * 1024;

    static unsafe bool LoadOgg(int clipId, string path, byte[] ogg)
    {
        var stream = ogg.Length > STREAM_OVER_BYTES;
        var clip = stream ? SoLoudNative.WavStream_create() : SoLoudNative.Wav_create();
        int err;
        fixed (byte* mem = ogg)
            err = stream
                ? SoLoudNative.WavStream_loadMemEx(clip, mem, (uint)ogg.Length, 1, 0)
                : SoLoudNative.Wav_loadMemEx(clip, mem, (uint)ogg.Length, 1, 0);
        if (err != 0)
        {
            Console.Error.WriteLine($"[fade] sfx load failed: '{path}': SoLoud could not read the Ogg (error {err})");
            if (stream) SoLoudNative.WavStream_destroy(clip); else SoLoudNative.Wav_destroy(clip);
            return false;
        }
        if (stream) SoLoudNative.WavStream_setInaudibleBehavior(clip, 1, 0);
        else SoLoudNative.Wav_setInaudibleBehavior(clip, 1, 0);
        DestroyClip(clipId);
        _clips[clipId] = clip;
        if (stream) _streams.Add(clipId);
        return true;
    }
#endif

    static void DestroyClip(int clipId)
    {
        if (!_clips.TryGetValue(clipId, out var clip)) return;
        if (_streams.Remove(clipId)) SoLoudNative.WavStream_destroy(clip);
        else SoLoudNative.Wav_destroy(clip);
        _clips.Remove(clipId);
    }

    public static float ClipSeconds(int clipId) =>
        !_clips.TryGetValue(clipId, out var clip) ? 0
        : _streams.Contains(clipId) ? (float)SoLoudNative.WavStream_getLength(clip)
        : (float)SoLoudNative.Wav_getLength(clip);

    static Stream OpenContent(string path)
    {
        if (GameSystem.game?.Content is FadeContentManager fade) return fade.OpenAsset(path);
        var root = GameSystem.game?.Content?.RootDirectory ?? "Content";
        return Microsoft.Xna.Framework.TitleContainer.OpenStream(Path.Combine(root, path + ".xnb"));
    }

    /// <summary>
    /// A SoundEffect XNB, as the content pipeline writes it, into a .wav file in memory. The XNB holds
    /// the WAVEFORMATEX and the sound data exactly as a .wav's "fmt " and "data" chunks do, so PCM and
    /// MS-ADPCM alike come through as they were.
    /// </summary>
    static byte[] XnbSoundToWav(Stream xnb, string path)
    {
        using var r = new BinaryReader(xnb, Encoding.UTF8, leaveOpen: true);
        var magic = r.ReadBytes(3);
        if (magic.Length != 3 || magic[0] != 'X' || magic[1] != 'N' || magic[2] != 'B')
            throw new InvalidDataException("not an XNB");
        r.ReadByte(); // the platform
        r.ReadByte(); // the format version
        var flags = r.ReadByte();
        if ((flags & 0xC0) != 0)
            throw new InvalidDataException("an XNB compressed by the content pipeline (LZ4/LZX), which this cannot read");
        r.ReadInt32(); // the file's size
        var readers = r.Read7BitEncodedInt();
        string firstReader = null;
        for (var i = 0; i < readers; i++)
        {
            var name = r.ReadString();
            firstReader ??= name;
            r.ReadInt32();
        }
        if (firstReader == null || !firstReader.Contains("SoundEffectReader"))
            throw new InvalidDataException($"not a sound ({firstReader})");
        r.Read7BitEncodedInt(); // shared resources
        r.Read7BitEncodedInt(); // the root's reader

        var formatSize = r.ReadInt32();
        var format = r.ReadBytes(formatSize);
        var dataSize = r.ReadInt32();
        var data = r.ReadBytes(dataSize);

        var pad = formatSize % 2;
        var ms = new MemoryStream(12 + 8 + formatSize + pad + 8 + dataSize);
        using (var w = new BinaryWriter(ms, Encoding.ASCII, leaveOpen: true))
        {
            w.Write(Encoding.ASCII.GetBytes("RIFF"));
            w.Write(4 + 8 + formatSize + pad + 8 + dataSize);
            w.Write(Encoding.ASCII.GetBytes("WAVE"));
            w.Write(Encoding.ASCII.GetBytes("fmt "));
            w.Write(formatSize);
            w.Write(format);
            if (pad == 1) w.Write((byte)0);
            w.Write(Encoding.ASCII.GetBytes("data"));
            w.Write(dataSize);
            w.Write(data);
        }
        return ms.ToArray();
    }

    /// <summary>Every clip is gone (the program restarted). Their voices stop with them.</summary>
    public static void ResetClips()
    {
        if (!On) return;
        foreach (var clipId in new List<int>(_clips.Keys)) DestroyClip(clipId);
    }

    // ---- sfx ids ----------------------------------------------------------------------------

    static Voice VoiceOf(int sfxId)
    {
        if (!_voices.TryGetValue(sfxId, out var v)) _voices[sfxId] = v = new Voice { clip = -1 };
        return v;
    }

    static bool Playing(Voice v) => v.handle != 0 && SoLoudNative.Soloud_isValidVoiceHandle(_engine, v.handle) != 0;

    /// <summary>`sfx id, clip`: the id plays this clip from now on. Whatever it was playing stops.</summary>
    public static bool Create(int sfxId, int clipId)
    {
        var v = VoiceOf(sfxId);
        Stop(v);
        v.delayedUntil = 0;
        v.looped = false;
        if (!_clips.ContainsKey(clipId))
        {
            v.clip = -1;
            return false;
        }
        v.clip = clipId;
        return true;
    }

    static void Stop(Voice v)
    {
        if (v.handle != 0) SoLoudNative.Soloud_stop(_engine, v.handle);
        v.handle = 0;
    }

    /// <summary>`play sfx`: starts it over.</summary>
    public static bool Play(int sfxId)
    {
        var v = VoiceOf(sfxId);
        v.delayedUntil = 0;
        if (!_clips.TryGetValue(v.clip, out var wav)) return false;
        Stop(v);
        var bus = BusOf(v.group);
        // paused, so its speed and loop are set before anything is heard
        v.handle = bus != null
            ? SoLoudNative.Bus_playEx(bus.bus, wav, v.volume, v.pan, 1)
            : SoLoudNative.Soloud_playEx(_engine, wav, v.volume, v.pan, 1, 0);
        if (v.handle == 0) return false;
        SoLoudNative.Soloud_setRelativePlaySpeed(_engine, v.handle, SpeedOf(v.pitch));
        if (v.looped) SoLoudNative.Soloud_setLooping(_engine, v.handle, 1);
        SoLoudNative.Soloud_setPause(_engine, v.handle, 0);
        return true;
    }

    /// <summary>`delay play sfx`: it stops now, and starts over in so many milliseconds.</summary>
    public static void PlayLater(int sfxId, double atMs)
    {
        var v = VoiceOf(sfxId);
        Stop(v);
        v.delayedUntil = atMs;
    }

    /// <summary>The sounds that were waiting to play and are due. AudioInstanceSystem.HandleAudio calls this.</summary>
    public static void Step(double nowMs)
    {
        foreach (var pair in _voices)
        {
            var v = pair.Value;
            if (v.delayedUntil != 0 && nowMs > v.delayedUntil)
            {
                v.delayedUntil = 0;
                var perfStart = Stopwatch.GetTimestamp();
                if (Play(pair.Key)) RecordSystem.LogSound(pair.Key);
                AudioInstanceSystem.perfTicks += Stopwatch.GetTimestamp() - perfStart;
                AudioInstanceSystem.perfPlays++;
            }
        }
    }

    public static void Pause(int sfxId)
    {
        var v = VoiceOf(sfxId);
        if (Playing(v)) SoLoudNative.Soloud_setPause(_engine, v.handle, 1);
    }

    public static void Resume(int sfxId)
    {
        var v = VoiceOf(sfxId);
        if (Playing(v)) SoLoudNative.Soloud_setPause(_engine, v.handle, 0);
    }

    public static void SetLoop(int sfxId, bool loop)
    {
        var v = VoiceOf(sfxId);
        v.looped = loop;
        if (Playing(v)) SoLoudNative.Soloud_setLooping(_engine, v.handle, loop ? 1 : 0);
    }

    public static bool IsLooped(int sfxId) => _voices.TryGetValue(sfxId, out var v) && v.looped;

    /// <summary>`is sfx done`: true when it is not playing, waiting to play included, as a stopped SoundEffectInstance is.</summary>
    public static bool IsDone(int sfxId) => !_voices.TryGetValue(sfxId, out var v) || !Playing(v);

    public static string StateOf(int sfxId)
    {
        if (!_voices.TryGetValue(sfxId, out var v)) return "no instance";
        if (!Playing(v)) return v.delayedUntil != 0 ? "Waiting" : "Stopped";
        return SoLoudNative.Soloud_getPause(_engine, v.handle) != 0 ? "Paused" : "Playing";
    }

    /// <summary>
    /// What is heard of a sound, its own settings with its group's already mixed in (AudioMixSystem
    /// does that). It changes the voice that is playing at once; a change of group is heard from the
    /// next time it plays, since a playing voice can't move to another bus.
    /// </summary>
    public static void Apply(int sfxId, float volume, float pitch, float pan, int group)
    {
        var v = VoiceOf(sfxId);
        v.volume = volume;
        v.pitch = pitch;
        v.pan = pan;
        v.group = group;
        if (!Playing(v)) return;
        SoLoudNative.Soloud_setVolume(_engine, v.handle, volume);
        SoLoudNative.Soloud_setRelativePlaySpeed(_engine, v.handle, SpeedOf(pitch));
        SoLoudNative.Soloud_setPan(_engine, v.handle, pan);
    }

    /// <summary>A pitch as MonoGame has it, in octaves from -1 to 1, as a speed: 2 is an octave up.</summary>
    static float SpeedOf(float pitch) => MathF.Pow(2f, pitch);

    /// <summary>Stops every sound, and leaves the ids as they were, as AudioInstanceSystem.StopAll does.</summary>
    public static void StopAll()
    {
        if (!On) return;
        foreach (var v in _voices.Values)
        {
            Stop(v);
            v.delayedUntil = 0;
        }
    }

    /// <summary>Every id is gone (the program restarted).</summary>
    public static void ResetVoices()
    {
        if (!On) return;
        StopAll();
        _voices.Clear();
    }

    public static int ActiveVoices() => On ? (int)SoLoudNative.Soloud_getActiveVoiceCount(_engine) : 0;

    // ---- groups, and their filters ----------------------------------------------------------

    /// <summary>The bus of a group, made and started the first time it is wanted.</summary>
    static Bus BusOf(int group)
    {
        if (!On) return null;
        if (_buses.TryGetValue(group, out var b)) return b;

        b = new Bus { bus = SoLoudNative.Bus_create() };
        SoLoudNative.Bus_setChannels(b.bus, 2);
        SoLoudNative.Bus_setInaudibleBehavior(b.bus, 1, 0);

        b.filters[SLOT_WOBBLE] = SoLoudNative.FlangerFilter_create();
        SoLoudNative.FlangerFilter_setParams(b.filters[SLOT_WOBBLE], 0.005f, 0.3f);
        b.filters[SLOT_ECHO] = SoLoudNative.EchoFilter_create();
        SoLoudNative.EchoFilter_setParamsEx(b.filters[SLOT_ECHO], ECHO_MAX_SECONDS, 0.5f, 0.5f);
        b.filters[SLOT_REVERB] = SoLoudNative.FreeverbFilter_create();
        SoLoudNative.FreeverbFilter_setParams(b.filters[SLOT_REVERB], 0, 0.5f, 0.5f, 1);
        b.filters[SLOT_MUFFLE] = SoLoudNative.BiquadResonantFilter_create();
        SoLoudNative.BiquadResonantFilter_setParams(b.filters[SLOT_MUFFLE], SoLoudNative.BIQUAD_LOWPASS, 20000, 0.7f);
        b.filters[SLOT_GRIT] = SoLoudNative.LofiFilter_create();
        SoLoudNative.LofiFilter_setParams(b.filters[SLOT_GRIT], 8000, 8);
        for (uint slot = 0; slot < SLOTS; slot++) SoLoudNative.Bus_setFilter(b.bus, slot, b.filters[slot]);

        b.handle = SoLoudNative.Soloud_playEx(_engine, b.bus, 1, 0, 0, 0);
        // a bus is never the voice that is dropped when too many are playing
        SoLoudNative.Soloud_setProtectVoice(_engine, b.handle, 1);
        // dry: every filter's wet off, but the muffle's, which is wide open
        for (uint slot = 0; slot < SLOTS; slot++) SoLoudNative.Soloud_setFilterParameter(_engine, b.handle, slot, WET, 0);
        SoLoudNative.Soloud_setFilterParameter(_engine, b.handle, SLOT_MUFFLE, WET, 1);
        _buses[group] = b;
        return b;
    }

    /// <summary>One setting of one filter of a group, at once or over a while.</summary>
    public static void SetGroupFilter(int group, uint slot, uint attribute, float value, float seconds)
    {
        var b = BusOf(group);
        if (b == null) return;
        if (seconds <= 0) SoLoudNative.Soloud_setFilterParameter(_engine, b.handle, slot, attribute, value);
        else SoLoudNative.Soloud_fadeFilterParameter(_engine, b.handle, slot, attribute, value, seconds);
    }

    /// <summary>
    /// The length of a group's echo. It jumps, never fades. A bus that was made a moment ago is let
    /// mix one block first: the echo makes its buffer then, at <see cref="ECHO_MAX_SECONDS"/>, and a
    /// shorter delay set before that would make the buffer that short for good.
    /// </summary>
    public static void SetGroupEchoDelay(int group, float seconds)
    {
        var b = BusOf(group);
        if (b == null) return;
        var young = 40 - (int)b.age.ElapsedMilliseconds;
        if (young > 0) System.Threading.Thread.Sleep(young);
        SoLoudNative.Soloud_setFilterParameter(_engine, b.handle, SLOT_ECHO, ECHO_DELAY, Math.Clamp(seconds, 0.01f, ECHO_MAX_SECONDS));
    }

    /// <summary>Every group is gone (the program restarted). Its bus stops, and its sounds with it.</summary>
    public static void ResetBuses()
    {
        if (!On) return;
        foreach (var b in _buses.Values)
        {
            SoLoudNative.Soloud_stop(_engine, b.handle);
            SoLoudNative.Bus_destroy(b.bus);
            // the filters are not destroyed: the mixer may still be reading them as the bus stops,
            // and there are only ever a few
        }
        _buses.Clear();
    }
}
#endif

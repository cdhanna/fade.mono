using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework.Audio;

namespace Fade.MonoGame.Core;


public struct RuntimeSfxClip
{
    public int id;
    public SoundEffect source;
    public string path; // the content path it was loaded from, which a recording writes down (RecordSystem)
}

public struct AudioInstance
{
    public int id;
    public SoundEffectInstance instance;
    public int clipId; // the clip it was made from

    public double playingDelayedUntil;

    // Web2: the clip was not decoded yet when `sfx` made this, so the SoundEffectInstance is made the first time
    // that it is wanted (AudioInstanceSystem.Realize), and whether it loops is kept until then. see THE DECODE QUEUE.
    public bool pending;
    public bool looped;
}


public static class AudioSystem
{
    public static List<RuntimeSfxClip> sfxClips = new List<RuntimeSfxClip>();
    private static Dictionary<int, int> _clipMap = new Dictionary<int, int>();
    public static int highestClipId;

    public static void Reset()
    {
#if !KNI
        SoLoudAudio.ResetClips();
#endif
        sfxClips.Clear();
        _clipMap.Clear();
        highestClipId = 0;
#if WEB2
        _decodeQueue.Clear();
        _decoding?.Dispose();
        _decoding = null;
#endif
    }
    
    public static void GetAudioEffectIndex(int sfxClipId, out int index, out RuntimeSfxClip sfxClipEffect)
    {
        if (!_clipMap.TryGetValue(sfxClipId, out index))
        {
            highestClipId = sfxClipId > highestClipId ? sfxClipId : highestClipId;
            index = _clipMap[sfxClipId] = sfxClips.Count;
            sfxClipEffect = new RuntimeSfxClip()
            {
                id = sfxClipId,
            };
            sfxClips.Add(sfxClipEffect);
        }
        else
        {
            sfxClipEffect = sfxClips[index];
        }
    }
    
    public static void LoadSfxFromContent(int audioId, string path)
    {
#if !KNI
        if (SoLoudAudio.On)
        {
            // THE SOLOUD BACKEND (SoLoudAudio): the clip is SoLoud's. It is written down here as well,
            // with no SoundEffect, so the clip lists and recordings still see it.
            if (!SoLoudAudio.LoadClip(audioId, path)) return;
            Console.WriteLine($"[fade] sfx loaded: '{path}' duration={SoLoudAudio.ClipSeconds(audioId) * 1000:F0}ms (SoLoud)");
            GetAudioEffectIndex(audioId, out var soLoudIndex, out var soLoudClip);
            soLoudClip.source = null;
            soLoudClip.path = path;
            sfxClips[soLoudIndex] = soLoudClip;
            return;
        }
#endif
#if WEB2
        // In the browser it is only written down here, and decoded later: see THE DECODE QUEUE, below. Unless the
        // page decoded it already, before the game started (AddPredecoded).
        GetAudioEffectIndex(audioId, out var queuedIndex, out var queued);
        queued.source = null;
        queued.path = path;
        if (_predecoded.TryGetValue(path, out var predecoded)) queued.source = predecoded;
        sfxClips[queuedIndex] = queued;
        if (queued.source == null) _decodeQueue.Enqueue(audioId);
        return;
#endif
#pragma warning disable CS0162 // unreachable in the Web2 build, which returns above
        SoundEffect clip;
        try
        {
            clip = GameSystem.game.Content.Load<SoundEffect>(path);
        }
        catch (Exception ex)
        {
            // Browser: BrowserContentManager throws ContentLoadException when
            // the page hasn't registered an XNB under this name. KNI also
            // throws here for unsupported audio formats (e.g. ADPCM via the
            // SoundEffectReader path on Blazor). Log the *full* exception
            // including stack so the user can see whether this is a missing-
            // asset issue or a format-support issue.
            Console.Error.WriteLine($"[fade] sfx load failed: '{path}': {ex}");
            return;
        }
        Console.WriteLine($"[fade] sfx loaded: '{path}' duration={clip.Duration.TotalMilliseconds:F0}ms");
        GetAudioEffectIndex(audioId, out var index, out var runtimeAudio);

        runtimeAudio.source = clip;
        runtimeAudio.path = path;
        sfxClips[index] = runtimeAudio;
#pragma warning restore CS0162
    }

    /// <summary>
    /// Makes sure that a clip's sound is there, for something that is about to play it. Everywhere but the
    /// browser it is there as soon as it is loaded.
    /// </summary>
    /// <summary>Web2: is this clip loaded, and still waiting to be decoded? see THE DECODE QUEUE.</summary>
    public static bool IsPending(int audioId)
    {
        if (!_clipMap.TryGetValue(audioId, out var index)) return false;
        var clip = sfxClips[index];
        return clip.source == null && clip.path != null;
    }

    public static void EnsureLoaded(int audioId)
    {
#if WEB2
        if (!_clipMap.TryGetValue(audioId, out var index)) return;
        var clip = sfxClips[index];
        if (clip.source != null || clip.path == null) return;
        SoundEffect sound = null;
        var waited = System.Diagnostics.Stopwatch.StartNew();
        if (_decoding != null && _decodingId == audioId)
        {
            sound = FinishDecoding();
        }
        else
        {
            sound = LoadNow(clip.path);
        }
        SetSource(audioId, sound);
        if (waited.Elapsed.TotalMilliseconds > 50)
            Console.WriteLine($"[fade] sfx '{clip.path}' was played before its turn to decode: {waited.Elapsed.TotalMilliseconds:F0} ms");
#endif
    }

#if WEB2
    // THE DECODE QUEUE (Web2). The browser gives the game one thread, and the fish game loads a few hundred sounds,
    // over half an hour of them, before its first frame: decoding them all there took about seven seconds of a page
    // that showed nothing (measured 2026-12-10). So `load sfx` only writes the clip down and queues it, and every
    // frame decodes for a few milliseconds (DecodeSome, from Game1.Update), a piece of a sound at a time, in the order
    // that they were loaded. A sound that is played before its turn is finished there and then (EnsureLoaded).
    private static readonly Queue<int> _decodeQueue = new Queue<int>();

    // Sounds that the browser host decoded before the game started, behind its loading screen, so that the game's
    // setup does not wait for them with nothing on the screen (Fade.MonoGame.Web2's Program.cs). By content path.
    // Kept across Reset: they are the same files for every run of the program.
    private static readonly Dictionary<string, SoundEffect> _predecoded = new Dictionary<string, SoundEffect>(StringComparer.Ordinal);

    public static void AddPredecoded(string path, SoundEffect sound)
    {
        if (sound != null) _predecoded[path] = sound;
    }
    private static FadeContentManager.OggDecodeJob _decoding;
    private static int _decodingId;

    /// <summary>How many sounds are still waiting to be decoded.</summary>
    public static int PendingDecodes => _decodeQueue.Count + (_decoding != null ? 1 : 0);

    public static void DecodeSome(double budgetMs)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (clock.Elapsed.TotalMilliseconds < budgetMs)
        {
            if (_decoding == null)
            {
                if (_decodeQueue.Count == 0) return;
                var next = _decodeQueue.Dequeue();
                if (!_clipMap.TryGetValue(next, out var index)) continue;
                var clip = sfxClips[index];
                if (clip.source != null || clip.path == null) continue; // played already
                var content = GameSystem.game.Content as FadeContentManager;
                _decoding = content?.StartOggDecode(clip.path);
                if (_decoding == null)
                {
                    // not an .ogg: an XNB, which loads in one go
                    SetSource(next, LoadNow(clip.path));
                    continue;
                }
                _decodingId = next;
            }
            try
            {
                if (_decoding.Step(budgetMs - clock.Elapsed.TotalMilliseconds))
                    SetSource(_decodingId, FinishDecoding());
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[fade] sfx decode failed: '{_decoding.AssetName}': {ex}");
                _decoding.Dispose();
                _decoding = null;
            }
        }
    }

    private static SoundEffect FinishDecoding()
    {
        var job = _decoding;
        _decoding = null;
        try { return job.Finish(); }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[fade] sfx decode failed: '{job.AssetName}': {ex}");
            job.Dispose();
            return null;
        }
    }

    private static SoundEffect LoadNow(string path)
    {
        try { return GameSystem.game.Content.Load<SoundEffect>(path); }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[fade] sfx load failed: '{path}': {ex}");
            return null;
        }
    }

    private static void SetSource(int audioId, SoundEffect sound)
    {
        if (sound == null || !_clipMap.TryGetValue(audioId, out var index)) return;
        var clip = sfxClips[index];
        clip.source = sound;
        sfxClips[index] = clip;
    }
#endif
}


public static class AudioInstanceSystem
{
    // How long the calls into the sound library took, in Stopwatch ticks, since the frame timing
    // log last asked. Starting a sound is the one part of a frame that goes out to the operating
    // system's audio, and how long that takes is very different from one machine to the next.
    // See FADE_PERF_LOG in Game1.
    public static long perfTicks;
    public static int perfPlays;

    public static List<AudioInstance> audioEffects = new List<AudioInstance>();
    private static Dictionary<int, int> _effectMap = new Dictionary<int, int>();
    public static int highestEffectId;
    
    public static double currentTime;
    
    public static void Reset()
    {
#if !KNI
        SoLoudAudio.ResetVoices();
#endif
        foreach (var audio in audioEffects)
        {
            audio.instance?.Dispose();
        }

        audioEffects.Clear();
        _effectMap.Clear();
        highestEffectId = 0;
        currentTime = 0;
    }

    // Halts every active SoundEffectInstance without disposing — so the
    // user can hit Stop, edit, Run again, and audio resumes from
    // re-created instances. The Game1 reload path (ResetFade) will call
    // Reset() above which does dispose; this is the lighter touch for the
    // Stop button. Hitting it twice is a no-op.
    public static void StopAll()
    {
#if !KNI
        SoLoudAudio.StopAll();
#endif
        foreach (var audio in audioEffects)
        {
            try { audio.instance?.Stop(); } catch { /* best-effort */ }
        }
    }
    
    public static void GetAudioEffectIndex(int audioEffectId, out int index, out AudioInstance audioEffect)
    {
        if (!_effectMap.TryGetValue(audioEffectId, out index))
        {
            highestEffectId = audioEffectId > highestEffectId ? audioEffectId : highestEffectId;
            index = _effectMap[audioEffectId] = audioEffects.Count;
            audioEffect = new AudioInstance()
            {
                id = audioEffectId,
            };
            audioEffects.Add(audioEffect);
        }
        else
        {
            audioEffect = audioEffects[index];
        }
    }

    /// <summary>
    /// The instance at this index, made now if it was waiting for its clip to be decoded (Web2; see THE DECODE
    /// QUEUE in AudioSystem). Null when there is none to be had.
    /// </summary>
    public static SoundEffectInstance Realize(int index)
    {
        var sfx = audioEffects[index];
        if (sfx.instance != null || !sfx.pending) return sfx.instance;
        AudioSystem.EnsureLoaded(sfx.clipId);
        AudioSystem.GetAudioEffectIndex(sfx.clipId, out _, out var clip);
        sfx.pending = false;
        if (clip.source != null)
        {
            try
            {
                sfx.instance = clip.source.CreateInstance();
                sfx.instance.IsLooped = sfx.looped;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[fade] sfx: CreateInstance() threw for clip {sfx.clipId}: {ex}");
            }
        }
        audioEffects[index] = sfx;
        if (sfx.instance != null) AudioMixSystem.Apply(sfx.id);
        return sfx.instance;
    }

    public static void HandleAudio()
    {
#if !KNI
        if (SoLoudAudio.On)
        {
            SoLoudAudio.Step(currentTime);
            return;
        }
#endif
        // foreach (var sfx in audioEffects)
        for (var i = 0 ; i < audioEffects.Count; i ++)
        {
            var sfx = audioEffects[i];
            if (sfx.instance?.State == SoundState.Stopped && sfx.playingDelayedUntil != 0)
            {
                if (currentTime > sfx.playingDelayedUntil)
                {
                    var perfStart = System.Diagnostics.Stopwatch.GetTimestamp();
                    try
                    {
                        // too many voices at once (InstancePlayLimitException) drops this one, as `play sfx` does
                        sfx.instance.Play();
                        RecordSystem.LogSound(sfx.id);
                    }
                    catch (System.Exception ex)
                    {
                        System.Console.Error.WriteLine($"[fade] delayed play sfx: instance.Play() threw for {sfx.id}: {ex.Message}");
                    }
                    perfTicks += System.Diagnostics.Stopwatch.GetTimestamp() - perfStart;
                    perfPlays++;
                    sfx.playingDelayedUntil = 0;
                    audioEffects[i] = sfx;
                }
            }
        }
    }
}
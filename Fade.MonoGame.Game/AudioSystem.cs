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
}


public static class AudioSystem
{
    public static List<RuntimeSfxClip> sfxClips = new List<RuntimeSfxClip>();
    private static Dictionary<int, int> _clipMap = new Dictionary<int, int>();
    public static int highestClipId;

    public static void Reset()
    {
#if !BROWSER
        SoLoudAudio.ResetClips();
#endif
        sfxClips.Clear();
        _clipMap.Clear();
        highestClipId = 0;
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
#if !BROWSER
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
    }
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
#if !BROWSER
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
#if !BROWSER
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

    public static void HandleAudio()
    {
#if !BROWSER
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
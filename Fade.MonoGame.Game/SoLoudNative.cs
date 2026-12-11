#if !KNI
using System;
using System.Runtime.InteropServices;

namespace Fade.MonoGame.Core;

/// <summary>
/// The part of SoLoud's C API (soloud_c.h) that <see cref="SoLoudAudio"/> uses, bound to the native
/// library the SoLoudSharp package ships (soloud.dll, libsoloud.so, libsoloud.dylib for win-x64,
/// linux-x64, osx-x64 and osx-arm64). SoLoudSharp's own managed bindings have no filters yet, and
/// every handle here is a plain pointer, so this binds what it needs itself. Tried out first in the
/// SeaSound sandbox (C:/proj/seasound).
/// </summary>
internal static class SoLoudNative
{
    const string Lib = "soloud";

    // the engine
    [DllImport(Lib)] public static extern IntPtr Soloud_create();
    [DllImport(Lib)] public static extern int Soloud_initEx(IntPtr soloud, uint flags, uint backend, uint samplerate, uint bufferSize, uint channels);
    [DllImport(Lib)] public static extern void Soloud_deinit(IntPtr soloud);
    [DllImport(Lib)] public static extern void Soloud_destroy(IntPtr soloud);
    [DllImport(Lib)] public static extern IntPtr Soloud_getBackendString(IntPtr soloud);
    [DllImport(Lib)] public static extern int Soloud_setMaxActiveVoiceCount(IntPtr soloud, uint count);
    [DllImport(Lib)] public static extern uint Soloud_getActiveVoiceCount(IntPtr soloud);

    // voices (a handle is what a play returns)
    [DllImport(Lib)] public static extern uint Soloud_playEx(IntPtr soloud, IntPtr sound, float volume, float pan, int paused, uint bus);
    [DllImport(Lib)] public static extern void Soloud_stop(IntPtr soloud, uint voice);
    [DllImport(Lib)] public static extern void Soloud_setPause(IntPtr soloud, uint voice, int pause);
    [DllImport(Lib)] public static extern int Soloud_getPause(IntPtr soloud, uint voice);
    [DllImport(Lib)] public static extern void Soloud_setVolume(IntPtr soloud, uint voice, float volume);
    [DllImport(Lib)] public static extern void Soloud_setPan(IntPtr soloud, uint voice, float pan);
    [DllImport(Lib)] public static extern int Soloud_setRelativePlaySpeed(IntPtr soloud, uint voice, float speed);
    [DllImport(Lib)] public static extern void Soloud_setLooping(IntPtr soloud, uint voice, int loop);
    [DllImport(Lib)] public static extern void Soloud_setProtectVoice(IntPtr soloud, uint voice, int protect);
    [DllImport(Lib)] public static extern int Soloud_isValidVoiceHandle(IntPtr soloud, uint voice);

    // the filters of a voice (a bus is played, so its voice is how its filters are reached)
    [DllImport(Lib)] public static extern void Soloud_setFilterParameter(IntPtr soloud, uint voice, uint filterSlot, uint attribute, float value);
    [DllImport(Lib)] public static extern void Soloud_fadeFilterParameter(IntPtr soloud, uint voice, uint filterSlot, uint attribute, float to, double seconds);

    // sounds
    [DllImport(Lib)] public static extern IntPtr Wav_create();
    [DllImport(Lib)] public static extern void Wav_destroy(IntPtr wav);
    [DllImport(Lib)] public static extern unsafe int Wav_loadMemEx(IntPtr wav, byte* mem, uint length, int copy, int takeOwnership);
    [DllImport(Lib)] public static extern double Wav_getLength(IntPtr wav);
    [DllImport(Lib)] public static extern void Wav_setInaudibleBehavior(IntPtr wav, int mustTick, int kill);

    // a sound decoded as it plays (the browser's long ones; see SoLoudAudio.LoadClip)
    [DllImport(Lib)] public static extern IntPtr WavStream_create();
    [DllImport(Lib)] public static extern void WavStream_destroy(IntPtr stream);
    [DllImport(Lib)] public static extern unsafe int WavStream_loadMemEx(IntPtr stream, byte* mem, uint length, int copy, int takeOwnership);
    [DllImport(Lib)] public static extern double WavStream_getLength(IntPtr stream);
    [DllImport(Lib)] public static extern void WavStream_setInaudibleBehavior(IntPtr stream, int mustTick, int kill);

    // buses
    [DllImport(Lib)] public static extern IntPtr Bus_create();
    [DllImport(Lib)] public static extern void Bus_destroy(IntPtr bus);
    [DllImport(Lib)] public static extern void Bus_setFilter(IntPtr bus, uint filterSlot, IntPtr filter);
    [DllImport(Lib)] public static extern uint Bus_playEx(IntPtr bus, IntPtr sound, float volume, float pan, int paused);
    [DllImport(Lib)] public static extern int Bus_setChannels(IntPtr bus, uint channels);
    [DllImport(Lib)] public static extern void Bus_setInaudibleBehavior(IntPtr bus, int mustTick, int kill);

    // the filters
    [DllImport(Lib)] public static extern IntPtr BiquadResonantFilter_create();
    [DllImport(Lib)] public static extern int BiquadResonantFilter_setParams(IntPtr f, int type, float frequency, float resonance);
    [DllImport(Lib)] public static extern IntPtr EchoFilter_create();
    [DllImport(Lib)] public static extern int EchoFilter_setParamsEx(IntPtr f, float delay, float decay, float filter);
    [DllImport(Lib)] public static extern IntPtr FreeverbFilter_create();
    [DllImport(Lib)] public static extern int FreeverbFilter_setParams(IntPtr f, float mode, float roomSize, float damp, float width);
    [DllImport(Lib)] public static extern IntPtr FlangerFilter_create();
    [DllImport(Lib)] public static extern int FlangerFilter_setParams(IntPtr f, float delay, float freq);
    [DllImport(Lib)] public static extern IntPtr LofiFilter_create();
    [DllImport(Lib)] public static extern int LofiFilter_setParams(IntPtr f, float sampleRate, float bitdepth);

    public const uint CLIP_ROUNDOFF = 1;
    public const uint BACKEND_AUTO = 0;
    public const int BIQUAD_LOWPASS = 0;
}
#endif

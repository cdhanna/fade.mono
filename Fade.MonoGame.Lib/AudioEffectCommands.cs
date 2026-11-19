using Fade.MonoGame.Core;
using FadeBasic.SourceGenerators;

namespace Fade.MonoGame.Lib;

/// <summary>
/// Effects on a group of sounds: a muffle, a reverb, an echo, a wobble and grit. They need the
/// SoLoud backend ($(FadeAudioBackend) SoLoud in the game's .csproj, or FADE_AUDIO=soloud); with
/// MonoGame's sound, and in the browser, they do nothing, and the sounds play dry.
/// </summary>
public partial class FadeMonoGameCommands
{
    /// <summary>
    /// Which sound backend is playing the sounds: <c>SoLoud (...)</c>, <c>MonoGame</c> or <c>Browser</c>.
    /// </summary>
    /// <remarks>
    /// The group effects (<see cref="SetSfxGroupMuffle">set sfx group muffle</see> and the rest)
    /// are only heard with SoLoud. <see cref="SfxEffectsOn">sfx effects on</see> says so as a number.
    /// </remarks>
    /// <returns>The name of the backend.</returns>
    [FadeBasicCommand("sfx backend$")]
    public static string SfxBackend()
    {
#if BROWSER
        return "Browser";
#else
        return SoLoudAudio.BackendName;
#endif
    }

    /// <summary>Whether the group effects are heard: <c>1</c> with the SoLoud backend, <c>0</c> otherwise.</summary>
    /// <returns><c>1</c> if effects work.</returns>
    [FadeBasicCommand("sfx effects on")]
    public static int SfxEffectsOn()
    {
#if BROWSER
        return 0;
#else
        return SoLoudAudio.On ? 1 : 0;
#endif
    }

    /// <summary>
    /// Muffles a group of sounds, the way water or a wall swallows the high end: a low-pass filter.
    /// </summary>
    /// <remarks>
    /// Every group has the same chain of effects, in this order: wobble, echo, reverb, muffle, grit.
    /// So the tails of the echo and the reverb are muffled with the rest. All of them start dry.
    /// A change is heard on the sounds already playing in the group.
    /// </remarks>
    /// <example>
    /// The far-off sounds go dull over two seconds:
    /// <code>
    /// set sfx group muffle GROUP_FAR, 900, .8, 2
    /// </code>
    /// </example>
    /// <param name="groupId">The group (see <see cref="SetSfxGroup">set sfx group</see>).</param>
    /// <param name="hz">Where it starts to cut, in hertz: 20000 lets everything through, 400 is a wall away.</param>
    /// <param name="resonance">How much it rings at the cut: .5 to 1 is smooth, 2 and up whistles. Defaults to <c>.8</c>.</param>
    /// <param name="seconds">How long it takes to get there. Defaults to <c>0</c>, at once.</param>
    [FadeBasicCommand("set sfx group muffle")]
    public static void SetSfxGroupMuffle(int groupId, float hz, float resonance = .8f, float seconds = 0)
    {
#if !BROWSER
        SoLoudAudio.SetGroupFilter(groupId, SoLoudAudio.SLOT_MUFFLE, SoLoudAudio.MUFFLE_FREQ, System.Math.Clamp(hz, 20, 22000), seconds);
        SoLoudAudio.SetGroupFilter(groupId, SoLoudAudio.SLOT_MUFFLE, SoLoudAudio.MUFFLE_RESONANCE, System.Math.Clamp(resonance, .1f, 20), seconds);
#endif
    }

    /// <summary>
    /// Puts a group of sounds in a room: a reverb.
    /// </summary>
    /// <remarks>See <see cref="SetSfxGroupMuffle">set sfx group muffle</see> for the order of the effects.</remarks>
    /// <example>
    /// A big, dark cave:
    /// <code>
    /// set sfx group reverb GROUP_SFX, .45, .9, .4, 1, 1.5
    /// </code>
    /// </example>
    /// <param name="groupId">The group.</param>
    /// <param name="wet">How much of the reverb is heard, from 0 (none) to 1 (only the reverb).</param>
    /// <param name="room">How big the room is, from 0 to 1. Past .9 the tail is very long.</param>
    /// <param name="damp">How much the walls soak up the high end, from 0 to 1.</param>
    /// <param name="width">How wide it spreads, from 0 (the middle) to 1. Defaults to <c>1</c>.</param>
    /// <param name="seconds">How long it takes to get there. Defaults to <c>0</c>, at once.</param>
    [FadeBasicCommand("set sfx group reverb")]
    public static void SetSfxGroupReverb(int groupId, float wet, float room, float damp, float width = 1, float seconds = 0)
    {
#if !BROWSER
        SoLoudAudio.SetGroupFilter(groupId, SoLoudAudio.SLOT_REVERB, SoLoudAudio.WET, System.Math.Clamp(wet, 0, 1), seconds);
        SoLoudAudio.SetGroupFilter(groupId, SoLoudAudio.SLOT_REVERB, SoLoudAudio.REVERB_ROOM, System.Math.Clamp(room, 0, 1), seconds);
        SoLoudAudio.SetGroupFilter(groupId, SoLoudAudio.SLOT_REVERB, SoLoudAudio.REVERB_DAMP, System.Math.Clamp(damp, 0, 1), seconds);
        SoLoudAudio.SetGroupFilter(groupId, SoLoudAudio.SLOT_REVERB, SoLoudAudio.REVERB_WIDTH, System.Math.Clamp(width, 0, 1), seconds);
#endif
    }

    /// <summary>
    /// A wall far off: an echo on a group of sounds.
    /// </summary>
    /// <remarks>
    /// The delay is never faded: it jumps to the new length, which can be heard on an echo that is
    /// ringing. It can be at most 1.5 seconds.
    /// </remarks>
    /// <param name="groupId">The group.</param>
    /// <param name="wet">How much of the echo is heard, from 0 to 1.</param>
    /// <param name="delay">How long until it comes back, in seconds, up to 1.5.</param>
    /// <param name="decay">How much of it comes back each time, from 0 to 1. Near 1 it goes on and on.</param>
    /// <param name="dull">How much duller each echo is than the last, from 0 to 1. Defaults to <c>.5</c>.</param>
    /// <param name="seconds">How long the wet, decay and dullness take to get there. Defaults to <c>0</c>.</param>
    [FadeBasicCommand("set sfx group echo")]
    public static void SetSfxGroupEcho(int groupId, float wet, float delay, float decay, float dull = .5f, float seconds = 0)
    {
#if !BROWSER
        SoLoudAudio.SetGroupEchoDelay(groupId, delay);
        SoLoudAudio.SetGroupFilter(groupId, SoLoudAudio.SLOT_ECHO, SoLoudAudio.WET, System.Math.Clamp(wet, 0, 1), seconds);
        SoLoudAudio.SetGroupFilter(groupId, SoLoudAudio.SLOT_ECHO, SoLoudAudio.ECHO_DECAY, System.Math.Clamp(decay, 0, .98f), seconds);
        SoLoudAudio.SetGroupFilter(groupId, SoLoudAudio.SLOT_ECHO, SoLoudAudio.ECHO_FILTER, System.Math.Clamp(dull, 0, 1), seconds);
#endif
    }

    /// <summary>
    /// The water moving a group of sounds about: a flanger, a slow sweep.
    /// </summary>
    /// <param name="groupId">The group.</param>
    /// <param name="wet">How much of it is heard, from 0 to 1.</param>
    /// <param name="depth">How deep the sweep is, in seconds: .002 to .01.</param>
    /// <param name="hz">How fast it sweeps, in hertz: .1 to 1 is water, faster is a machine.</param>
    /// <param name="seconds">How long it takes to get there. Defaults to <c>0</c>, at once.</param>
    [FadeBasicCommand("set sfx group wobble")]
    public static void SetSfxGroupWobble(int groupId, float wet, float depth, float hz, float seconds = 0)
    {
#if !BROWSER
        SoLoudAudio.SetGroupFilter(groupId, SoLoudAudio.SLOT_WOBBLE, SoLoudAudio.WET, System.Math.Clamp(wet, 0, 1), seconds);
        SoLoudAudio.SetGroupFilter(groupId, SoLoudAudio.SLOT_WOBBLE, SoLoudAudio.WOBBLE_DELAY, System.Math.Clamp(depth, .0005f, .05f), seconds);
        SoLoudAudio.SetGroupFilter(groupId, SoLoudAudio.SLOT_WOBBLE, SoLoudAudio.WOBBLE_FREQ, System.Math.Clamp(hz, .01f, 20), seconds);
#endif
    }

    /// <summary>
    /// A far, cheap version of a group of sounds: fewer samples and fewer bits, like sonar or a radio.
    /// </summary>
    /// <param name="groupId">The group.</param>
    /// <param name="wet">How much of it is heard, from 0 to 1.</param>
    /// <param name="rate">The sample rate it is cut down to, in hertz: 4000 to 16000.</param>
    /// <param name="bits">The bits it is cut down to: 4 to 16.</param>
    /// <param name="seconds">How long it takes to get there. Defaults to <c>0</c>, at once.</param>
    [FadeBasicCommand("set sfx group grit")]
    public static void SetSfxGroupGrit(int groupId, float wet, float rate, float bits, float seconds = 0)
    {
#if !BROWSER
        SoLoudAudio.SetGroupFilter(groupId, SoLoudAudio.SLOT_GRIT, SoLoudAudio.WET, System.Math.Clamp(wet, 0, 1), seconds);
        SoLoudAudio.SetGroupFilter(groupId, SoLoudAudio.SLOT_GRIT, SoLoudAudio.GRIT_RATE, System.Math.Clamp(rate, 100, 48000), seconds);
        SoLoudAudio.SetGroupFilter(groupId, SoLoudAudio.SLOT_GRIT, SoLoudAudio.GRIT_BITS, System.Math.Clamp(bits, 1, 16), seconds);
#endif
    }

    /// <summary>
    /// Takes every effect off a group: no wobble, echo, reverb or grit, and the muffle wide open.
    /// </summary>
    /// <param name="groupId">The group.</param>
    /// <param name="seconds">How long it takes. Defaults to <c>0</c>, at once.</param>
    [FadeBasicCommand("set sfx group dry")]
    public static void SetSfxGroupDry(int groupId, float seconds = 0)
    {
#if !BROWSER
        SoLoudAudio.SetGroupFilter(groupId, SoLoudAudio.SLOT_WOBBLE, SoLoudAudio.WET, 0, seconds);
        SoLoudAudio.SetGroupFilter(groupId, SoLoudAudio.SLOT_ECHO, SoLoudAudio.WET, 0, seconds);
        SoLoudAudio.SetGroupFilter(groupId, SoLoudAudio.SLOT_REVERB, SoLoudAudio.WET, 0, seconds);
        SoLoudAudio.SetGroupFilter(groupId, SoLoudAudio.SLOT_GRIT, SoLoudAudio.WET, 0, seconds);
        SoLoudAudio.SetGroupFilter(groupId, SoLoudAudio.SLOT_MUFFLE, SoLoudAudio.MUFFLE_FREQ, 20000, seconds);
#endif
    }
}

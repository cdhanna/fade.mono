"""
Makes two sounds of the quest board (QUESTS 2.0, fish_headers_qboard), out of the bells and recordings that the
game already has. Needs ffmpeg on the path.

    py Tools/qboard_sounds_gen.py               from the Fade.MonoGame folder

It writes these into Assets/Fish/Audio:

    quest-cancel.mp3    a quest is left without being finished: the surf of the board turning over, drawing back,
                        and the three bells of dawn-swell going down instead of up (Chris, 2026-11-16: "a
                        different chord to signal canceled")
    glass-break.mp3     Crystal breaks: a crack, glass falling in little bells that run down and ring on, so that it
                        does not stop short the way that the one ping did (Chris: "too abrupt")

and, into ../quest-sound-samples, takes of each to choose from, over the ambience and the chord at about the
volumes that the game plays them at. the game uses take a of each.
"""
import os
import re
import subprocess

HERE = os.path.dirname(os.path.abspath(__file__))
AUDIO = os.path.join(HERE, "..", "Assets", "Fish", "Audio")
MUSIC = os.path.join(AUDIO, "Music")
SAMPLES = os.path.join(HERE, "..", "..", "quest-sound-samples")
TEMP = os.path.join(SAMPLES, "_temp")
SURF = os.path.join(HERE, "..", "..", "tide-sound-samples", "sources", "baltic-surf.mp3")
ROCKS = os.path.join(AUDIO, "rocks-falling.mp3")
SONAR = os.path.join(AUDIO, "cue-sonar-1.mp3")
AMBIENCE = os.path.join(MUSIC, "loop-ambience.mp3")
PAD = os.path.join(MUSIC, "loop-pad-dm.mp3")
RATE = 44100


def note(name):
    return os.path.join(MUSIC, f"note-{name}.mp3")


def ffmpeg(*args):
    subprocess.run(["ffmpeg", "-hide_banner", "-loglevel", "error", "-y", *args], check=True)


def peak_of(path):
    out = subprocess.run(["ffmpeg", "-hide_banner", "-i", path, "-af", "volumedetect", "-f", "null", "-"],
                         capture_output=True, text=True).stderr
    return float(re.search(r"max_volume: ([-0-9.]+) dB", out).group(1))


def render(path, inputs, graph, peak):
    rough = os.path.join(TEMP, os.path.basename(path) + ".wav")
    args = []
    for one in inputs:
        args += ["-i", one]
    ffmpeg(*args, "-filter_complex", graph, "-map", "[out]", "-ar", str(RATE), "-ac", "2", rough)
    gain = peak - peak_of(rough)
    ffmpeg("-i", rough, "-af", f"volume={gain:.2f}dB", "-ar", str(RATE), "-ac", "2", "-codec:a", "libmp3lame", "-q:a", "3", path)
    print("  " + os.path.relpath(path, os.path.join(HERE, "..", "..")))


# the rush of dawn-swell, the same moment of the surf, and played backwards for a cancel: it draws back
RUSH = ("[0:a]atrim=38.9:40.0,asetpts=PTS-STARTPTS,highpass=f=300,"
        "afade=t=in:st=0:d=0.8:curve=cub,afade=t=out:st=0.82:d=0.28,volume=0.7[rush];")
RUSH_BACK = ("[0:a]atrim=38.9:40.0,asetpts=PTS-STARTPTS,highpass=f=300,lowpass=f=3500,areverse,"
             "afade=t=in:st=0:d=0.25,afade=t=out:st=0.3:d=0.8:curve=cub,volume=0.6[rush];")


def bells(notes, starts, louds, shape=""):
    """the bells, each one [nK], and the labels of them"""
    graph = ""
    labels = ""
    for k, (start, loud) in enumerate(zip(starts, louds)):
        ms = int(start * 1000)
        graph += f"[{k + 1}:a]atrim=0:3.5,{shape}volume={loud},adelay={ms}|{ms}[n{k}];"
        labels += f"[n{k}]"
    return graph, labels


def cancel_take(path, rush, notes, starts, louds, shape="", tail=4.2):
    graph, labels = bells(notes, starts, louds, shape)
    render(path, [SURF] + [note(n) for n in notes],
           rush + graph + f"[rush]{labels}amix=inputs={len(notes) + 1}:normalize=0,"
           f"atrim=0:{tail},afade=t=out:st={tail - 1.4}:d=1.4[out]", -6)


def glass_take(path, notes, starts, louds, crack=True, ping=False, tail=1.8):
    """little bells an octave up, close together and running down, with a short echo so that they ring on"""
    inputs = [ROCKS] + [note(n) for n in notes]
    graph = ("[0:a]silenceremove=start_periods=1:start_threshold=-35dB,highpass=f=2500,atrim=0:0.12,"
             "afade=t=in:st=0:d=0.006,afade=t=out:st=0.03:d=0.09,volume=0.5[crack];")
    labels = "[crack]" if crack else ""
    if not crack:
        graph = "[0:a]anullsink;"
    for k, (start, loud) in enumerate(zip(starts, louds)):
        ms = int(start * 1000)
        graph += (f"[{k + 1}:a]asetrate={RATE}*2,aresample={RATE},atrim=0:1.4,highpass=f=900,"
                  f"afade=t=in:st=0:d=0.004,afade=t=out:st=0.2:d=1.1,volume={loud},adelay={ms}|{ms}[g{k}];")
        labels += f"[g{k}]"
    count = len(notes) + (1 if crack else 0)
    if ping:
        inputs.append(SONAR)
        graph += (f"[{len(notes) + 1}:a]asetrate={RATE}*0.7,aresample={RATE},afade=t=in:st=0:d=0.02,"
                  f"volume=0.35,adelay=20|20[ping];")
        labels += "[ping]"
        count += 1
    graph += (f"{labels}amix=inputs={count}:normalize=0,aecho=0.8:0.6:90|170:0.3|0.18,"
              f"atrim=0:{tail},afade=t=out:st={tail - 0.8}:d=0.8[out]")
    render(path, inputs, graph, -7)


def sample(name, seconds, sound, at, loud):
    out = os.path.join(SAMPLES, name + ".mp3")
    ms = int(at * 1000)
    ffmpeg("-stream_loop", "-1", "-i", AMBIENCE, "-stream_loop", "-1", "-i", PAD, "-i", sound,
           "-filter_complex",
           f"[0:a]volume=0.5,aresample={RATE}[a];[1:a]volume=0.3,aresample={RATE}[p];"
           f"[2:a]volume={loud},adelay={ms}|{ms},aresample={RATE}[s];"
           f"[a][p][s]amix=inputs=3:normalize=0,atrim=0:{seconds},afade=t=out:st={seconds - 0.6}:d=0.6[out]",
           "-map", "[out]", "-t", str(seconds), "-ar", str(RATE), "-ac", "2", "-codec:a", "libmp3lame", "-q:a", "3", out)
    print("  " + os.path.relpath(out, os.path.join(HERE, "..", "..")))


def main():
    os.makedirs(TEMP, exist_ok=True)
    takes = os.path.join(SAMPLES, "takes")
    os.makedirs(takes, exist_ok=True)

    # the swell of the board turning over goes up D minor: d5 f5 a5. a cancel goes back down it.
    cancel = {
        # a: the surf drawing back, and the bells going down, the last one held
        "a-falling": (RUSH_BACK, ["a5", "f5", "d5"], [0.15, 0.36, 0.57], [0.5, 0.5, 0.6], ""),
        # b: the same, landing an octave down on the low bell, which says "no" more
        "b-falling-low": (RUSH_BACK, ["a5", "f5", "d4"], [0.15, 0.36, 0.6], [0.5, 0.5, 0.75], ""),
        # c: softer: only two bells, dull, as though under more water
        "c-two-bells": (RUSH_BACK, ["f5", "d5"], [0.2, 0.5], [0.5, 0.6], "lowpass=f=2400,"),
        # d: the swell the way that it is, with the bells going down, for the moment in it that they come
        "d-swell-falling": (RUSH, ["a5", "f5", "d5"], [0.76, 0.96, 1.16], [0.5, 0.5, 0.55], ""),
    }
    for name, (rush, notes, starts, louds, shape) in cancel.items():
        path = os.path.join(takes, f"cancel-{name}.mp3")
        cancel_take(path, rush, notes, starts, louds, shape)
        sample(f"cancel-{name}", 6, path, 1.0, 0.9)
    flip = os.path.join(AUDIO, "dawn-swell.mp3")
    sample("cancel-0-the-swell-it-was", 6, flip, 1.0, 0.9)

    glass = {
        # a: a crack, and six little bells running down D minor, close together, ringing on
        "a-cascade": (["c6", "a5", "g5", "f5", "e5", "d5"], [0.0, 0.05, 0.11, 0.18, 0.27, 0.38],
                      [0.55, 0.5, 0.45, 0.4, 0.35, 0.3], True, False),
        # b: the same, with the old ping low under it
        "b-cascade-ping": (["c6", "a5", "g5", "f5", "e5", "d5"], [0.0, 0.05, 0.11, 0.18, 0.27, 0.38],
                           [0.5, 0.45, 0.4, 0.35, 0.3, 0.25], True, True),
        # c: no crack, fewer and slower bells: the gentlest
        "c-soft": (["a5", "f5", "d5", "a4"], [0.0, 0.09, 0.2, 0.34], [0.5, 0.42, 0.36, 0.3], False, False),
    }
    for name, (notes, starts, louds, crack, ping) in glass.items():
        path = os.path.join(takes, f"glass-{name}.mp3")
        glass_take(path, notes, starts, louds, crack, ping)
        sample(f"glass-{name}", 4, path, 1.0, 0.8)
    old = os.path.join(TEMP, "old-ping.wav")
    ffmpeg("-i", SONAR, "-af", f"asetrate={RATE}*0.7,aresample={RATE}", old)
    sample("glass-0-the-ping-it-was", 4, old, 1.0, 0.8)

    # the game's are take a
    import shutil
    shutil.copy(os.path.join(takes, "cancel-a-falling.mp3"), os.path.join(AUDIO, "quest-cancel.mp3"))
    shutil.copy(os.path.join(takes, "glass-a-cascade.mp3"), os.path.join(AUDIO, "glass-break.mp3"))
    for left in os.listdir(TEMP):
        os.remove(os.path.join(TEMP, left))
    os.rmdir(TEMP)
    print("the samples are in", os.path.normpath(SAMPLES))


if __name__ == "__main__":
    main()

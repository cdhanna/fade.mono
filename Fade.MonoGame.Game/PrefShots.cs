using System;
using System.Collections.Generic;
using System.IO;
using FadeBasic.Json;

namespace Fade.MonoGame.Core;

/// <summary>
/// The shape of one kept snapshot file: the ranges it covers (first, last, first, last...), and
/// the indexes in them that were set, with their values. An index that is not listed was not set.
/// </summary>
public class PrefShotFile : IJsonable
{
    public int version;
    public int[] ranges = Array.Empty<int>();
    public int[] indexes = Array.Empty<int>();
    public int[] values = Array.Empty<int>();

    public void ProcessJson<T>(ref T op) where T : IJsonOperation
    {
        op.IncludeField(nameof(version), ref version);
        op.IncludeField(nameof(ranges), ref ranges);
        op.IncludeField(nameof(indexes), ref indexes);
        op.IncludeField(nameof(values), ref values);
    }
}

/// <summary>
/// Snapshots: copies of some ranges of the preferences, under a slot number, in named sets. For an
/// undo: a game that keeps its saved game in the preferences can copy it after every move, and put
/// an old copy back. Each set has its own ranges, its own ignored ranges and its own slots, so an
/// undo and, say, a checkpoint never get in each other's way.
///
/// A set is kept in memory only, unless the program asks for it to be kept (`pref snapshots keep`).
/// Then every copy is also a file of its own, in a folder beside the preferences file that is named
/// after it: prefs.json keeps its copies in prefs.prefshots/, as &lt;set&gt;.&lt;slot&gt;.json.
///
/// The program never names a file. The engine makes every name from the set's name, which may only
/// be lower-case letters, digits and _, and the slot, which is a whole number. So keeping copies
/// gives a program no way to read or write anything but its own copies, in that one folder.
/// </summary>
public static class PrefShots
{
    public const string FOLDER_SUFFIX = ".prefshots";
    public const int FILE_VERSION = 1;
    public const int MAX_SLOT = 65535;
    public const int MAX_SETS = 16;
    public const int MAX_NAME = 32;

    private struct Shot
    {
        public int[] values;
        public bool[] taken;
    }

    private class Set
    {
        public string name;
        public readonly List<(int first, int last)> ranges = new();
        public readonly List<(int first, int last)> ignores = new();
        public readonly Dictionary<int, Shot> shots = new();
        public bool keep;

        // the copies as they were when the sandbox went on, or null for a set made inside it
        public Dictionary<int, Shot> sandboxShots;
    }

    private static readonly Dictionary<string, Set> _sets = new();
    private static bool _sandboxed;
    private static bool _reportedFailure;

    /// <summary>
    /// The folder that kept copies go in: beside the preferences file, named after it. A game that
    /// runs on a preferences file of its own (FADE_PREFS_FILE) has a folder of its own too.
    /// </summary>
    public static string FolderPath
    {
        get
        {
            var prefs = PrefsSystem.FilePath;
            var dir = Path.GetDirectoryName(prefs);
            if (string.IsNullOrEmpty(dir)) dir = Environment.CurrentDirectory;
            return Path.Combine(dir, Path.GetFileNameWithoutExtension(prefs) + FOLDER_SUFFIX);
        }
    }

    /// <summary>Forget every set. The files are left alone: a reload of the program must not lose them.</summary>
    public static void Reset()
    {
        _sets.Clear();
        _sandboxed = false;
    }

    // ── Sets ───────────────────────────────────────────────────────────────

    public static bool ValidName(string name)
    {
        if (string.IsNullOrEmpty(name) || name.Length > MAX_NAME) return false;
        foreach (var c in name)
        {
            var ok = (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_';
            if (!ok) return false;
        }
        return true;
    }

    private static Set Find(string name, bool make)
    {
        if (!ValidName(name))
        {
            Report($"\"{name}\" is not a name for a set of snapshots: use 1 to {MAX_NAME} of a-z, 0-9 and _");
            return null;
        }
        if (_sets.TryGetValue(name, out var set)) return set;
        if (!make) return null;
        if (_sets.Count >= MAX_SETS)
        {
            Report($"there can only be {MAX_SETS} sets of snapshots, so \"{name}\" was not made");
            return null;
        }
        set = new Set { name = name };
        _sets[name] = set;
        return set;
    }

    private static bool ValidSlot(int slot)
    {
        if (slot >= 0 && slot <= MAX_SLOT) return true;
        Report($"snapshot slot {slot} is out of range (0 to {MAX_SLOT})");
        return false;
    }

    private static int Length(Set set)
    {
        var n = 0;
        foreach (var r in set.ranges) n += r.last - r.first + 1;
        return n;
    }

    /// <summary>Add a range of indexes, both ends included, to what every copy of a set covers.</summary>
    public static void AddRange(string name, int first, int last)
    {
        var set = Find(name, true);
        if (set == null) return;
        if (first < 0) first = 0;
        if (last > PrefsSystem.MAX_INDEX) last = PrefsSystem.MAX_INDEX;
        if (last < first) return;
        foreach (var r in set.ranges)
        {
            if (r.first == first && r.last == last) return;
        }
        set.ranges.Add((first, last));

        // a copy of other ranges cannot be put back over these, in memory or in a file
        set.shots.Clear();
        if (set.keep) DeleteFiles(set);
    }

    /// <summary>Have <see cref="Same"/> pass over these indexes, both ends included.</summary>
    public static void AddIgnore(string name, int first, int last)
    {
        var set = Find(name, true);
        if (set == null) return;
        if (last < first) return;
        foreach (var r in set.ignores)
        {
            if (r.first == first && r.last == last) return;
        }
        set.ignores.Add((first, last));
    }

    // ── Copies ─────────────────────────────────────────────────────────────

    /// <summary>Copy the set's ranges into a slot, over whatever the slot held, and into its file if the set is kept.</summary>
    public static void Take(string name, int slot)
    {
        var set = Find(name, true);
        if (set == null || !ValidSlot(slot)) return;
        var length = Length(set);
        var shot = new Shot { values = new int[length], taken = new bool[length] };
        var at = 0;
        foreach (var r in set.ranges)
        {
            for (var i = r.first; i <= r.last; i++, at++)
            {
                if (!PrefsSystem.Exists(i)) continue;
                shot.values[at] = PrefsSystem.Get(i, 0);
                shot.taken[at] = true;
            }
        }
        set.shots[slot] = shot;
        if (set.keep) WriteFile(set, slot, shot);
    }

    /// <summary>
    /// Put a slot's copy back: every index of the ranges reads as it did when it was taken, and one
    /// that was not set then is forgotten. The preferences file is written once. False if the slot is empty.
    /// </summary>
    public static bool Restore(string name, int slot)
    {
        var set = Find(name, false);
        if (set == null || !set.shots.TryGetValue(slot, out var shot)) return false;
        PrefsSystem.BeginBatch();
        var at = 0;
        foreach (var r in set.ranges)
        {
            for (var i = r.first; i <= r.last; i++, at++)
            {
                if (shot.taken[at]) PrefsSystem.Set(i, shot.values[at]);
                else PrefsSystem.Unset(i);
            }
        }
        PrefsSystem.EndBatch();
        return true;
    }

    private static bool Ignored(Set set, int index)
    {
        foreach (var r in set.ignores)
        {
            if (index >= r.first && index <= r.last) return true;
        }
        return false;
    }

    /// <summary>True when two slots of a set hold the same copy. An empty slot is the same as nothing else.</summary>
    public static bool Same(string name, int a, int b)
    {
        var set = Find(name, false);
        if (set == null) return false;
        if (!set.shots.TryGetValue(a, out var sa)) return false;
        if (!set.shots.TryGetValue(b, out var sb)) return false;
        if (sa.values.Length != sb.values.Length) return false;
        var at = 0;
        foreach (var r in set.ranges)
        {
            for (var i = r.first; i <= r.last; i++, at++)
            {
                if (set.ignores.Count > 0 && Ignored(set, i)) continue;
                if (sa.taken[at] != sb.taken[at]) return false;
                if (sa.values[at] != sb.values[at]) return false;
            }
        }
        return true;
    }

    public static bool Exists(string name, int slot)
    {
        var set = Find(name, false);
        return set != null && set.shots.ContainsKey(slot);
    }

    public static void Forget(string name, int slot)
    {
        var set = Find(name, false);
        if (set == null) return;
        set.shots.Remove(slot);
        if (set.keep && slot >= 0 && slot <= MAX_SLOT) DeleteFile(set, slot);
    }

    public static void ForgetAll(string name)
    {
        var set = Find(name, false);
        if (set == null) return;
        set.shots.Clear();
        if (set.keep) DeleteFiles(set);
    }

    /// <summary>
    /// Keep a set's copies in files, so they are still there the next time the game runs, or stop.
    /// Turning it on reads the copies that were kept before into the slots that are empty, and writes
    /// the ones in memory. Turning it off deletes the set's files; the copies in memory stay.
    /// Say the set's ranges first: a kept copy of other ranges is thrown away.
    /// </summary>
    public static void Keep(string name, bool on)
    {
        var set = Find(name, true);
        if (set == null) return;
        if (!on)
        {
            if (set.keep) DeleteFiles(set);
            set.keep = false;
            return;
        }
        if (set.keep) return;
        set.keep = true;

        var held = new List<int>(set.shots.Keys);
        LoadFiles(set);
        foreach (var slot in held) WriteFile(set, slot, set.shots[slot]);
    }

    /// <summary>The preferences were cleared: every copy of every set goes, and the folder with them.</summary>
    public static void ForgetEverything()
    {
        foreach (var set in _sets.Values) set.shots.Clear();
        if (_sandboxed) return;
#if !BROWSER
        try
        {
            var folder = FolderPath;
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }
        catch (Exception ex)
        {
            Report($"could not delete {FolderPath}: {ex.Message}");
        }
#endif
    }

    // ── The sandbox ────────────────────────────────────────────────────────
    // While the preferences are sandboxed, no file is written or deleted, and when the sandbox ends
    // every set has the copies it had when it began.

    public static void BeginSandbox()
    {
        if (_sandboxed) return;
        _sandboxed = true;
        foreach (var set in _sets.Values) set.sandboxShots = new Dictionary<int, Shot>(set.shots);
    }

    public static void EndSandbox()
    {
        if (!_sandboxed) return;
        _sandboxed = false;
        foreach (var set in _sets.Values)
        {
            set.shots.Clear();
            if (set.sandboxShots != null)
            {
                foreach (var kv in set.sandboxShots) set.shots[kv.Key] = kv.Value;
            }
            set.sandboxShots = null;
        }
    }

    // ── Files ──────────────────────────────────────────────────────────────

    private static string FileName(Set set, int slot) => $"{set.name}.{slot}.json";

    private static void WriteFile(Set set, int slot, Shot shot)
    {
        if (_sandboxed) return;
#if !BROWSER
        try
        {
            var file = new PrefShotFile { version = FILE_VERSION };
            file.ranges = new int[set.ranges.Count * 2];
            for (var r = 0; r < set.ranges.Count; r++)
            {
                file.ranges[r * 2] = set.ranges[r].first;
                file.ranges[r * 2 + 1] = set.ranges[r].last;
            }
            var count = 0;
            foreach (var t in shot.taken) if (t) count++;
            file.indexes = new int[count];
            file.values = new int[count];
            var n = 0;
            var at = 0;
            foreach (var r in set.ranges)
            {
                for (var i = r.first; i <= r.last; i++, at++)
                {
                    if (!shot.taken[at]) continue;
                    file.indexes[n] = i;
                    file.values[n] = shot.values[at];
                    n++;
                }
            }

            var folder = FolderPath;
            Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, FileName(set, slot));
            var temp = path + ".tmp";
            File.WriteAllText(temp, file.Jsonify());
            File.Move(temp, path, overwrite: true);
        }
        catch (Exception ex)
        {
            Report($"could not keep snapshot {set.name} {slot}: {ex.Message}");
        }
#endif
    }

    private static void DeleteFile(Set set, int slot)
    {
        if (_sandboxed) return;
#if !BROWSER
        try
        {
            var path = Path.Combine(FolderPath, FileName(set, slot));
            if (File.Exists(path)) File.Delete(path);
        }
        catch (Exception ex)
        {
            Report($"could not delete snapshot {set.name} {slot}: {ex.Message}");
        }
#endif
    }

    // the slot of a file of this set, from its name, or -1 for a file that is not one of its copies
    private static int SlotOfFile(Set set, string fileName)
    {
        var prefix = set.name + ".";
        const string suffix = ".json";
        if (!fileName.StartsWith(prefix, StringComparison.Ordinal)) return -1;
        if (!fileName.EndsWith(suffix, StringComparison.Ordinal)) return -1;
        var middle = fileName.Substring(prefix.Length, fileName.Length - prefix.Length - suffix.Length);
        if (middle.Length == 0 || middle.Length > 5) return -1;
        foreach (var c in middle)
        {
            if (c < '0' || c > '9') return -1;
        }
        var slot = int.Parse(middle);
        return slot <= MAX_SLOT ? slot : -1;
    }

    private static void DeleteFiles(Set set)
    {
        if (_sandboxed) return;
#if !BROWSER
        try
        {
            var folder = FolderPath;
            if (!Directory.Exists(folder)) return;
            foreach (var path in Directory.GetFiles(folder, set.name + ".*"))
            {
                var fileName = Path.GetFileName(path);
                var isTemp = fileName.EndsWith(".tmp", StringComparison.Ordinal);
                if (isTemp) fileName = fileName.Substring(0, fileName.Length - 4);
                if (SlotOfFile(set, fileName) < 0) continue;
                File.Delete(path);
            }
        }
        catch (Exception ex)
        {
            Report($"could not delete the snapshots of {set.name}: {ex.Message}");
        }
#endif
    }

    private static void LoadFiles(Set set)
    {
#if !BROWSER
        string[] paths;
        try
        {
            var folder = FolderPath;
            if (!Directory.Exists(folder)) return;
            paths = Directory.GetFiles(folder, set.name + ".*.json");
        }
        catch (Exception ex)
        {
            Report($"could not read the snapshots of {set.name}: {ex.Message}");
            return;
        }

        var length = Length(set);
        foreach (var path in paths)
        {
            var slot = SlotOfFile(set, Path.GetFileName(path));
            if (slot < 0 || set.shots.ContainsKey(slot)) continue;
            try
            {
                var file = JsonableExtensions.FromJson<PrefShotFile>(File.ReadAllText(path));
                if (!Fits(set, file)) continue;
                var shot = new Shot { values = new int[length], taken = new bool[length] };
                for (var n = 0; n < file.indexes.Length; n++)
                {
                    var at = PlaceOf(set, file.indexes[n]);
                    if (at < 0) { shot.taken = null; break; }
                    shot.values[at] = file.values[n];
                    shot.taken[at] = true;
                }
                if (shot.taken == null) continue;
                set.shots[slot] = shot;
            }
            catch (Exception ex)
            {
                // a damaged copy is as good as none. the rest are still read.
                Report($"could not read snapshot {Path.GetFileName(path)}: {ex.Message}");
            }
        }
#endif
    }

    // a kept copy can only be put back if it is of the same ranges that the set covers now
    private static bool Fits(Set set, PrefShotFile file)
    {
        if (file == null || file.version != FILE_VERSION) return false;
        if (file.ranges == null || file.indexes == null || file.values == null) return false;
        if (file.indexes.Length != file.values.Length) return false;
        if (file.ranges.Length != set.ranges.Count * 2) return false;
        for (var r = 0; r < set.ranges.Count; r++)
        {
            if (file.ranges[r * 2] != set.ranges[r].first) return false;
            if (file.ranges[r * 2 + 1] != set.ranges[r].last) return false;
        }
        return true;
    }

    // where an index is in a copy of the set, or -1 if the set does not cover it
    private static int PlaceOf(Set set, int index)
    {
        var at = 0;
        foreach (var r in set.ranges)
        {
            if (index >= r.first && index <= r.last) return at + (index - r.first);
            at += r.last - r.first + 1;
        }
        return -1;
    }

    private static void Report(string message)
    {
        if (_reportedFailure) return;
        _reportedFailure = true;
        Console.Error.WriteLine($"[fade] prefshots: {message}");
    }
}

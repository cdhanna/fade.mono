using System;
using System.IO;
using FadeBasic.Json;

namespace Fade.MonoGame.Core;

/// <summary>
/// The shape of prefs.json. Two arrays of the same length: the value at every index, and
/// whether that index has ever been set.
///
/// Two arrays rather than one because a preference that was set to 0 and a preference that
/// was never set are different things -- `get pref` with a default has to tell them apart --
/// and an array of ints has no way to say "nothing here".
/// </summary>
public class PrefsFile : IJsonable
{
    public int[] values = Array.Empty<int>();
    public int[] taken = Array.Empty<int>();

    public void ProcessJson<T>(ref T op) where T : IJsonOperation
    {
        op.IncludeField(nameof(values), ref values);
        op.IncludeField(nameof(taken), ref taken);
    }
}

/// <summary>
/// Preferences: whole numbers, kept by index, that are still there the next time the game
/// runs. They live in prefs.json in the working directory.
///
/// The file is read once, the first time anything asks, and written again on every change.
/// Writing on every change is deliberate. Preferences change when a player touches a
/// setting, which is rare, and a game has no reliable moment to "save on exit": the window
/// can be closed, or the process killed, without the program hearing about it.
/// </summary>
public static class PrefsSystem
{
    public const string FILE_NAME = "prefs.json";

    /// <summary>
    /// A stray huge index would otherwise grow the arrays, and the file, to match. Nothing
    /// needs this many settings; it is a guard against a mistyped number.
    /// </summary>
    public const int MAX_INDEX = 65535;

    private static int[] _values = Array.Empty<int>();
    private static bool[] _taken = Array.Empty<bool>();
    private static bool _loaded;
    private static bool _reportedFailure;
    private static int _batchDepth;
    private static bool _batchDirty;

    // The sandbox: while it is on, nothing reaches the file, and when it goes off every change
    // made inside it is thrown away. These are the preferences as they were when it went on.
    private static bool _sandboxed;
    private static int[] _sandboxValues = Array.Empty<int>();
    private static bool[] _sandboxTaken = Array.Empty<bool>();

    public static bool IsSandboxed => _sandboxed;

    /// <summary>
    /// The file is prefs.json in the working directory, unless FADE_PREFS_FILE names another
    /// one (a name in the working directory, or a full path). A game can then run on a save of
    /// its own, like a showcase build that must never touch the player's real save.
    /// </summary>
    public static string FilePath
    {
        get
        {
            var name = Environment.GetEnvironmentVariable("FADE_PREFS_FILE");
            if (string.IsNullOrWhiteSpace(name)) name = FILE_NAME;
            return Path.Combine(Environment.CurrentDirectory, name);
        }
    }

    /// <summary>
    /// Forget what is in memory, so that the next use reads the file again. The file itself
    /// is left alone: a reload of the program must not lose the player's settings.
    /// </summary>
    public static void Reset()
    {
        _values = Array.Empty<int>();
        _taken = Array.Empty<bool>();
        _loaded = false;

        // A batch the old program never closed must not swallow the new program's writes.
        _batchDepth = 0;
        _batchDirty = false;

        // Nor may a sandbox it never left.
        _sandboxed = false;
        _sandboxValues = Array.Empty<int>();
        _sandboxTaken = Array.Empty<bool>();

        // Snapshots are the old program's. The new one says again which sets it wants. See PrefShots.
        PrefShots.Reset();
    }

    /// <summary>
    /// From now on, changes are kept in memory only, and <see cref="EndSandbox"/> puts every
    /// preference back to how it is right now. For a game that plays itself (a demo), so that
    /// nothing it does is remembered. A sandbox does not nest: beginning one while in one does nothing.
    /// </summary>
    public static void BeginSandbox()
    {
        if (_sandboxed) return;
        EnsureLoaded();
        _sandboxValues = (int[])_values.Clone();
        _sandboxTaken = (bool[])_taken.Clone();
        _sandboxed = true;
        PrefShots.BeginSandbox();
    }

    /// <summary>Throw away every change made since <see cref="BeginSandbox"/>.</summary>
    public static void EndSandbox()
    {
        if (!_sandboxed) return;
        _values = _sandboxValues;
        _taken = _sandboxTaken;
        _sandboxValues = Array.Empty<int>();
        _sandboxTaken = Array.Empty<bool>();
        _sandboxed = false;

        // a batch that was ended inside the sandbox has nothing left to write
        _batchDirty = false;

        // and the snapshots go back to how they were too
        PrefShots.EndSandbox();
    }

    public static bool IsValidIndex(int index) => index >= 0 && index <= MAX_INDEX;

    public static bool Exists(int index)
    {
        EnsureLoaded();
        return index >= 0 && index < _taken.Length && _taken[index];
    }

    public static int Get(int index, int fallback)
    {
        return Exists(index) ? _values[index] : fallback;
    }

    public static void Set(int index, int value)
    {
        if (!IsValidIndex(index))
        {
            Report($"pref index {index} is out of range (0 to {MAX_INDEX}), so it was not saved");
            return;
        }

        EnsureLoaded();
        if (index >= _values.Length)
        {
            Array.Resize(ref _values, index + 1);
            Array.Resize(ref _taken, index + 1);
        }

        // Nothing changed, so there is nothing to write. A program that sets its
        // preferences every frame would otherwise rewrite the file every frame.
        if (_taken[index] && _values[index] == value) return;

        _values[index] = value;
        _taken[index] = true;
        Save();
    }

    /// <summary>The highest index that is taken, or 0 when none are.</summary>
    public static int HighestTakenIndex()
    {
        EnsureLoaded();
        for (var i = _taken.Length - 1; i >= 0; i--)
        {
            if (_taken[i]) return i;
        }

        return 0;
    }

    /// <summary>
    /// Forget the preferences from <paramref name="first"/> to <paramref name="last"/>, both
    /// included, so they read as never set. The rest are kept, and the file is written once.
    /// </summary>
    public static void Forget(int first, int last)
    {
        EnsureLoaded();
        if (first < 0) first = 0;
        if (last >= _taken.Length) last = _taken.Length - 1;
        var changed = false;
        for (var i = first; i <= last; i++)
        {
            if (!_taken[i]) continue;
            _taken[i] = false;
            _values[i] = 0;
            changed = true;
        }
        if (changed) Save();
    }

    /// <summary>Forget every preference, and delete the file.</summary>
    public static void Clear()
    {
        // inside the sandbox, the file is not ours to delete. the preferences come back when it ends.
        if (_sandboxed)
        {
            _values = Array.Empty<int>();
            _taken = Array.Empty<bool>();
            return;
        }

        _values = Array.Empty<int>();
        _taken = Array.Empty<bool>();
        _loaded = true; // there is nothing to read back

#if !BROWSER || WEB2
        try
        {
            DeleteStored();
        }
        catch (Exception ex)
        {
            Report($"could not delete {FILE_NAME}: {ex.Message}");
        }
#endif

        // the snapshots are copies of preferences that are gone now
        PrefShots.ForgetEverything();
    }

    /// <summary>
    /// Forget one preference, so that it reads as never set, and write the file (or leave it to
    /// the batch). For <see cref="PrefShots"/>, which puts back a copy that did not have it.
    /// </summary>
    internal static void Unset(int index)
    {
        EnsureLoaded();
        if (index < 0 || index >= _taken.Length || !_taken[index]) return;
        _taken[index] = false;
        _values[index] = 0;
        Save();
    }

    private static void EnsureLoaded()
    {
        if (_loaded) return;
        _loaded = true;

#if !BROWSER || WEB2
        try
        {
            var text = ReadStored();
            if (text == null) return;

            var file = JsonableExtensions.FromJson<PrefsFile>(text);
            var values = file.values ?? Array.Empty<int>();
            var taken = file.taken ?? Array.Empty<int>();

            // A file somebody edited by hand might have arrays of different lengths. Only
            // the indexes both arrays cover can be trusted.
            var count = Math.Min(Math.Min(values.Length, taken.Length), MAX_INDEX + 1);
            _values = new int[count];
            _taken = new bool[count];
            for (var i = 0; i < count; i++)
            {
                _values[i] = values[i];
                _taken[i] = taken[i] != 0;
            }
        }
        catch (Exception ex)
        {
            // A damaged file must not stop the game from starting. It starts with no
            // preferences, and the next `set pref` writes a good file over the bad one.
            Report($"could not read {FILE_NAME}, so starting with no preferences: {ex.Message}");
            _values = Array.Empty<int>();
            _taken = Array.Empty<bool>();
        }
#endif
    }

    /// <summary>
    /// Hold off writing the file until the matching <see cref="EndBatch"/>. For a program
    /// that sets many preferences in one go: without this every one of them rewrites the
    /// whole file. Batches nest, and only the outermost end writes.
    /// </summary>
    public static void BeginBatch()
    {
        _batchDepth++;
    }

    public static void EndBatch()
    {
        if (_batchDepth <= 0) return;
        _batchDepth--;
        if (_batchDepth > 0 || !_batchDirty) return;

        _batchDirty = false;
        Save();
    }

    private static void Save()
    {
        if (_sandboxed) return;

        if (_batchDepth > 0)
        {
            _batchDirty = true;
            return;
        }

#if !BROWSER || WEB2
        try
        {
            var file = new PrefsFile
            {
                values = (int[])_values.Clone(),
                taken = new int[_taken.Length]
            };
            for (var i = 0; i < _taken.Length; i++)
            {
                file.taken[i] = _taken[i] ? 1 : 0;
            }

            WriteStored(file.Jsonify());
        }
        catch (Exception ex)
        {
            Report($"could not write {FILE_NAME}: {ex.Message}");
        }
#endif
    }

    // WHERE THE PREFERENCES ARE KEPT. The desktop: prefs.json, in the working directory (FilePath).
    // Web2: the same JSON in the browser's localStorage, under the game's name and the same file
    // name (see BrowserStorage), because the page's files are gone on the next visit. The KNI
    // browser build keeps them for the visit only.
#if WEB2
    private static string StorageKey => BrowserStorage.KeyFor(Path.GetFileName(FilePath));

    private static string ReadStored() => BrowserStorage.Read(StorageKey);

    private static void WriteStored(string json) => BrowserStorage.Write(StorageKey, json);

    private static void DeleteStored() => BrowserStorage.Remove(StorageKey);
#elif !BROWSER
    private static string ReadStored() => File.Exists(FilePath) ? File.ReadAllText(FilePath) : null;

    private static void WriteStored(string json)
    {
        // Written beside the real file and then swapped in, so that a crash or a full
        // disk half way through leaves the old preferences rather than half a file.
        var path = FilePath;
        var temp = path + ".tmp";
        File.WriteAllText(temp, json);
        File.Move(temp, path, overwrite: true);
    }

    private static void DeleteStored()
    {
        if (File.Exists(FilePath)) File.Delete(FilePath);
    }
#endif

    private static void Report(string message)
    {
        // Once. A game that cannot write its preferences (a read-only folder, say) would
        // otherwise say so on every change, forever.
        if (_reportedFailure) return;
        _reportedFailure = true;
        Console.Error.WriteLine($"[fade] prefs: {message}");
    }
}

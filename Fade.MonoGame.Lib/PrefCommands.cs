using Fade.MonoGame.Core;
using FadeBasic.SourceGenerators;

namespace Fade.MonoGame.Lib;

public partial class FadeMonoGameCommands
{
    /// <summary>
    /// <para>Saves a whole number under an index, so that it is still there the next time the game runs.</para>
    /// <para>Read it back with <see cref="GetPref(int)">get pref</see>.</para>
    /// </summary>
    /// <remarks>
    /// Preferences are for the handful of settings a player expects a game to remember: how
    /// loud the sound is, whether it was fullscreen, the last level they picked. Each one is a
    /// whole number kept under an index that you choose.
    ///
    /// They are written to a file called <c>prefs.json</c> in the folder the game is run from,
    /// straight away, every time one changes. There is nothing to save at the end. Setting a
    /// preference to the value it already has does not write anything, so it is safe to call
    /// this every frame.
    ///
    /// Pick your indexes yourself, and keep them the same from one version of the game to the
    /// next, because the index is the only thing that says which setting a saved number is.
    /// Constants are a good way to give them names. Indexes run from <c>0</c> to <c>65535</c>.
    ///
    /// In the browser there is no file to write, so preferences last only until the page is closed.
    /// </remarks>
    /// <example>
    /// Remember a volume setting between runs:
    /// <code>
    /// #constant PREF_VOLUME 1
    ///
    /// ` 10 the first time the game is ever run, and whatever was saved after that
    /// volume = get pref(PREF_VOLUME, 10)
    ///
    /// font 1, "font"
    /// text 1, 470, 200, 1, ""
    ///
    /// do
    ///   IF new upKey() THEN volume = volume + 1
    ///   IF new downKey() THEN volume = volume - 1
    ///
    ///   ` this only writes the file when the number has changed
    ///   set pref PREF_VOLUME, volume
    ///
    ///   set text 1, "volume: " + str$(volume)
    ///   sync
    /// loop
    /// </code>
    /// </example>
    /// <param name="index">Which preference to set, from <c>0</c> to <c>65535</c>.</param>
    /// <param name="value">The number to save.</param>
    /// <seealso cref="GetPref(int)">get pref</seealso>
    /// <seealso cref="PrefExists">pref exists</seealso>
    /// <seealso cref="ClearPrefs">clear prefs</seealso>
    [FadeBasicCommand("set pref")]
    public static void SetPref(int index, int value)
    {
        PrefsSystem.Set(index, value);
    }

    /// <summary>
    /// <para>Returns the number saved under an index by <see cref="SetPref">set pref</see>.</para>
    /// <para>Returns <c>0</c> if nothing has ever been saved there.</para>
    /// </summary>
    /// <remarks>
    /// The number may have been saved by an earlier run of the game. That is the point of a preference.
    ///
    /// When <c>0</c> is not a sensible starting value, give the one you want as a second
    /// number, and that is returned instead for a preference that has never been set. To
    /// find out whether one has been set at all, use <see cref="PrefExists">pref exists</see>.
    /// </remarks>
    /// <example>
    /// Count how many times the game has been run:
    /// <code>
    /// #constant PREF_RUNS 1
    ///
    /// runs = get pref(PREF_RUNS) + 1
    /// set pref PREF_RUNS, runs
    ///
    /// font 1, "font"
    /// text 1, 470, 200, 1, "run number " + str$(runs)
    ///
    /// do
    ///   sync
    /// loop
    /// </code>
    /// </example>
    /// <param name="index">Which preference to read.</param>
    /// <returns>The saved number, or <c>0</c> if there is not one.</returns>
    /// <seealso cref="SetPref">set pref</seealso>
    /// <seealso cref="PrefExists">pref exists</seealso>
    [FadeBasicCommand("get pref")]
    public static int GetPref(int index)
    {
        return PrefsSystem.Get(index, 0);
    }

    /// <summary>
    /// <para>Returns the number saved under an index by <see cref="SetPref">set pref</see>,
    /// or a number of your choosing if nothing has ever been saved there.</para>
    /// </summary>
    /// <remarks>
    /// This is the one to use for a setting whose starting value is not <c>0</c>, like a
    /// volume that starts at full. The default is only returned; it is not saved. Reading a
    /// preference never changes it.
    /// </remarks>
    /// <example>
    /// A volume that starts at 10 until the player changes it:
    /// <code>
    /// #constant PREF_VOLUME 1
    ///
    /// volume = get pref(PREF_VOLUME, 10)
    ///
    /// font 1, "font"
    /// text 1, 470, 200, 1, "volume: " + str$(volume)
    ///
    /// do
    ///   sync
    /// loop
    /// </code>
    /// </example>
    /// <param name="index">Which preference to read.</param>
    /// <param name="defaultValue">What to return if the preference has never been set.</param>
    /// <returns>The saved number, or <paramref name="defaultValue"/> if there is not one.</returns>
    /// <seealso cref="SetPref">set pref</seealso>
    /// <seealso cref="PrefExists">pref exists</seealso>
    [FadeBasicCommand("get pref")]
    public static int GetPref(int index, int defaultValue)
    {
        return PrefsSystem.Get(index, defaultValue);
    }

    /// <summary>
    /// <para>Checks whether a number has been saved under an index.</para>
    /// <para>Returns <c>1</c> if it has, and <c>0</c> if the index is free.</para>
    /// </summary>
    /// <remarks>
    /// A preference that was set to <c>0</c> exists. This is how to tell that apart from a
    /// preference that has never been set, which <see cref="GetPref(int)">get pref</see>
    /// also reports as <c>0</c>.
    /// </remarks>
    /// <example>
    /// Show a welcome the first time the game is ever run:
    /// <code>
    /// #constant PREF_SEEN_WELCOME 1
    ///
    /// font 1, "font"
    /// IF pref exists(PREF_SEEN_WELCOME)
    ///   text 1, 470, 200, 1, "welcome back"
    /// ELSE
    ///   text 1, 470, 200, 1, "hello, this is your first time here"
    ///   set pref PREF_SEEN_WELCOME, 1
    /// ENDIF
    ///
    /// do
    ///   sync
    /// loop
    /// </code>
    /// </example>
    /// <param name="index">Which preference to check.</param>
    /// <returns><c>1</c> if a number has been saved there, <c>0</c> if not.</returns>
    /// <seealso cref="SetPref">set pref</seealso>
    /// <seealso cref="GetFreePrefNextId">free pref id</seealso>
    [FadeBasicCommand("pref exists")]
    public static int PrefExists(int index)
    {
        return PrefsSystem.Exists(index) ? 1 : 0;
    }

    /// <summary>
    /// <para>Holds off writing the preferences file until <see cref="EndPrefBatch">end pref batch</see>.</para>
    /// <para>Use it around a run of <see cref="SetPref">set pref</see> calls, so that the file is written once instead of once for each.</para>
    /// </summary>
    /// <remarks>
    /// Every <see cref="SetPref">set pref</see> that changes something writes the whole file
    /// again. That is fine for one setting, and slow for hundreds, like saving every square
    /// of a board. Between this and <see cref="EndPrefBatch">end pref batch</see> the
    /// changes are only kept in memory, and <see cref="GetPref(int)">get pref</see> sees
    /// them straight away.
    ///
    /// Always end a batch that you begin. Until it is ended nothing reaches the file, so a
    /// game that is closed in the middle of one loses those changes.
    /// </remarks>
    /// <example>
    /// Save a hundred numbers with one write:
    /// <code>
    /// begin pref batch
    /// FOR i = 0 TO 99
    ///   set pref 100 + i, i * 2
    /// NEXT
    /// end pref batch
    ///
    /// font 1, "font"
    /// text 1, 470, 200, 1, "saved. number 50 is " + str$(get pref(150))
    ///
    /// do
    ///   sync
    /// loop
    /// </code>
    /// </example>
    /// <seealso cref="EndPrefBatch">end pref batch</seealso>
    /// <seealso cref="SetPref">set pref</seealso>
    [FadeBasicCommand("begin pref batch")]
    public static void BeginPrefBatch()
    {
        PrefsSystem.BeginBatch();
    }

    /// <summary>
    /// <para>Ends a batch started by <see cref="BeginPrefBatch">begin pref batch</see>, and writes the preferences file if anything changed.</para>
    /// </summary>
    /// <remarks>
    /// Batches can be inside one another, and only the end of the outermost one writes the
    /// file. Ending a batch that was never begun does nothing.
    /// </remarks>
    /// <example>
    /// Save two settings with one write:
    /// <code>
    /// begin pref batch
    /// set pref 1, 7
    /// set pref 2, 3
    /// end pref batch
    ///
    /// do
    ///   sync
    /// loop
    /// </code>
    /// </example>
    /// <seealso cref="BeginPrefBatch">begin pref batch</seealso>
    /// <seealso cref="SetPref">set pref</seealso>
    [FadeBasicCommand("end pref batch")]
    public static void EndPrefBatch()
    {
        PrefsSystem.EndBatch();
    }

    /// <summary>
    /// <para>From now on, <see cref="SetPref">set pref</see> only changes the preferences in memory, and never the file.</para>
    /// <para><see cref="EndPrefSandbox">end pref sandbox</see> puts every preference back the way it was when this was called.</para>
    /// </summary>
    /// <remarks>
    /// This is for a game that plays by itself, like the demo that a title screen shows when
    /// nobody is at the controls. Anything it saves along the way can be read back while it
    /// plays, and is all forgotten when it is over, so the player's own preferences and saved
    /// game are never touched.
    ///
    /// A sandbox does not nest. Beginning one while in one does nothing, and the first end
    /// leaves it.
    /// </remarks>
    /// <example>
    /// A change made in the sandbox is gone afterwards:
    /// <code>
    /// set pref 1, 5
    /// begin pref sandbox
    /// set pref 1, 9
    /// end pref sandbox
    ///
    /// font 1, "font"
    /// text 1, 470, 200, 1, "number 1 is " + str$(get pref(1))
    ///
    /// do
    ///   sync
    /// loop
    /// </code>
    /// </example>
    /// <seealso cref="EndPrefSandbox">end pref sandbox</seealso>
    /// <seealso cref="SetPref">set pref</seealso>
    [FadeBasicCommand("begin pref sandbox")]
    public static void BeginPrefSandbox()
    {
        PrefsSystem.BeginSandbox();
    }

    /// <summary>
    /// <para>Leaves the sandbox that <see cref="BeginPrefSandbox">begin pref sandbox</see> started, and throws away every change made in it.</para>
    /// </summary>
    /// <remarks>
    /// Leaving a sandbox that was never begun does nothing.
    /// </remarks>
    /// <example>
    /// <code>
    /// begin pref sandbox
    /// set pref 1, 9
    /// end pref sandbox
    ///
    /// do
    ///   sync
    /// loop
    /// </code>
    /// </example>
    /// <seealso cref="BeginPrefSandbox">begin pref sandbox</seealso>
    [FadeBasicCommand("end pref sandbox")]
    public static void EndPrefSandbox()
    {
        PrefsSystem.EndSandbox();
    }

    /// <summary>
    /// <para>Forgets every preference, and deletes the file they are saved in.</para>
    /// </summary>
    /// <remarks>
    /// After this, every preference reads as if it had never been set. The next
    /// <see cref="SetPref">set pref</see> starts a new file. This is what a "reset to
    /// defaults" button calls, and it is handy while you are testing what a brand new
    /// player sees.
    /// </remarks>
    /// <example>
    /// Wipe the saved settings when a key is pressed:
    /// <code>
    /// #constant PREF_VOLUME 1
    ///
    /// font 1, "font"
    /// text 1, 470, 200, 1, ""
    ///
    /// do
    ///   IF new spaceKey() THEN clear prefs
    ///   set text 1, "volume: " + str$(get pref(PREF_VOLUME, 10))
    ///   sync
    /// loop
    /// </code>
    /// </example>
    /// <seealso cref="SetPref">set pref</seealso>
    /// <seealso cref="PrefExists">pref exists</seealso>
    [FadeBasicCommand("clear prefs")]
    public static void ClearPrefs()
    {
        PrefsSystem.Clear();
    }

    /// <summary>
    /// <para>Forgets the preferences from one index to another, both included, and keeps the rest.</para>
    /// </summary>
    /// <remarks>
    /// A forgotten preference reads as if it had never been set, so <see cref="GetPref(int, int)">get pref</see>
    /// gives its default again and <see cref="PrefExists">pref exists</see> says <c>0</c>. The file is
    /// written once, whatever the size of the range. To forget everything, use
    /// <see cref="ClearPrefs">clear prefs</see>.
    /// </remarks>
    /// <example>
    /// Forget the progress kept from 100 on, and keep the settings below it:
    /// <code>
    /// forget prefs 100, 65535
    ///
    /// do
    ///   sync
    /// loop
    /// </code>
    /// </example>
    /// <param name="first">The first index to forget.</param>
    /// <param name="last">The last index to forget.</param>
    /// <seealso cref="ClearPrefs">clear prefs</seealso>
    [FadeBasicCommand("forget prefs")]
    public static void ForgetPrefs(int first, int last)
    {
        PrefsSystem.Forget(first, last);
    }

    /// <summary>
    /// <para>Adds a range of preference indexes, both ends included, to what every snapshot of a set copies.</para>
    /// <para>Say which ranges once, before the first <see cref="TakePrefSnapshot">take pref snapshot</see>.</para>
    /// </summary>
    /// <remarks>
    /// A snapshot is a copy of some of the preferences. It is for an undo: a game that saves the game
    /// in progress into the preferences can take a snapshot after every move, and put an old one back
    /// with <see cref="RestorePrefSnapshot">restore pref snapshot</see>.
    ///
    /// Snapshots come in sets, named by you: each set has its own ranges and its own slots, so an undo
    /// and a checkpoint, say, never get in each other's way. A name is 1 to 32 of a-z, 0-9 and _.
    /// The first command that names a set makes it. There can be 16 sets.
    ///
    /// Adding a range throws away the set's snapshots that were taken before, since they do not cover
    /// it. Adding the same range twice does nothing.
    /// </remarks>
    /// <example>
    /// The game in progress is kept from 100 to 199:
    /// <code>
    /// pref snapshot range "undo", 100, 199
    ///
    /// do
    ///   sync
    /// loop
    /// </code>
    /// </example>
    /// <param name="set">The name of the set.</param>
    /// <param name="first">The first index to copy.</param>
    /// <param name="last">The last index to copy.</param>
    /// <seealso cref="TakePrefSnapshot">take pref snapshot</seealso>
    /// <seealso cref="KeepPrefSnapshots">pref snapshots keep</seealso>
    [FadeBasicCommand("pref snapshot range")]
    public static void PrefSnapshotRange(string set, int first, int last)
    {
        PrefShots.AddRange(set, first, last);
    }

    /// <summary>
    /// <para>Has <see cref="PrefSnapshotsSame">pref snapshots same</see> pass over a range of indexes of a set, both ends included.</para>
    /// <para>The snapshots still copy those indexes, and still put them back.</para>
    /// </summary>
    /// <remarks>
    /// For numbers that change on their own, without the player doing anything, like where something
    /// drifting in the background is. Comparing them would make every snapshot look new.
    /// </remarks>
    /// <example>
    /// Where the clouds are is kept with the game, but is not a change to it:
    /// <code>
    /// pref snapshot range "undo", 100, 199
    /// pref snapshot ignore "undo", 150, 159
    ///
    /// do
    ///   sync
    /// loop
    /// </code>
    /// </example>
    /// <param name="set">The name of the set.</param>
    /// <param name="first">The first index to pass over.</param>
    /// <param name="last">The last index to pass over.</param>
    /// <seealso cref="PrefSnapshotsSame">pref snapshots same</seealso>
    [FadeBasicCommand("pref snapshot ignore")]
    public static void PrefSnapshotIgnore(string set, int first, int last)
    {
        PrefShots.AddIgnore(set, first, last);
    }

    /// <summary>
    /// <para>Keeps a set's snapshots in files, so that they are still there the next time the game runs.</para>
    /// <para><c>1</c> turns it on, and <c>0</c> turns it off and deletes the set's files.</para>
    /// </summary>
    /// <remarks>
    /// Without this, snapshots are in memory only, and are gone when the game closes.
    ///
    /// Turning it on reads the snapshots that were kept before into the slots that are empty. Say the
    /// set's ranges first: a kept snapshot of other ranges is thrown away. After that, every
    /// <see cref="TakePrefSnapshot">take pref snapshot</see> writes the snapshot's file too, and
    /// <see cref="ForgetPrefSnapshot">forget pref snapshot</see> deletes it.
    ///
    /// The files are in a folder beside the preferences file, named after it: prefs.json keeps them
    /// in prefs.prefshots, one file for each snapshot. The engine names every file itself, from the
    /// set and the slot, so this never reads or writes anything else. Nothing is written while the
    /// preferences are sandboxed, and <see cref="ClearPrefs">clear prefs</see> deletes the folder.
    /// </remarks>
    /// <example>
    /// An undo that is still there after a restart:
    /// <code>
    /// pref snapshot range "undo", 100, 199
    /// pref snapshots keep "undo", 1
    /// text 1, 470, 200, 1, "kept from last time: " + str$(pref snapshot exists("undo", 0))
    ///
    /// do
    ///   sync
    /// loop
    /// </code>
    /// </example>
    /// <param name="set">The name of the set.</param>
    /// <param name="on"><c>1</c> to keep its snapshots in files, <c>0</c> to stop.</param>
    /// <seealso cref="PrefSnapshotRange">pref snapshot range</seealso>
    /// <seealso cref="PrefSnapshotExists">pref snapshot exists</seealso>
    [FadeBasicCommand("pref snapshots keep")]
    public static void KeepPrefSnapshots(string set, int on)
    {
        PrefShots.Keep(set, on != 0);
    }

    /// <summary>
    /// <para>Copies the ranges of a set into one of its slots.</para>
    /// <para>Whatever the slot held before is replaced.</para>
    /// </summary>
    /// <remarks>
    /// The copy is in memory, and in a file too when the set is kept (<see cref="KeepPrefSnapshots">pref snapshots keep</see>).
    /// Slots are whole numbers from 0 to 65535, that you choose.
    /// </remarks>
    /// <example>
    /// Take a copy, change a preference, and put the copy back:
    /// <code>
    /// pref snapshot range "undo", 100, 199
    /// set pref 100, 5
    /// take pref snapshot "undo", 0
    /// set pref 100, 9
    /// restore pref snapshot "undo", 0
    ///
    /// font 1, "font"
    /// text 1, 470, 200, 1, "it is " + str$(get pref(100))
    ///
    /// do
    ///   sync
    /// loop
    /// </code>
    /// </example>
    /// <param name="set">The name of the set.</param>
    /// <param name="slot">Which slot to copy into.</param>
    /// <seealso cref="RestorePrefSnapshot">restore pref snapshot</seealso>
    /// <seealso cref="PrefSnapshotsSame">pref snapshots same</seealso>
    [FadeBasicCommand("take pref snapshot")]
    public static void TakePrefSnapshot(string set, int slot)
    {
        PrefShots.Take(set, slot);
    }

    /// <summary>
    /// <para>Puts the copy in a slot of a set back, so that its ranges read as they did when it was taken.</para>
    /// <para>Returns <c>1</c> if it did, and <c>0</c> if the slot is empty.</para>
    /// </summary>
    /// <remarks>
    /// A preference in the ranges that was not set when the copy was taken is forgotten. The
    /// preferences outside the ranges are left alone. The preferences file is written once.
    /// </remarks>
    /// <example>
    /// <code>
    /// pref snapshot range "undo", 100, 199
    /// take pref snapshot "undo", 0
    /// set pref 150, 3
    /// restore pref snapshot "undo", 0
    ///
    /// font 1, "font"
    /// text 1, 470, 200, 1, "set again: " + str$(pref exists(150))
    ///
    /// do
    ///   sync
    /// loop
    /// </code>
    /// </example>
    /// <param name="set">The name of the set.</param>
    /// <param name="slot">Which slot to put back.</param>
    /// <returns><c>1</c> if the slot had a copy, <c>0</c> if not.</returns>
    /// <seealso cref="TakePrefSnapshot">take pref snapshot</seealso>
    [FadeBasicCommand("restore pref snapshot")]
    public static int RestorePrefSnapshot(string set, int slot)
    {
        return PrefShots.Restore(set, slot) ? 1 : 0;
    }

    /// <summary>
    /// <para>Checks whether two slots of a set hold the same copy.</para>
    /// <para>Returns <c>1</c> if they do, and <c>0</c> if they differ or either is empty.</para>
    /// </summary>
    /// <remarks>
    /// An undo uses this to tell a move that changed nothing from one that did, so that it does
    /// not keep two copies of the same thing.
    /// </remarks>
    /// <example>
    /// <code>
    /// pref snapshot range "undo", 100, 199
    /// take pref snapshot "undo", 0
    /// take pref snapshot "undo", 1
    ///
    /// font 1, "font"
    /// text 1, 470, 200, 1, "same: " + str$(pref snapshots same("undo", 0, 1))
    ///
    /// do
    ///   sync
    /// loop
    /// </code>
    /// </example>
    /// <param name="set">The name of the set.</param>
    /// <param name="slotA">One slot.</param>
    /// <param name="slotB">The other slot.</param>
    /// <returns><c>1</c> if they hold the same copy, <c>0</c> if not.</returns>
    /// <seealso cref="TakePrefSnapshot">take pref snapshot</seealso>
    [FadeBasicCommand("pref snapshots same")]
    public static int PrefSnapshotsSame(string set, int slotA, int slotB)
    {
        return PrefShots.Same(set, slotA, slotB) ? 1 : 0;
    }

    /// <summary>
    /// <para>Checks whether a slot of a set holds a copy.</para>
    /// <para>Returns <c>1</c> if it does, and <c>0</c> if it is empty.</para>
    /// </summary>
    /// <remarks>
    /// For a set that is kept (<see cref="KeepPrefSnapshots">pref snapshots keep</see>), to see which
    /// copies came back from the last time the game ran.
    /// </remarks>
    /// <example>
    /// <code>
    /// pref snapshot range "undo", 100, 199
    /// take pref snapshot "undo", 3
    ///
    /// font 1, "font"
    /// text 1, 470, 200, 1, "slot 3: " + str$(pref snapshot exists("undo", 3))
    ///
    /// do
    ///   sync
    /// loop
    /// </code>
    /// </example>
    /// <param name="set">The name of the set.</param>
    /// <param name="slot">Which slot to look at.</param>
    /// <returns><c>1</c> if the slot holds a copy, <c>0</c> if not.</returns>
    /// <seealso cref="TakePrefSnapshot">take pref snapshot</seealso>
    [FadeBasicCommand("pref snapshot exists")]
    public static int PrefSnapshotExists(string set, int slot)
    {
        return PrefShots.Exists(set, slot) ? 1 : 0;
    }

    /// <summary>
    /// <para>Throws away the copy in one slot of a set, and its file if the set is kept.</para>
    /// </summary>
    /// <example>
    /// <code>
    /// pref snapshot range "undo", 100, 199
    /// take pref snapshot "undo", 0
    /// forget pref snapshot "undo", 0
    ///
    /// do
    ///   sync
    /// loop
    /// </code>
    /// </example>
    /// <param name="set">The name of the set.</param>
    /// <param name="slot">Which slot to empty.</param>
    /// <seealso cref="ForgetPrefSnapshots">forget pref snapshots</seealso>
    [FadeBasicCommand("forget pref snapshot")]
    public static void ForgetPrefSnapshot(string set, int slot)
    {
        PrefShots.Forget(set, slot);
    }

    /// <summary>
    /// <para>Throws away every snapshot of a set, and their files if the set is kept. The ranges are kept.</para>
    /// </summary>
    /// <example>
    /// A new game has nothing to undo:
    /// <code>
    /// pref snapshot range "undo", 100, 199
    /// take pref snapshot "undo", 0
    /// forget pref snapshots "undo"
    ///
    /// do
    ///   sync
    /// loop
    /// </code>
    /// </example>
    /// <param name="set">The name of the set.</param>
    /// <seealso cref="ForgetPrefSnapshot">forget pref snapshot</seealso>
    [FadeBasicCommand("forget pref snapshots")]
    public static void ForgetPrefSnapshots(string set)
    {
        PrefShots.ForgetAll(set);
    }

    /// <summary>
    /// <para>Returns the next preference index that is not taken, without taking it.</para>
    /// <para>That is one more than the highest index that has a number saved under it.</para>
    /// </summary>
    /// <remarks>
    /// Be careful with this for settings. Preferences are remembered between runs, so an
    /// index that was free last time is taken this time, and asking again gives a different
    /// answer. A setting that has to be read back next run needs an index you chose
    /// yourself and wrote into the program.
    ///
    /// This is for things that are added to over time, like a list of scores, where each
    /// new one just needs somewhere of its own to go.
    /// </remarks>
    /// <example>
    /// Show where the next new preference would go:
    /// <code>
    /// nextIndex = free pref id(nextIndex)
    ///
    /// font 1, "font"
    /// text 1, 470, 200, 1, "next free index: " + str$(nextIndex)
    ///
    /// do
    ///   sync
    /// loop
    /// </code>
    /// </example>
    /// <param name="index">Receives the next free preference index.</param>
    /// <returns>The next free preference index.</returns>
    /// <seealso cref="ReservePrefNextId">reserve pref id</seealso>
    /// <seealso cref="PrefExists">pref exists</seealso>
    [FadeBasicCommand("free pref id")]
    public static int GetFreePrefNextId(ref int index)
    {
        index = PrefsSystem.HighestTakenIndex() + 1;
        return index;
    }

    /// <summary>
    /// <para>Takes the next free preference index, by saving a <c>0</c> under it.</para>
    /// </summary>
    /// <remarks>
    /// The index is taken for good, not just for this run: it is saved like any other
    /// preference, and is still taken the next time the game starts. So every run that
    /// calls this takes a new index. See <see cref="GetFreePrefNextId">free pref id</see>
    /// for why that makes it the wrong tool for ordinary settings.
    /// </remarks>
    /// <example>
    /// Keep every score that has ever been made, each under its own index:
    /// <code>
    /// score = 1200
    ///
    /// slot = reserve pref id(slot)
    /// set pref slot, score
    ///
    /// font 1, "font"
    /// text 1, 470, 200, 1, "saved under index " + str$(slot)
    ///
    /// do
    ///   sync
    /// loop
    /// </code>
    /// </example>
    /// <param name="index">Receives the preference index that was taken.</param>
    /// <returns>The preference index that was taken.</returns>
    /// <seealso cref="GetFreePrefNextId">free pref id</seealso>
    /// <seealso cref="SetPref">set pref</seealso>
    [FadeBasicCommand("reserve pref id")]
    public static int ReservePrefNextId(ref int index)
    {
        GetFreePrefNextId(ref index);
        PrefsSystem.Set(index, 0);
        return index;
    }
}

using System;
using FadeBasic.SourceGenerators;

namespace Fade.MonoGame.Lib;

public partial class FadeMonoGameCommands
{
    /// <summary>
    /// <para>Returns the value of an environment variable, as text.</para>
    /// <para>Returns an empty string when the variable is not set.</para>
    /// </summary>
    /// <remarks>
    /// Environment variables are settings handed to a program from outside it, by whatever
    /// launched it. They are a good way to change how a game starts without changing the game:
    /// skipping an intro while you are working on it, say, or picking a level to start on.
    ///
    /// If all you need to know is whether a switch is turned on, use
    /// <see cref="IsEnvSet">is env set</see> instead.
    ///
    /// The browser has no environment variables, so there this always returns an empty string.
    /// </remarks>
    /// <example>
    /// Start on a level named from outside the game:
    /// <code>
    /// level$ = env$("START_LEVEL")
    ///
    /// font 1, "font"
    /// text 1, 470, 200, 1, "level: " + level$
    ///
    /// do
    ///   sync
    /// loop
    /// </code>
    /// </example>
    /// <param name="name">The name of the environment variable.</param>
    /// <returns>The value of the variable, or an empty string if it is not set.</returns>
    /// <seealso cref="IsEnvSet">is env set</seealso>
    [FadeBasicCommand("env$")]
    public static string GetEnv(string name)
    {
        if (string.IsNullOrEmpty(name)) return "";
        return Environment.GetEnvironmentVariable(name) ?? "";
    }

    /// <summary>
    /// <para>Checks whether an environment variable is turned on.</para>
    /// <para>Returns <c>1</c> when the variable is set to anything other than nothing,
    /// <c>0</c>, <c>false</c>, <c>no</c> or <c>off</c>.</para>
    /// </summary>
    /// <remarks>
    /// This is the easy way to add a switch to a game that is flipped from outside it.
    /// A variable that is missing counts as off, so the game behaves normally for anybody
    /// who has not set it.
    ///
    /// Use <see cref="GetEnv">env$</see> when you need the value itself.
    /// </remarks>
    /// <example>
    /// Skip the intro when a variable is set:
    /// <code>
    /// font 1, "font"
    ///
    /// IF is env set("SKIP_INTRO")
    ///   text 1, 470, 200, 1, "straight to the game"
    /// ELSE
    ///   text 1, 470, 200, 1, "the intro goes here"
    /// ENDIF
    ///
    /// do
    ///   sync
    /// loop
    /// </code>
    /// </example>
    /// <param name="name">The name of the environment variable.</param>
    /// <returns><c>1</c> if the variable is turned on, <c>0</c> if it is off or missing.</returns>
    /// <seealso cref="GetEnv">env$</seealso>
    [FadeBasicCommand("is env set")]
    public static int IsEnvSet(string name)
    {
        var value = GetEnv(name).Trim();
        if (value.Length == 0) return 0;

        switch (value.ToLowerInvariant())
        {
            case "0":
            case "false":
            case "no":
            case "off":
                return 0;
            default:
                return 1;
        }
    }

    /// <summary>
    /// <para>Returns <c>1</c> when the game was started with this word on its command line.</para>
    /// <para><c>-name</c>, <c>--name</c> and <c>name</c> all count, in any case.</para>
    /// </summary>
    /// <remarks>
    /// The command line is the list of words handed to the game when it starts: a shortcut can
    /// add them, and so can the launch options of a game on Steam (right-click the game,
    /// Properties, Launch Options). That works on every computer, which environment variables
    /// set from Steam do not: on Windows, Steam's launch options cannot set one.
    ///
    /// The browser has no command line, so there this always returns <c>0</c>.
    /// </remarks>
    /// <example>
    /// Say so when the game is started with <c>-cheats</c>:
    /// <code>
    /// font 1, "font"
    ///
    /// IF is launch arg set("cheats")
    ///   text 1, 470, 200, 1, "cheats are on"
    /// ENDIF
    ///
    /// do
    ///   sync
    /// loop
    /// </code>
    /// </example>
    /// <param name="name">The word, without the dashes.</param>
    /// <returns><c>1</c> if the game was started with it, <c>0</c> if not.</returns>
    /// <seealso cref="IsEnvSet">is env set</seealso>
    [FadeBasicCommand("is launch arg set")]
    public static int IsLaunchArgSet(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return 0;
        var want = name.Trim().TrimStart('-');
        try
        {
            var args = Environment.GetCommandLineArgs();
            for (var i = 1; i < args.Length; i++)
            {
                var arg = args[i].Trim().TrimStart('-');
                if (string.Equals(arg, want, StringComparison.OrdinalIgnoreCase)) return 1;
            }
        }
        catch (Exception)
        {
            // the browser has no command line
        }
        return 0;
    }

    /// <summary>
    /// <para>Sets an environment variable for the rest of this run of the game.</para>
    /// <para>An empty value removes the variable.</para>
    /// </summary>
    /// <remarks>
    /// The variable lasts until the game closes. It is not written anywhere, and nothing outside
    /// the game sees it. It does last through <c>restart program</c>, so it is a way for a program
    /// to leave a note for its own next start.
    ///
    /// The browser has no environment variables, so there this does nothing.
    /// </remarks>
    /// <example>
    /// Restart, and skip the intro the second time:
    /// <code>
    /// IF is env set("SKIP_INTRO") = 0
    ///   set env "SKIP_INTRO", "1"
    ///   restarting = restart program()
    /// ENDIF
    ///
    /// do
    ///   sync
    /// loop
    /// </code>
    /// </example>
    /// <param name="name">The name of the environment variable.</param>
    /// <param name="value">Its new value, or an empty string to remove it.</param>
    /// <seealso cref="GetEnv">env$</seealso>
    /// <seealso cref="IsEnvSet">is env set</seealso>
    [FadeBasicCommand("set env")]
    public static void SetEnv(string name, string value)
    {
        if (string.IsNullOrEmpty(name)) return;
        try
        {
            Environment.SetEnvironmentVariable(name, string.IsNullOrEmpty(value) ? null : value);
        }
        catch (Exception)
        {
            // the browser, or a name the OS refuses. nothing to do.
        }
    }

    /// <summary>
    /// <para>Returns the hour of the day on the player's clock, from <c>0</c> to <c>23</c>.</para>
    /// <para><c>0</c> is midnight, <c>12</c> is noon, and <c>18</c> is six in the evening.</para>
    /// </summary>
    /// <remarks>
    /// This is the time where the player is, by the clock of the computer the game is running
    /// on. It is a good way to make a game feel like it knows what time it is: a title screen
    /// that is sunny in the day and dark at night, say.
    ///
    /// It is not for measuring how long something took. Use <see cref="GameTime">game ms</see>
    /// for that.
    /// </remarks>
    /// <example>
    /// Say good evening when it is the evening:
    /// <code>
    /// font 1, "font"
    ///
    /// IF clock hour() >= 17
    ///   text 1, 470, 200, 1, "good evening"
    /// ELSE
    ///   text 1, 470, 200, 1, "hello"
    /// ENDIF
    ///
    /// do
    ///   sync
    /// loop
    /// </code>
    /// </example>
    /// <returns>The hour of the day, from <c>0</c> to <c>23</c>.</returns>
    /// <seealso cref="GameTime">game ms</seealso>
    [FadeBasicCommand("clock hour")]
    public static int GetClockHour()
    {
        return DateTime.Now.Hour;
    }
}

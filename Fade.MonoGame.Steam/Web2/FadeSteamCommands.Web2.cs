#if WEB2
using FadeBasic.SourceGenerators;

namespace Fade.MonoGame.Steam;

/// <summary>
/// THE WEB2 BUILD HAS NO STEAM. This file takes the place of every other .cs in this project
/// there (see Fade.MonoGame.Steam.csproj): no Facepunch.Steamworks, no SteamSystem, no native
/// steam_api. The game's program still calls the Steam commands, and Fade has no conditional
/// compilation, so each one is here with the same name and signature, giving the answer the real
/// one gives when Steam is not running: 0, an empty string, or nothing at all.
///
/// The game is expected to leave the Steam features out on the web (fish checks FISH_WEB); these
/// are only so the same program compiles. A command added to the real files and used by a game
/// must be added here too, or the Web2 build of that game fails at its Fade compile.
/// </summary>
public partial class FadeSteamCommands
{
    const string WebError = "Steam is not part of the web build.";

    [FadeBasicCommand("steam avatar")]
    public static int LoadSteamAvatar(int textureId, string userId) => 0;

    [FadeBasicCommand("steam available")]
    public static int IsSteamAvailable() => 0;

    [FadeBasicCommand("steam error$")]
    public static string GetSteamError() => WebError;

    [FadeBasicCommand("steam app id")]
    public static int GetSteamAppId() => 0;

    [FadeBasicCommand("steam user name$")]
    public static string GetSteamUserName() => "";

    [FadeBasicCommand("steam user id$")]
    public static string GetSteamUserId() => "";

    [FadeBasicCommand("steam language$")]
    public static string GetSteamLanguage() => "";

    [FadeBasicCommand("is steam deck")]
    public static int IsSteamDeck() => 0;

    [FadeBasicCommand("steam overlay enabled")]
    public static int IsSteamOverlayEnabled() => 0;

    [FadeBasicCommand("steam overlay open")]
    public static int IsSteamOverlayOpen() => 0;

    [FadeBasicCommand("open steam overlay")]
    public static void OpenSteamOverlay(string page) { }

    [FadeBasicCommand("open steam overlay url")]
    public static void OpenSteamOverlayUrl(string url) { }

    [FadeBasicCommand("set steam presence")]
    public static void SetSteamPresence(string key, string value) { }

    [FadeBasicCommand("clear steam presence")]
    public static void ClearSteamPresence() { }

    [FadeBasicCommand("steam input type")]
    public static int GetSteamInputType() => 0;

    [FadeBasicCommand("set steam input type")]
    public static void SetSteamInputType(int type) { }

    [FadeBasicCommand("steam input glyph")]
    public static int LoadSteamInputGlyph(int textureId, string button, int size, int inset, int style) => 0;

    [FadeBasicCommand("unlock steam achievement")]
    public static void UnlockSteamAchievement(string name) { }

    [FadeBasicCommand("steam achievement unlocked")]
    public static int IsSteamAchievementUnlocked(string name) => 0;

    [FadeBasicCommand("clear steam achievement")]
    public static void ClearSteamAchievement(string name) { }

    [FadeBasicCommand("show steam achievement progress")]
    public static void ShowSteamAchievementProgress(string name, int progress, int goal) { }

    [FadeBasicCommand("steam achievement count")]
    public static int GetSteamAchievementCount() => 0;

    [FadeBasicCommand("steam achievement name$")]
    public static string GetSteamAchievementName(int index) => "";

    [FadeBasicCommand("steam achievement title$")]
    public static string GetSteamAchievementTitle(string name) => "";

    [FadeBasicCommand("steam achievement description$")]
    public static string GetSteamAchievementDescription(string name) => "";

    [FadeBasicCommand("steam achievement icon")]
    public static int LoadSteamAchievementIcon(int textureId, string name) => 0;

    [FadeBasicCommand("set steam stat")]
    public static void SetSteamStat(string name, int value) { }

    [FadeBasicCommand("add steam stat")]
    public static void AddSteamStat(string name, int amount) { }

    [FadeBasicCommand("steam stat")]
    public static int GetSteamStat(string name) => 0;

    [FadeBasicCommand("store steam stats")]
    public static void StoreSteamStats() { }

    [FadeBasicCommand("free steam leaderboard id")]
    public static int GetFreeSteamLeaderboardId(ref int id) => 0;

    [FadeBasicCommand("reserve steam leaderboard id")]
    public static int ReserveSteamLeaderboardId(ref int id) => 0;

    [FadeBasicCommand("steam leaderboard")]
    public static void FindSteamLeaderboard(int id, string name) { }

    [FadeBasicCommand("steam leaderboard")]
    public static void FindSteamLeaderboard(int id, string name, int lowestFirst) { }

    [FadeBasicCommand("steam leaderboard state")]
    public static int GetSteamLeaderboardState(int id) => 0;

    [FadeBasicCommand("steam leaderboard size")]
    public static int GetSteamLeaderboardSize(int id) => 0;

    [FadeBasicCommand("clear steam score details")]
    public static void ClearSteamScoreDetails() { }

    [FadeBasicCommand("set steam score detail")]
    public static void SetSteamScoreDetail(int index, int value) { }

    [FadeBasicCommand("submit steam score")]
    public static void SubmitSteamScore(int id, int score) { }

    [FadeBasicCommand("replace steam score")]
    public static void ReplaceSteamScore(int id, int score) { }

    [FadeBasicCommand("steam submit state")]
    public static int GetSteamSubmitState(int id) => 0;

    [FadeBasicCommand("steam submit improved")]
    public static int GetSteamSubmitImproved(int id) => 0;

    [FadeBasicCommand("steam submit rank")]
    public static int GetSteamSubmitRank(int id) => 0;

    [FadeBasicCommand("load steam scores")]
    public static void LoadSteamScores(int id, int firstRank, int count) { }

    [FadeBasicCommand("load steam friend scores")]
    public static void LoadSteamFriendScores(int id) { }

    [FadeBasicCommand("load steam scores near me")]
    public static void LoadSteamScoresNearMe(int id, int before, int after) { }

    [FadeBasicCommand("steam scores state")]
    public static int GetSteamScoresState(int id) => 0;

    [FadeBasicCommand("steam score count")]
    public static int GetSteamScoreCount(int id) => 0;

    [FadeBasicCommand("steam score rank")]
    public static int GetSteamScoreRank(int id, int row) => 0;

    [FadeBasicCommand("steam score")]
    public static int GetSteamScore(int id, int row) => 0;

    [FadeBasicCommand("steam score name$")]
    public static string GetSteamScoreName(int id, int row) => "";

    [FadeBasicCommand("steam score user id$")]
    public static string GetSteamScoreUserId(int id, int row) => "";

    [FadeBasicCommand("steam score is me")]
    public static int IsSteamScoreMe(int id, int row) => 0;

    [FadeBasicCommand("steam score detail count")]
    public static int GetSteamScoreDetailCount(int id, int row) => 0;

    [FadeBasicCommand("steam score detail")]
    public static int GetSteamScoreDetail(int id, int row, int index) => 0;

    [FadeBasicCommand("set steam score bits")]
    public static void SetSteamScoreBits(int bitIndex, int bitCount, int value) { }

    [FadeBasicCommand("steam score bits")]
    public static int GetSteamScoreBits(int id, int row, int bitIndex, int bitCount) => 0;

    [FadeBasicCommand("set steam leaderboard check")]
    public static void SetSteamLeaderboardCheck(int id, int detailIndex) { }

    [FadeBasicCommand("steam score checked")]
    public static int IsSteamScoreChecked(int id, int row) => 0;

    [FadeBasicCommand("steam score plain name$")]
    public static string GetSteamScorePlainName(int id, int row, int maxLetters) => "";

    [FadeBasicCommand("add steam timeline event")]
    public static void AddSteamTimelineEvent(string title, string description, string icon, int priority, int clip) { }

    [FadeBasicCommand("start steam timeline range")]
    public static void StartSteamTimelineRange(int id, string title, string description, string icon, int priority) { }

    [FadeBasicCommand("end steam timeline range")]
    public static void EndSteamTimelineRange(int id) { }

    [FadeBasicCommand("set steam timeline tooltip")]
    public static void SetSteamTimelineTooltip(string text) { }

    [FadeBasicCommand("clear steam timeline tooltip")]
    public static void ClearSteamTimelineTooltip() { }

    [FadeBasicCommand("set steam timeline mode")]
    public static void SetSteamTimelineMode(int mode) { }

}
#endif

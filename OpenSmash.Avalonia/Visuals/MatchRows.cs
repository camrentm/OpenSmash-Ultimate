// The last rows of the pages over a match (OptionsPages.cs InMatch): the input delay, the room's code for a player who hosts one, and a way
// to start the game again or to end it, which both ask first. What the game is connected to has no row: only the game knows that, and
// the memory that it shares with the launcher has no place for it (runtime/gpu_pages.h).
using OpenSmash.Launcher;
namespace OpenSmash.Visuals;
public sealed partial class ClassicSurface
{
    const string MatchCode = "do:code", MatchRestart = "do:restart", MatchQuit = "do:quit";
    static readonly (string Key, string Label)[] MatchRows = [(MatchCode, "Room code"), (MatchRestart, "Restart the game"), (MatchQuit, "Quit the game")];
    bool InMatchPage => _options is PausePage or MatchPage;

    DateTime _gameBegan = DateTime.MaxValue;   // (the game that runs)
    /// <summary>the code of the room that this player hosts, as the page over the match found it when it opened; empty: none</summary>
    internal string HostedCode { get; private set; } = "";
    double _codeCopied = -9;
    internal void CodeCopied() { _codeCopied = Now; InvalidateVisual(); }

    // The game writes its room's code down for friends (runtime/net_relay.c write_share_file). One older than this game is of a room that is gone.
    string FindHostedCode()
    {
        string lobby = GameLobby();
        bool hosts = PrivatePlay != null ? PrivatePlay.GetValueOrDefault(OpenSmash.Core.PrivatePlay.Variable) == "host" : lobby is "host" or "lan";
        if (Project == null || !hosts) return "";
        string file = Project.PathIn("netplay_address.txt");
        return Reading(() => File.Exists(file) && File.GetLastWriteTimeUtc(file) >= _gameBegan ? OpenSmash.Core.PrivatePlay.FindCode(File.ReadAllText(file)) ?? "" : "", "");
    }

    void MatchRowsOpen()
    {
        if (!InMatchPage) return;
        (HostedCode, _codeCopied) = (FindHostedCode(), -9);
        // (the short names are the game's own menu's, and not in every language: a translation added would build every player's game again)
        _settings.First(s => s.Key == MatchRestart).Label = InWords("Restart game", "Restart the game");
        _settings.First(s => s.Key == MatchQuit).Label = InWords("Quit game", "Quit the game");
    }

    // (a private room is online whatever Online mode says)
    bool MatchHides(string key) => key == MatchCode ? HostedCode == ""
        : key == "online_delay" && PrivatePlay == null && !OpenSmash.Core.OnlineSettings.Shown(key, _iniValues.GetValueOrDefault("lobby", OpenSmash.Core.OnlineSettings.Official));
    string MatchButton(string key) => key switch { MatchRestart => "Restart", MatchQuit => "Quit", _ => Now - _codeCopied is >= 0 and < 4 ? "Code copied" : "Copy code" };
    static string MatchHelp(string key) => key == MatchCode ? "Send it only to people you trust: it holds your internet address." : "";

    bool MatchRowDoes(string key)
    {
        if (!key.StartsWith("do:")) return false;
        if (!InGame || !InMatchPage) return true;
        if (key == MatchCode) { ActionRequested?.Invoke("room:copycode"); return true; }
        bool again = key == MatchRestart;
        _keys = true;   // (as on the way back to the game, InGame.cs: an answer is marked from the start, and it is No)
        Confirm(again ? "Restart the game?" : InWords("Quit the game?", "Close the game?"), "A match in progress is lost.",
            () => ActionRequested?.Invoke(again ? "game:again" : "game:quit"), again ? "Restart" : "Quit", "No");
        (_stopAsk, _stopRuns) = (_modal, () => InGame);   // (StopQuestion.cs: closed by the game, the page takes its question along)
        return true;
    }
}

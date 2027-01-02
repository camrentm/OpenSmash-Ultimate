// The last rows of the pages over a match (OptionsPages.cs InMatch): the input delay, the room's code for a player who hosts one, and a way
// to start the game again or to end it, which both ask first. What the game is connected to has no row: of that the
// game tells the launcher only whether the match is a networked one (runtime/gpu_pages.h PAGES_MATCH_NET).
using System.Drawing;
using OpenSmash.Launcher;
namespace OpenSmash.Visuals;
public sealed partial class ClassicSurface
{
    const string MatchCode = "do:code", MatchRestart = "do:restart", MatchQuit = "do:quit";
    static readonly (string Key, string Label)[] MatchRows = [(MatchCode, "Room code"), (MatchRestart, "Restart the game"), (MatchQuit, "Quit the game")];
    bool InMatchPage => _options is PausePage or MatchPage;

    // Over a match that runs the page's own ground lets the match through, so that the player can go on following it. The game darkens it
    // less there as well (runtime/gpu_pages.h PAGES_DARK_MATCH). What is read stays solid: the rows, the band, the help bar, a box or a list
    // over them. The pages behind a row (the drawings of the controller and the keyboard) are lettered on the ground itself and keep theirs.
    bool SeeThrough => _overMatch && _options == MatchPage && _optionsUnder == "" && _view == "settings" && !StartingGame;
    static readonly Color MatchVeil = Color.FromArgb(56, 242, 242, 242);
    // A heading there has a black plate under it, as it would stand on the match.
    void MatchHeading(Graphics g, string head, float x, float y)
    {
        float s = _s, px = 17 * s, wide = NameWidth(head, px), h = 25 * s, w = wide + 34 * s;
        Still(g, "matchhead:" + head, x, y, w, h, 2 * s, (d, l, t) =>
        {
            Poly(d, Color.Black, (l, t), (l + w, t), (l + w - 11 * s, t + h), (l, t + h));
            PaintName(d, head, l + 12 * s + wide / 2, t + h / 2, px, Color.White, 0, Color.Transparent);
        });
    }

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

    // (the delay is for a networked match alone, and whether this one is only the game knows: with the official lobby as Online mode
    // most matches are still played without it)
    bool MatchHides(string key) => key == MatchCode ? HostedCode == "" : key == "online_delay" && !_netMatch;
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

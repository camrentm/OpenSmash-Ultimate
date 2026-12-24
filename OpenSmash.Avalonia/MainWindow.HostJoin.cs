namespace OpenSmash;

// The Play cards' PRIVATE ROOM (as OpenSmash.Launcher/LauncherForm.HostJoin.cs; only the Windows launcher's is tested by
// hand): the game started once, without mods (VANILLA) or with the enabled ones (MODDED), hosting a room or joining one by
// its code. The menu that asks which is Visuals/PlayRoom.cs.
public sealed partial class MainWindow
{
    IReadOnlyDictionary<string, string>? WithPrivatePlay(IReadOnlyDictionary<string, string>? ticket)
    {
        if (Surface.PrivatePlay == null) return ticket;
        var all = new Dictionary<string, string>(Surface.PrivatePlay);
        if (ticket != null) foreach (var entry in ticket) all[entry.Key] = entry.Value;
        return all;
    }

    async Task StartRoom(bool host)
    {
        var p = RequireProject();
        if (Surface.GameRunning || Surface.IsInstalling || Surface.ModsRunning || Surface.OperationRunning || Surface.HasPrompt || ArenaInTheWay()) return;
        if (GameMissing(p)) return;   // (MainWindow.Play.cs)
        string way = Surface.RoomPanel, code = Surface.RoomCode;   // ("vanilla", "mods" or "hdr")
        // (the last code joined and the router warning: files of their own, launcher.ini being the settings page's)
        string codeFile = p.ConfigFile("join_code.txt"), quietFile = p.ConfigFile("upnp_warn_off.txt");
        void Keep(string file, string text) { try { Directory.CreateDirectory(Path.GetDirectoryName(file)!); File.WriteAllText(file, text); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }
        var asked = Surface.RoomAsk(host ? "Checking your router" : "Looking for the host");
        try
        {
            if (host)
            {
                bool open = File.Exists(quietFile) || await Task.Run(OpenSmash.Core.PrivatePlay.RouterOpensPorts);
                if (!Surface.RoomAsked(asked)) return;   // (the menu was left meanwhile)
                string answer = open ? "yes" : await Surface.RoomWarn("Your router did not open the port", "Friends outside your network may not be able to join (UPnP).", "Host anyway", "Don't warn again");
                if (answer == "no") return;
                if (answer == "mid") Keep(quietFile, "");
            }
            else
            {
                while (true)
                {
                    var answer = await OpenSmash.Core.PrivatePlay.AskHostAsync(code);
                    if (!Surface.RoomAsked(asked)) return;
                    if (answer == OpenSmash.Core.PrivatePlay.HostAnswer.Yes) break;
                    // (a code made for the host's own network holds an address that means nothing outside it)
                    bool near = OpenSmash.Core.PrivatePlay.ReadRoomCode(code, out var address, out _) && !System.Net.IPAddress.IsLoopback(address) && !OpenSmash.Core.PrivatePlay.Reachable(address.ToString());
                    string next = answer == OpenSmash.Core.PrivatePlay.HostAnswer.NoNetwork
                        ? await Surface.RoomWarn("No internet connection", "Check your internet connection, then try again.", "Try again")
                        : await Surface.RoomWarn("The host does not answer", near ? "This code only works on the host's own network, and only while their game is running." : "The host's game has to be running. If it is, ask for a new code.", "Try again", "Join anyway");
                    if (next == "no") return;
                    if (next == "mid") break;
                    Surface.RoomAskAgain(asked);
                }
                Keep(codeFile, code + "\n");   // (only a code that led somewhere)
            }
            while ((_checkingChanges || Surface.HasPrompt) && !_closed && Surface.RoomAsked(asked)) await Task.Delay(100);   // (Play would return unseen during the start-up check of the mods folder, or under its prompts)
            if (_closed || !Surface.RoomAsked(asked)) return;
        }
        finally { Surface.RoomAskEnd(asked); }
        try
        {
            Surface.HdrLaunch = way == "hdr";   // (MainWindow.Hdr.cs)
            Surface.PrivatePlayMods = way != "vanilla";
            Surface.PrivatePlay = OpenSmash.Core.PrivatePlay.Environment(host, code);   // (set only now, so a plain Play queued during the wait does not start a room game)
            await Play();
        }
        finally { Surface.PrivatePlay = null; Surface.HdrLaunch = false; Surface.InvalidateVisual(); }
    }
}

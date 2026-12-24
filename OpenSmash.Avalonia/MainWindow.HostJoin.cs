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
        void Keep(string file, string text) { try { Directory.CreateDirectory(Path.GetDirectoryName(file)!); File.WriteAllText(file, text); } catch (IOException) { } }
        var asked = Surface.RoomAsk();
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
                Keep(codeFile, code + "\n");
                bool answers = await OpenSmash.Core.PrivatePlay.HostAnswersAsync(code);
                if (!Surface.RoomAsked(asked)) return;
                if (!answers && await Surface.RoomWarn("The host does not answer", "Check the room code, and that the host's game is running.", "Join anyway") != "yes") return;
            }
        }
        finally { Surface.RoomAskEnd(asked); }
        try
        {
            while ((_checkingChanges || Surface.HasPrompt) && !_closed) await Task.Delay(100);   // (Play would return unseen during the start-up check of the mods folder, or under its prompts)
            if (_closed) return;
            Surface.HdrLaunch = way == "hdr";   // (MainWindow.Hdr.cs)
            Surface.PrivatePlayMods = way != "vanilla";
            Surface.PrivatePlay = OpenSmash.Core.PrivatePlay.Environment(host, code);   // (set only now, so a plain Play queued during the wait does not start a room game)
            await Play();
        }
        finally { Surface.PrivatePlay = null; Surface.HdrLaunch = false; Surface.InvalidateVisual(); }
    }
}

namespace OpenSmash;

// The Play cards' PRIVATE ROOM (as OpenSmash.Launcher/LauncherForm.HostJoin.cs; only the Windows launcher's is tested by
// hand): the game started once, without mods (VANILLA) or with the enabled ones (MODDED), hosting a room or joining one by
// its code. The box that asks which is painted in Visuals/RoomPrompt.cs.
public sealed partial class MainWindow
{
    IReadOnlyDictionary<string, string>? WithPrivatePlay(IReadOnlyDictionary<string, string>? ticket)
    {
        if (Surface.PrivatePlay == null) return ticket;
        var all = new Dictionary<string, string>(Surface.PrivatePlay);
        if (ticket != null) foreach (var entry in ticket) all[entry.Key] = entry.Value;
        return all;
    }

    async Task HostJoin(bool withMods, bool hdr = false)
    {
        var p = RequireProject();
        if (!p.IsBuilt || Surface.GameRunning || Surface.IsInstalling || Surface.ModsRunning || Surface.OperationRunning || Surface.HasPrompt || ArenaInTheWay()) return;
        // (the last code typed and the router warning: files of their own, launcher.ini being the settings page's)
        string codeFile = p.ConfigFile("join_code.txt"), quietFile = p.ConfigFile("upnp_warn_off.txt");
        string code = File.Exists(codeFile) ? File.ReadAllText(codeFile).Trim() : "";
        bool host;
        Surface.RoomAskOpen(code, withMods && !hdr);
        try
        {
            while (true)
            {
                if (await Surface.RoomChoice() is not { } chosen) return;
                (host, code) = chosen;
                if (!host)
                {
                    try { Directory.CreateDirectory(Path.GetDirectoryName(codeFile)!); File.WriteAllText(codeFile, code + "\n"); } catch (IOException) { }
                    bool answers = await OpenSmash.Core.PrivatePlay.HostAnswersAsync(code);
                    if (!Surface.RoomAsking) return;   // (closed meanwhile)
                    if (answers || await Surface.RoomWarn("The host does not answer", "Check the room code, and that the host's game is running.", "Join anyway") == "yes") break;
                    continue;
                }
                bool open = File.Exists(quietFile) || await Task.Run(OpenSmash.Core.PrivatePlay.RouterOpensPorts);
                if (!Surface.RoomAsking) return;
                if (open) break;
                string answer = await Surface.RoomWarn("Your router did not open the port", "Friends outside your network may not be able to join (UPnP).", "Host anyway", "Host, don't warn again");
                if (answer == "no") continue;
                if (answer == "mid") try { Directory.CreateDirectory(Path.GetDirectoryName(quietFile)!); File.WriteAllText(quietFile, ""); } catch (IOException) { }
                break;
            }
        }
        finally { Surface.RoomAskClose(); }
        try
        {
            while ((_checkingChanges || Surface.HasPrompt) && !_closed) await Task.Delay(100);   // (Play would return unseen during the start-up check of the mods folder, or under its prompts)
            if (_closed) return;
            Surface.HdrLaunch = hdr;   // (MainWindow.Hdr.cs)
            Surface.PrivatePlayMods = withMods;
            Surface.PrivatePlay = OpenSmash.Core.PrivatePlay.Environment(host, code);   // (set only now, so a plain Play queued during the wait does not start a room game)
            await Play();
        }
        finally { Surface.PrivatePlay = null; Surface.HdrLaunch = false; Surface.InvalidateVisual(); }
    }
}

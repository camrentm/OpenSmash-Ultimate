// Settings > Manage install: Update and Storage. Each is a card with what is known, smaller buttons under it, and the page's
// main action in the corner.
using System.Drawing;
namespace OpenSmash.Visuals;
public sealed partial class ClassicSurface
{
    // The card's place and what is in it from the top: the picture at the left where there is room, facts at the right, then a text.
    // It stays the same until one of them changes, so it is painted once (its height with it).
    (string Key, float H) _installCard;
    float PaintInstallCard(Graphics g, float x, float y, float w, string mark, string title, (string Label, string Value)[] facts, string text, Color? tone = null)
    {
        string key = $"install:{mark}|{title}|{string.Join('|', facts)}|{text}|{tone?.ToArgb()}|{w}|{_s}|{OpenSmash.Launcher.UiLocale.Language}";
        if (_installCard.Key != key) _installCard = (key, PaintInstallCard(g, x, y, w, mark, title, facts, text, tone, measure: true));
        Still(g, key, x, y, w, _installCard.H, 24 * _s, (d, l, t) => PaintInstallCard(d, l, t, w, mark, title, facts, text, tone, measure: false));
        return y + _installCard.H;
    }
    float PaintInstallCard(Graphics g, float x, float y, float w, string mark, string title, (string Label, string Value)[] facts, string text, Color? tone, bool measure)
    {
        float s = _s, pad = 28 * s, head = 50 * s, factH = 38 * s;
        bool picture = w > 700 * s;
        float pw = picture ? 250 * s : 0, ix = x + pad + (picture ? pw + 32 * s : 0), iw = x + w - pad - ix;
        Font tf = FB(16.5f * s);
        float th = text == "" ? 0 : Math.Min(132 * s, g.MeasureString(OpenSmash.Launcher.UiLocale.Text(text), tf, (int)iw).Height + 4 * s);
        float inner = facts.Length * factH + (facts.Length > 0 && th > 0 ? 18 * s : 0) + th, h = head + 2 * 26 * s + Math.Max(inner, picture ? 150 * s : 0);
        if (measure) return h;
        OptCard(g, x, y, w, h, mark, title, tone);
        float iy = y + head + 26 * s;
        if (picture)
        {
            float ph = h - head - 52 * s;
            g.DrawImage(SceneImage(PageColor(), pw, ph), new RectangleF(x + pad, iy, pw, ph), _alpha);
            iy += (ph - inner) / 2;
        }
        foreach (var (label, value) in facts) { OptFact(g, label, value, ix, iy, iw); iy += factH; }
        if (th > 0) ArtworkTheme.DrawWrapped(g, text, tf, A(ArtworkTheme.Muted), ix - 2 * s, iy + (facts.Length > 0 ? 18 * s : 0), iw, th);
        return h;
    }

    // The versions of this copy and of its game, looked up in their files again every few seconds, not for every frame.
    (string Root, double At, string Copy, string Game) _versions = ("", -100, "", "");
    (string Copy, string Game) Versions()
    {
        if (Project == null) return ("", "");
        if (_versions.Root != Project.Root || Math.Abs(Now - _versions.At) > 3) _versions = (Project.Root, Now, OpenSmash.Core.VersionInfo.Source(Project.Root), OpenSmash.Core.VersionInfo.Game(Project.Root));
        return (_versions.Copy, _versions.Game);
    }

    void PaintStorageSettings(Graphics g, int W, float x, float cw)
    {
        float s = _s, top = (W < TabsNarrow * s ? 184 : 172) * s, w = Math.Min(cw, 900 * s), bh = 46 * s; x += (cw - w) / 2;
        // (tools/data_location.py: "dump: D:\...", "build: ...")
        var facts = new List<(string, string)>(); var rest = new List<string>();
        foreach (string line in _storageText.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            if (line.StartsWith("dump: ")) facts.Add(("Game files", line[6..])); else if (line.StartsWith("build: ")) facts.Add(("Compiled game", line[7..])); else rest.Add(line);
        string text = rest.Count > 0 ? string.Join("\n", rest) : "The game's files (dump) and the compiled game (build) take tens of GB. They can live on another drive: the move leaves a link in their place.";
        var st = PushIn(g, 0);
        float y = PaintInstallCard(g, x, top, w, "opt:drive", "Location", facts.ToArray(), text) + (W < TabsNarrow * s ? 24 : 30) * s;
        PopFade(g, st);
        bool can = !_storageBusy;
        _corner = ("storage:move", _storageBusy ? "Working…" : "Move to another drive", "opt:drive", can);
        if (SaveDiskSupported && Project != null)
        {   // config/save_disk.txt (OpenSmash.Core DiskSpace.cs), read by the installer and every update's build. Off by default.
            const string id = "storage:save_disk";
            st = PushIn(g, 1);
            float h = 64 * s, pw = Math.Min(130 * s, w * .2f), px = 25 * s, ctl = 2 * pw + 14 * s, split = x + w - ctl - 64 * s;
            var (names, npx, _) = OptName("Save disk space", px, split - x - OptNameLeft(h, true) - 30 * s);
            bool over = _hover == id || _hover == "";
            OptRow(g, x, y, w, h, split, RowMark("save_disk"), names, npx, over, OptSince(over ? id : ""));
            for (int i = 0; i < 2; i++) OptPill(g, i == 0 ? "Off" : "On", x + w - 24 * s - ctl + i * (pw + 14 * s), y + (h - 38 * s) / 2, pw, 38 * s, SaveDiskOn == (i == 1));
            AddHit(id, x, y, w, h);
            string note = OpenSmash.Launcher.UiLocale.Text("About 14 GB less. Don't move your game files. Applies at the next build.");
            bool below = ArtworkTheme.TextWidth(g, note, FB(16 * s)) > W - CornerWidth(W) - 56 * s;   // (too long for what the corner's button leaves of the help bar)
            if (over && !below) _help = note;
            PopFade(g, st);
            y += h + 30 * s;
            if (below) { ArtworkTheme.DrawWrapped(g, note, FB(16 * s), A(ArtworkTheme.Muted), x, y - 6 * s, w, 50 * s); y += (w < 700 * s ? 50 : 26) * s; }
        }
        st = PushIn(g, 2);
        OptButton(g, "storage:refresh", "Refresh", "retry", x + 4 * s, y, Math.Min(210 * s, W - CornerWidth(W) - x - 30 * s), bh, can);
        PopFade(g, st);
    }

    void PaintUpdateSettings(Graphics g, int W, float x, float cw)
    {
        float s = _s, top = (W < TabsNarrow * s ? 184 : 172) * s, w = Math.Min(cw, 900 * s), bh = 46 * s; x += (cw - w) / 2;
        var F = OpenSmash.Launcher.UiLocale.Format;
        string status = _updateState switch
        {
            "checking" => "Checking GitHub\u2026", "updating" => "Updating OpenSmash\u2026", "uptodate" => "Up to date", "error" => "Could not check",
            "available" => _updateBehind == 1 ? "1 new commit" : F("{0} new commits", _updateBehind), _ => "Not checked yet",
        };
        string message = string.IsNullOrEmpty(_updateMessage) ? "Check GitHub for a newer version of OpenSmash. Play is paused while an update installs." : _updateMessage;
        if (!string.IsNullOrEmpty(_updateDetail)) message += "\n" + _updateDetail;
        // (the three versions a report asks for: OpenSmash.Core.VersionInfo; the game's Esc menu shows them too)
        var facts = new List<(string, string)> { ("Launcher", OpenSmash.Core.VersionInfo.Launcher) };
        var (copy, game) = Versions(); if (_updateLocal.Length > 0) copy = ShortCommit(_updateLocal);
        if (copy != "") facts.Add(("This copy", copy));
        if (_updateHead.Length > 0) facts.Add(("GitHub", ShortCommit(_updateHead)));
        if (game != "") facts.Add(("Game", game));
        var st = PushIn(g, 0);
        float y = PaintInstallCard(g, x, top, w, "opt:manage", status, facts.ToArray(), message, _updateState switch { "uptodate" => Color.FromArgb(255, 34, 142, 70), "error" => Color.FromArgb(255, 196, 40, 34), _ => null }) + 34 * s;
        PopFade(g, st);
        bool canCheck = !_updateChecking && !_updateApplying, canBuild = !Busy && canCheck, showApply = _updateState == "available" || _updateApplying;
        string check = _updateState == "checking" ? "Checking\u2026" : "Check for update";
        float bw = Math.Min(290 * s, (w - 30 * s) / 2);
        st = PushIn(g, 1);
        // Rebuild action (main's update:build, tools/rebuild-all.ps1): MainWindow.RebuildAll.
        OptButton(g, "update:build", "Build game + launcher", "opt:wrench", x + 4 * s, y, bw, bh, canBuild);
        if (showApply) OptButton(g, "update:check", check, "retry", x + 4 * s + bw + 22 * s, y, bw, bh, canCheck);
        PopFade(g, st);
        _corner = showApply ? ("update:apply", _updateApplying ? "Updating\u2026" : "Update", "opt:manage", _updateState == "available" && canCheck) : ("update:check", check, "retry", canCheck);
    }
}

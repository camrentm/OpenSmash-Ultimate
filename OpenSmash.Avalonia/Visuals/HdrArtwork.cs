// The Play page's HDR card (HewDraw Remix, as the Windows launcher's; Windows only): install, update, repair, play, a private
// room, uninstall. Its state is OpenSmash.Core/HdrInstall.cs's; MainWindow.Hdr.cs does the work.
using System.Drawing;
using OpenSmash.Core;
using OpenSmash.Launcher;

namespace OpenSmash.Visuals;

public sealed partial class ClassicSurface
{
    internal bool HdrSupported = OperatingSystem.IsWindows();   // (tried on Windows only)
    HdrInstall? _hdrFiles;
    internal HdrInstall? HdrFiles => Project == null ? null : _hdrFiles?.Root == Project.Root ? _hdrFiles : _hdrFiles = new HdrInstall(Project.Root);

    // The job going on (MainWindow.Hdr.cs): its name, its percent (-1: unknown), and the state it started from.
    internal string HdrJob = "";
    internal int HdrPercent = -1;
    internal bool HdrStopping;
    HdrInfo? _hdrJobBase;
    /// <summary>why the last install or update failed; null: it didn't</summary>
    internal string? HdrError;
    /// <summary>this start is HDR's: its own mods alone, whatever the launch mode is</summary>
    internal bool HdrLaunch;

    internal HdrInfo HdrStatus()
    {
        if (HdrFiles is not { } files) return new(HdrPhase.NotInstalled, null, null, 0, 0, null);
        if (HdrJob != "") return new(HdrPhase.Installing, _hdrJobBase?.InstalledVersion, files.PinnedVersion, _hdrJobBase?.DownloadBytes ?? 0, HdrPercent, null);
        return files.Look(HdrError);
    }

    internal void HdrJobStart(string label, bool counted)
    {
        _hdrJobBase = HdrStatus();
        HdrJob = label; HdrPercent = counted ? 0 : -1; HdrStopping = false;
        OperationRunning = true;
        SetOperationLabel(label);
        if (counted) _loadProgress = 0;
    }

    internal void HdrJobPercent(int percent)
    {
        if (HdrJob == "" || percent <= HdrPercent) return;   // (never back: the build's steps each count from 0 again)
        HdrPercent = percent; _loadProgress = percent / 100f;
        InvalidateVisual();
    }

    internal void HdrJobEnd()
    {
        HdrJob = ""; HdrPercent = -1; HdrStopping = false;
        OperationRunning = false; _loadProgress = -1;
        HdrFiles?.Forget();
        InvalidateVisual();
    }

    // The card's controls in reading order, its main button last.
    string[] HdrChoices()
    {
        if (!HdrSupported) return [];
        var hdr = HdrStatus();
        return hdr.Phase switch
        {
            HdrPhase.Installing => HdrPercent >= 0 ? ["hdr:cancel"] : [],
            HdrPhase.Ready => ["hdr:uninstall", "hdr:room", "hdr:play"],
            HdrPhase.UpdateAvailable => ["hdr:skip", "hdr:play"],
            HdrPhase.Error when hdr.InstalledVersion != null => ["hdr:skip", "hdr:install"],
            _ => ["hdr:about", "hdr:install"],
        };
    }

    bool ActivateHdr(string id)
    {
        if (!id.StartsWith("hdr:")) return false;
        if (id == "hdr:cancel" ? !HdrStopping : id == "hdr:about" || !Busy) ActionRequested?.Invoke(id);
        return true;
    }

    static string SizeText(long bytes) => bytes < 1L << 30 ? $"{bytes / 1048576.0:N0} MB" : $"{bytes / 1073741824.0:N1} GB";
    static string VersionText(string? version) => string.IsNullOrEmpty(version) ? "" : "v" + version.TrimStart('v', 'V');

    // Which Quickplay HDR plays on: HDR's own lobby code, the player's, or none (tools/hdr_queue.py).
    static string HdrQueueText(string root)
    {
        var (kind, code, region) = HdrQueue.State(root);
        return kind switch
        {
            HdrQueue.Kind.Queue => UiLocale.Format("Quickplay: HDR queue ({0}, code {1})", HdrQueue.LabelOf(region), code),
            HdrQueue.Kind.Own => UiLocale.Format("Quickplay: your private code {0}", code),
            HdrQueue.Kind.Off => UiLocale.Text("Quickplay: HDR queue off"),
            _ => UiLocale.Text("Quickplay: needs the official lobby"),
        };
    }
    string _hdrQueueText = "", _hdrQueueLanguage = "";
    DateTime _hdrQueueAt;

    void PaintHdrCard(Graphics g, float x, float y, float w, float h, int reveal, string keyHot, bool row)
    {
        float s = _s;
        var st = PushReveal(g, reveal);
        var hdr = HdrStatus();
        bool live = !Busy;
        var c = new PlayCard(x, y, w, h, s, row);
        ArtworkTheme.Card(g, x, y, w, h, s, _alpha);
        PaintCardTitle(g, "HDR", c.Ix, c.TitleY, c.Iw);

        string version = VersionText(HdrFiles?.ShownVersion(hdr.InstalledVersion) ?? hdr.PinnedVersion);   // (as the game's title shows it)
        string line = version == "" ? "HewDraw Remix" : "HewDraw Remix  \u00B7  " + version, detail = "";
        bool wrapped = false, room = false;
        string link = "", linkId = "", button = "", buttonId = "";
        switch (hdr.Phase)
        {
            case HdrPhase.NotInstalled:
                (buttonId, button) = ("hdr:install", hdr.DownloadBytes > 0 ? UiLocale.Format("Install  \u00B7  {0}", SizeText(hdr.DownloadBytes)) : "Install");
                (linkId, link) = ("hdr:about", "What is HDR?");
                break;
            case HdrPhase.Installing:
                line = HdrStopping ? "Stopping" : HdrJob;
                if (HdrPercent >= 0) (buttonId, button) = ("hdr:cancel", "Cancel");
                break;
            case HdrPhase.Ready:
                (buttonId, button, room) = ("hdr:play", "Play", true);
                (linkId, link) = ("hdr:uninstall", "Uninstall");
                if (_hdrQueueLanguage != UiLocale.Language || (DateTime.UtcNow - _hdrQueueAt).TotalSeconds >= 2)
                    (_hdrQueueText, _hdrQueueLanguage, _hdrQueueAt) = (HdrQueueText(Project!.Root), UiLocale.Language, DateTime.UtcNow);
                detail = _hdrQueueText;
                break;
            case HdrPhase.UpdateAvailable:
                (buttonId, button) = ("hdr:play", "Update & play");
                (linkId, link) = ("hdr:skip", "Play without updating");
                line = UiLocale.Format("{0} is out ({1})", VersionText(hdr.PinnedVersion), SizeText(hdr.DownloadBytes));
                break;
            case HdrPhase.Incomplete:
                (buttonId, button) = ("hdr:install", "Repair");
                (linkId, link) = ("hdr:about", "What is HDR?");
                (line, wrapped) = ("The last install didn't finish.", true);
                break;
            case HdrPhase.Error:
                (buttonId, button) = ("hdr:install", "Retry");
                (linkId, link) = hdr.InstalledVersion != null ? ("hdr:skip", "Play without updating") : ("hdr:about", "What is HDR?");
                (line, wrapped) = (UiLocale.Format("HDR did not install: {0}", hdr.Error), true);
                break;
        }

        // the buttons at the right end, the main one last
        float bw = c.ButtonW, textW = c.Iw;
        if (button != "")
        {
            bw = Math.Clamp(ArtworkTheme.TextWidth(g, button, FB(17 * s, true)) + 36 * s, c.ButtonW, c.Iw);
            float left = c.Right - bw;
            bool main = buttonId != "hdr:cancel";
            PlayButton(g, buttonId, button, left, c.ButtonY, bw, c.ButtonH, main, buttonId == "hdr:cancel" ? !HdrStopping : live, keyHot);
            if (room) left = RoomButton(g, "hdr:room", c, left, live, keyHot);
            if (row) textW = left - 14 * s - c.Ix;
        }

        // Uninstall, What is HDR?: small, in the card's corner (beside the name in a row)
        if (link != "")
        {
            var lf = FB(13.5f * s, true);
            float lw = ArtworkTheme.TextWidth(g, link, lf), lh = 28 * s, ly = c.TitleY + 3 * s;
            float lx = row ? c.Ix + ArtworkTheme.TextWidth(g, "HDR", FD(38 * s), 0, false) + 18 * s : c.Right - lw;
            bool on = live || linkId == "hdr:about";
            float hv = on ? ArtworkTheme.Ease(Hov(linkId, _hover == linkId)) : 0;
            ArtworkTheme.Label(g, link, lf, A(on ? ArtworkTheme.Mix(ArtworkTheme.Muted, ArtworkTheme.Text, hv) : ArtworkTheme.Dim), lx, ly, lh);
            if (on)
            {
                if (keyHot == linkId) FocusRing(g, lx - 6 * s, ly, lw + 12 * s, lh);
                AddHit(linkId, lx - 8 * s, ly - 3 * s, lw + 16 * s, lh + 6 * s);
            }
        }

        var f = FB(c.LinePx);
        if (hdr.Phase == HdrPhase.Installing)
        {
            string pct = HdrPercent >= 0 ? HdrPercent + "%" : "";
            float pw = pct == "" ? 0 : ArtworkTheme.Label(g, pct, f, A(ArtworkTheme.Text), c.Ix, c.LineY, 24 * s, 0, StringAlignment.Far, textW);
            ArtworkTheme.DrawText(g, line, f, A(ArtworkTheme.Text), c.Ix - 2 * s, c.LineY, textW - pw - 8 * s, 24 * s);
            if (HdrPercent >= 0)
            {
                float by = c.LineY + (row ? 27 : 32) * s, bh = 4 * s;
                using (var b = new SolidBrush(A(ArtworkTheme.Fade(ArtworkTheme.Text, 0.14f)))) g.FillRectangle(b, c.Ix, by, textW, bh);
                using (var b = new SolidBrush(A(ArtworkTheme.Accent))) g.FillRectangle(b, c.Ix, by, textW * Math.Clamp(HdrPercent, 0, 100) / 100f, bh);
            }
        }
        else if (wrapped)
            ArtworkTheme.DrawWrapped(g, line, f, A(hdr.Phase == HdrPhase.Error ? ArtworkTheme.Text : ArtworkTheme.Muted), c.Ix - 2 * s, c.LineY, textW,
                row ? c.Bottom - c.LineY - 4 * s : c.ButtonY - c.LineY - 8 * s);
        else
        {
            if (hdr.Phase is HdrPhase.NotInstalled or HdrPhase.Ready && ArtworkTheme.TextWidth(g, line, f, 0, false) > textW) line = "HewDraw Remix";
            ArtworkTheme.DrawText(g, line, f, A(ArtworkTheme.Muted), c.Ix - 2 * s, c.LineY, textW, 24 * s);
            if (detail != "" && !row) ArtworkTheme.DrawText(g, detail, FB(14 * s), A(ArtworkTheme.Muted), c.Ix - 2 * s, c.LineY + 28 * s, textW, 22 * s, localize: false);
        }
        PopFade(g, st);
    }
}

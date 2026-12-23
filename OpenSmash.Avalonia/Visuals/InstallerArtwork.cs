// Original Windows installer layouts, now maintained in the shared launcher.
using System.Drawing;
using System.Globalization;
namespace OpenSmash.Visuals;
public sealed partial class ClassicSurface
{
        void PaintSetupHead(Graphics g, int W, string title, string subtitle)
        {
            float s = _s, left = 96 * s;
            PaintSetupBand(g, W);
            using var dark = OnBlack();
            var path = TitlePath(title, 52 * s);
            var st = g.Save();
            g.TranslateTransform(left, 50 * s - TitleTop(52 * s));
            using (var b = new SolidBrush(ArtworkTheme.Text)) g.FillPath(b, path);
            g.Restore(st);
            ArtworkTheme.DrawText(g, subtitle, FB(14.5f * s), ArtworkTheme.Muted, left - 2 * s, 107 * s, W - 2 * left, 24 * s);
        }

        void SectionLabel(Graphics g, string text, float x, float y)
        {
            ArtworkTheme.Label(g, text, FB(16 * _s, true), ArtworkTheme.Text, x, y - 3 * _s, 20 * _s);
        }

        void StatusMark(Graphics g, Color c, float x, float cy)
        {
            float s = _s;
            using var b = new SolidBrush(c);
            g.FillEllipse(b, x, cy - 4 * s, 8 * s, 8 * s);
        }

        void Pill(Graphics g, string id, string label, float x, float y, float w, float h, bool enabled = true)
        {
            ArtworkTheme.Button(g, label, x, y, w, h, _s, primary: false, hot: enabled && _hover == id, enabled, 13 * _s);
            if (enabled) Hit(id, x, y, w, h);
        }

        float ActionButton(Graphics g, string id, string label, float x, float y, bool primary, bool enabled = true)
        {
            float s = _s;
            float w, h;
            if (primary) { w = 230 * s; h = 44 * s; }
            else
            {
                using var f = ArtworkTheme.Body(14.5f * s, true);
                w = Math.Max(124 * s, g.MeasureString(OpenSmash.Launcher.UiLocale.Text(label), f).Width + 34 * s);
                h = 44 * s;
            }
            ArtworkTheme.Button(g, label, x, y, w, h, s, primary, enabled && _hover == id, enabled, 14.5f * s);
            if (enabled) Hit(id, x, y, w, h);
            return x + w + 12 * s;
        }

        void PaintSetup(Graphics g, int W, int H)
        {
            float s = _s, left = 96 * s, right = W - 96 * s;
            float rightW = 392 * s, gap = 56 * s;
            float leftW = right - left - rightW - gap;
            float rx = left + leftW + gap;

            if (Installed)
                PaintSetupHead(g, W, "Rebuild the game",
                    "For new DLC, add it to the game folder or your emulator, then Rebuild.");
            else
                PaintSetupHead(g, W, "Build the game",
                    "Folders found on this PC are filled in. Use Browse to change one.");

            SectionLabel(g, "Your files", left, 152 * s);
            float y = 172 * s;
            y = PaintPathRow(g, "game", "Game files", "The game, its 13.0.5 update and DLC. A yuzu or Ryujinx folder works too.", _gamePath, _gameStatus, _gameOk, left, y, leftW);
            y = PaintPathRow(g, "keys", "Keys", "The folder with prod.keys and title.keys", _keysPath, _keysStatus, _keysOk, left, y, leftW);
            y = PaintPathRow(g, "firmware", "Firmware", "Optional. Adds the console's own fonts, including Chinese, Japanese and Korean.", _fwPath, _fwStatus, _fwOk, left, y, leftW);

            HLine(g, left, left + leftW, y);
            float nameY = y + 8 * s;
            var (userFont, userLabel) = FitNav(g, OpenSmash.Launcher.UiLocale.Text("Username"), 17 * s, 98 * s, true);
            ArtworkTheme.Label(g, userLabel, userFont, ArtworkTheme.Text, left, nameY, 36 * s);
            SettingsBox(g, left + 108 * s, nameY, leftW - 108 * s, 36 * s, 0, _username.IsFocused);   // (the text box in it: ClassicSurface.cs UsernameBox)

            SectionLabel(g, "Options", rx, 152 * s);
            float oy = 172 * s;
            float cardH = 392 * s;
            using (var line = new Pen(ArtworkTheme.Fade(ArtworkTheme.Text, 0.22f), Math.Max(1, s))) g.DrawLine(line, rx - gap / 2, oy - 20 * s, rx - gap / 2, oy + cardH);
            HLine(g, rx, rx + rightW, oy);
            float oh = 40 * s;
            oy += 8 * s;
            PaintOption(g, "opt:shortcuts", "Make a desktop shortcut", _optShortcuts, rx, oy, rightW, oh, "A desktop shortcut that starts OpenSmash."); oy += oh;
            PaintOption(g, "opt:firewall", (Project?.Platform == OpenSmash.Core.DesktopPlatform.Windows ? "Allow online play through Windows Firewall" : "Allow online play through the firewall"), _optFirewall, rx, oy, rightW, oh, "Needed for playing online. Asks for administrator rights once."); oy += oh;
            PaintOption(g, "opt:shaders", "Prepare shaders after the build, to stop stutter", _optShaders, rx, oy, rightW, oh, "Stops the first-time stutter of effects. Progress shows in this window."); oy += oh + 4 * s;
            HLine(g, rx, rx + rightW, oy);
            oy += 6 * s;
            ArtworkTheme.DrawText(g, "Compiler jobs", FB(14.5f * s), ArtworkTheme.Text, rx - 2 * s, oy, rightW - 120 * s, 40 * s);
            float jb = 32 * s, jx = rx + rightW - 2 * jb - 40 * s;
            Pill(g, "jobs:-", "\u2013", jx, oy + 4 * s, jb, jb, _jobs > 1);
            ArtworkTheme.Label(g, _jobs.ToString(CultureInfo.InvariantCulture), FB(15 * s, true), ArtworkTheme.Text, jx + jb, oy, 40 * s, 0, StringAlignment.Center, 40 * s);
            Pill(g, "jobs:+", "+", jx + jb + 40 * s, oy + 4 * s, jb, jb, _jobs < 64);
            _tips["jobs:-"] = _tips["jobs:+"] = "Compilers running at once. Fewer leaves the PC usable.";
            oy += oh;
            PaintOption(g, "opt:updates", "Check for updates first", _optUpdates, rx, oy, rightW, oh, "Looks for a newer OpenSmash on GitHub before building."); oy += oh;
            bool windows = Project?.Platform == OpenSmash.Core.DesktopPlatform.Windows;
            if (windows) { PaintOption(g, "opt:license", "Accept Microsoft's license terms for the C runtime and Windows SDK (the compiler download, about 570 MB)", _optLicense, rx, oy, rightW, 64 * s, "Read them first: https://go.microsoft.com/fwlink/?LinkId=2327714"); oy += 64 * s; }
            HLine(g, rx, rx + rightW, oy + 4 * s);
            float noteY = oy + 14 * s;
            foreach (string note in windows ? new[] { "Building takes 30 minutes to a few hours. If it stops, run it again and it picks up where it left off." }
                                            : new[] { "Building takes 30 minutes to a few hours. If it stops, run it again and it picks up where it left off.", "Missing build tools are installed first. Your system may ask for your password." })
            {
                float noteH = g.MeasureString(OpenSmash.Launcher.UiLocale.Text(note), FB(13 * s), (int)rightW).Height;
                ArtworkTheme.DrawWrapped(g, note, FB(13 * s), ArtworkTheme.Muted, rx - 2 * s, noteY, rightW, noteH + 2 * s);
                noteY += noteH + 12 * s;
            }

            float ay = 588 * s;
            string label = _failedBefore ? "Resume"
                : _succeeded && _jobKind == "install" && !_jobDry ? "Build again"
                : Installed ? "Rebuild"
                : "Set up and build";
            float ax = ActionButton(g, "act:install", label, left, ay, primary: true);
            ax = ActionButton(g, "act:check", "Check files", ax, ay, primary: false);
            ax = ActionButton(g, "act:logs", "Open logs", ax, ay, false);
            if (Installed) ActionButton(g, "act:home", "Back", ax, ay, false);
        }

        float PaintPathRow(Graphics g, string id, string title, string hint, string path, string status, bool? ok, float x, float y, float w)
        {
            float s = _s, h = 112 * s, bw = 92 * s, bh = 36 * s;
            HLine(g, x, x + w, y);
            int buttons = id == "firmware" && !string.IsNullOrEmpty(path) ? 2 : 1;
            float bx = x + w - buttons * bw - (buttons - 1) * 8 * s, tw = bx - x - 20 * s;
            ArtworkTheme.Label(g, title, FB(17 * s, true), ArtworkTheme.Text, x, y + 13 * s, 22 * s);
            ArtworkTheme.DrawText(g, hint, FB(13 * s), ArtworkTheme.Muted, x - 2 * s, y + 36 * s, tw, 20 * s);
            // the folder, then what was found in it (nothing chosen yet: only that)
            bool chosen = !string.IsNullOrEmpty(path);
            float sy = y + 60 * s;
            if (chosen) { ArtworkTheme.DrawPath(g, path, FB(13.5f * s), ArtworkTheme.Text, x - 2 * s, sy, tw, 20 * s); sy += 21 * s; }
            if (buttons == 2) Pill(g, "clear:" + id, "Clear", bx, y + (h - bh) / 2, bw, bh);
            Pill(g, "pick:" + id, "Browse", x + w - bw, y + (h - bh) / 2, bw, bh);
            Color sc = ok == true ? ArtworkTheme.Ready : ok == false ? ArtworkTheme.Bad : ArtworkTheme.Muted;
            StatusMark(g, sc, x, sy + 10 * s);
            ArtworkTheme.DrawText(g, status, FB(13 * s), sc, x + 14 * s, sy, tw - 14 * s, 20 * s);
            return y + h;
        }

        void PaintOption(Graphics g, string id, string label, bool on, float x, float y, float w, float h, string tip)
        {
            float s = _s, room = w - (SwitchW + 16) * s;
            float px = 14.5f * s, th;
            while ((th = g.MeasureString(OpenSmash.Launcher.UiLocale.Text(label), FB(px), (int)room).Height) > h + 2 * s && px > 12 * s) px -= .5f * s;
            var f = FB(px); th = Math.Min(h, th);
            ArtworkTheme.DrawWrapped(g, label, f, ArtworkTheme.Text, x - 2 * s, y + (h - th) / 2, room, th + 2 * s);
            SettingsSwitch(g, x + w, y, h, on, _hover == id ? 1 : 0);
            Hit(id, x, y, w, h);
            _tips[id] = tip;
        }

        void PaintBuild(Graphics g, int W, int H)
        {
            float s = _s, left = 96 * s, right = W - 96 * s;
            bool failed = !_running && !_succeeded;

            string what = _jobKind == "bootstrap" ? "Setup" : _jobKind == "update" ? "Update" : _jobDry ? "Dry run" : "Build";
            string title = _running
                ? (_jobKind == "bootstrap" ? "Getting ready" : _jobKind == "update" ? "Updating" : _jobDry ? "Dry run" : "Building the game")
                : _succeeded
                    ? (_jobKind == "install" && !_jobDry ? "Ready to play" : what + " finished")
                    : what + " stopped";
            string sub = _running
                ? (_jobKind == "bootstrap" ? "Installing a private copy of Python (one time, about 100 MB). Nothing system-wide."
                   : _jobKind == "update" ? "Getting the latest version of OpenSmash."
                   : "This takes 30 minutes to a few hours. You can close the window and pick up later.")
                : _succeeded ? _status
                : "Nothing that finished is lost. Fix the problem below, then resume.";
            PaintSetupHead(g, W, title, sub);

            // Steps
            float lw = 380 * s;
            SectionLabel(g, "Steps", left, 154 * s);
            float y0 = 182 * s, y1 = 566 * s, rowH = 30 * s;
            int visible = Math.Max(1, (int)((y1 - y0) / rowH));
            if (_steps.Count > visible) visible--;                 // the last row says how many are hidden
            int focus = _steps.FindIndex(x => x.State == "run");
            if (focus < 0) focus = _steps.FindIndex(x => x.State == "fail");
            if (focus < 0) focus = _succeeded ? 0 : _steps.FindLastIndex(x => x.State != "wait");
            int first = Math.Clamp(focus - visible / 2, 0, Math.Max(0, _steps.Count - visible));
            int hidden = _steps.Count - Math.Min(_steps.Count, first + visible);
            if (hidden > 0)
                using (var f = ArtworkTheme.Body(12 * s))
                    ArtworkTheme.DrawText(g, $"\u2026and {hidden} more", f, ArtworkTheme.Dim, left + 30 * s, y0 + visible * rowH, lw - 40 * s, rowH);
            if (_steps.Count == 0)
                using (var f = ArtworkTheme.Body(13 * s))
                    ArtworkTheme.DrawText(g, _running ? "Waiting for the first step\u2026" : "No steps ran.", f, ArtworkTheme.Dim, left + 4 * s, y0, lw, rowH);
            for (int i = first; i < Math.Min(_steps.Count, first + visible); i++)
            {
                var st = _steps[i];
                float ry = y0 + (i - first) * rowH;
                if (st.State == "run") using (var p = ArtworkTheme.RoundRect(left, ry, lw, rowH, ArtworkTheme.ControlRadius * s)) using (var b = new SolidBrush(ArtworkTheme.Fade(ArtworkTheme.Text, 0.1f))) g.FillPath(b, p);
                float dx = left + 12 * s, dy = ry + rowH / 2 - 4 * s, dd = 8 * s;
                Color dc = st.State switch
                {
                    "run" => ArtworkTheme.Accent, "done" => ArtworkTheme.Ready, "fail" => ArtworkTheme.Bad, "dry" => ArtworkTheme.Warn, _ => ArtworkTheme.Dim
                };
                if (st.State == "wait")
                    using (var pen = new Pen(ArtworkTheme.Dim, Math.Max(1, 1.2f * s))) g.DrawEllipse(pen, dx, dy, dd, dd);
                else
                    using (var b = new SolidBrush(dc)) g.FillEllipse(b, dx, dy, dd, dd);
                Color tc = st.State switch
                {
                    "run" => ArtworkTheme.Text, "done" => ArtworkTheme.Muted, "fail" => ArtworkTheme.Bad, "dry" => ArtworkTheme.Warn, _ => ArtworkTheme.Dim
                };
                using (var f = ArtworkTheme.Body(14 * s, st.State == "run"))
                    ArtworkTheme.DrawText(g, st.Title, f, tc, left + 30 * s, ry, lw - 110 * s, rowH);
                string t = st.State switch
                {
                    "run" when st.T0 != null => FmtDur((DateTime.Now - st.T0.Value).TotalSeconds),
                    "skip" => "skipped",
                    "dry" => "would run",
                    "fail" => "failed",
                    _ => st.Secs > 0 ? FmtDur(st.Secs) : ""
                };
                using (var f = ArtworkTheme.Body(12 * s))
                    ArtworkTheme.DrawText(g, t, f, st.State == "run" ? ArtworkTheme.Text : ArtworkTheme.Dim, left + lw - 84 * s, ry, 74 * s, rowH, StringAlignment.Far);
                Hit("step:" + i, left, ry, lw, rowH);
                _tips["step:" + i] = st.Title + (st.Msg != "" ? ": " + st.Msg : "");
            }

            // Progress
            float rx = left + lw + 48 * s, rw = right - rx;
            var curNow = _steps.FirstOrDefault(x => x.State == "run");
            double frac = Progress;
            using (var f = ArtworkTheme.Display(60 * s))
                ArtworkTheme.DrawText(g, $"{(int)Math.Round(frac * 100)}%", f, ArtworkTheme.Text, rx - 9 * s, 144 * s, 260 * s, 70 * s);

            float barY = 218 * s, barH = 10 * s;
            using (var p = ArtworkTheme.RoundRect(rx, barY, rw, barH, barH * 0.5f))
            using (var b = new SolidBrush(ArtworkTheme.Fade(ArtworkTheme.Text, 0.12f)))
                g.FillPath(b, p);
            float fw = (float)(rw * frac);
            if (fw >= barH)
                using (var p = ArtworkTheme.RoundRect(rx, barY, fw, barH, barH * 0.5f))
                using (var b = new SolidBrush(failed ? ArtworkTheme.Bad : _succeeded ? ArtworkTheme.Ready : ArtworkTheme.Accent))
                    g.FillPath(b, p);

            var cur = _steps.FirstOrDefault(x => x.State == "run") ?? _steps.FirstOrDefault(x => x.State == "fail");
            string curText = cur == null ? ""
                : cur.Total > 0
                    ? OpenSmash.Launcher.UiLocale.Text(cur.Title) + ": " + (cur.Msg != "" ? cur.Msg + ", " : "") + $"{cur.Done:N0} / {cur.Total:N0}"
                    : OpenSmash.Launcher.UiLocale.Text(cur.Title) + (cur.Msg != "" ? ": " + cur.Msg : "");
            string eta = _running
                ? OpenSmash.Launcher.UiLocale.Format("Elapsed {0}", FmtDur((DateTime.Now - _jobStart).TotalSeconds))
                : _jobEnd > _jobStart ? OpenSmash.Launcher.UiLocale.Format("Took {0}", FmtDur((_jobEnd - _jobStart).TotalSeconds)) : "";
            if (_running && curNow != null && curNow.Total > 0 && curNow.Done > 0 && curNow.T0 != null)
            {
                double f = Math.Clamp(curNow.Done / curNow.Total, 0, 0.999);
                double elap = (DateTime.Now - curNow.T0.Value).TotalSeconds;
                if (f >= 0.03 && elap >= 8) eta += ", " + FmtLeft(elap * (1 - f) / f) + " on this step";
            }
            using (var f = ArtworkTheme.Body(13.5f * s, true))
                ArtworkTheme.DrawText(g, curText, f, failed ? ArtworkTheme.Bad : ArtworkTheme.Text, rx - 2 * s, 234 * s, rw - 260 * s, 26 * s);
            using (var f = ArtworkTheme.Body(12.5f * s))
                ArtworkTheme.DrawText(g, eta, f, ArtworkTheme.Muted, rx + rw - 258 * s, 234 * s, 260 * s, 26 * s, StringAlignment.Far);

            // What stopped it
            float logLabelY = 274 * s;
            if (failed)
            {
                float ey = 270 * s, eh = 104 * s;
                ArtworkTheme.Card(g, rx, ey, rw, eh, s);
                using (var p = ArtworkTheme.RoundRect(rx, ey, rw, eh, ArtworkTheme.PanelRadius * s))
                using (var pen = new Pen(Color.FromArgb(170, 255, 100, 100), Math.Max(1, s)))
                    g.DrawPath(pen, p);
                using (var f = ArtworkTheme.Body(16 * s, true))
                    ArtworkTheme.DrawText(g, "What stopped it", f, ArtworkTheme.Bad, rx + 20 * s, ey + 10 * s, rw - 40 * s, 22 * s);
                using (var f = ArtworkTheme.Body(13 * s, true))
                    ArtworkTheme.DrawWrapped(g, _errMsg, f, ArtworkTheme.Text, rx + 20 * s, ey + 36 * s, rw - 40 * s, 34 * s);
                using (var f = ArtworkTheme.Body(12.5f * s))
                    ArtworkTheme.DrawWrapped(g, _errHint, f, ArtworkTheme.Muted, rx + 20 * s, ey + 70 * s, rw - 40 * s, 30 * s);
                logLabelY = 386 * s;
            }

            // Log
            SectionLabel(g, "Log", rx, logLabelY);
            float ly = logLabelY + 24 * s, lh = y1 - ly;
            ArtworkTheme.Card(g, rx, ly, rw, lh, s);
            Hit("log", rx, ly, rw, lh);
            float lineH = 15 * s;
            int rows = Math.Max(1, (int)((lh - 16 * s) / lineH));
            _logScroll = Math.Clamp(_logScroll, 0, Math.Max(0, _log.Count - rows));
            int start = Math.Max(0, _log.Count - rows - _logScroll);
            using (var f = ArtworkTheme.Mono(11.5f * s))
                for (int i = 0; i < rows && start + i < _log.Count; i++)
                {
                    string line = _log[start + i];
                    Color c = line.StartsWith("ERROR") || line.Contains("FAILED") ? ArtworkTheme.Bad
                        : line.StartsWith("  hint:") ? ArtworkTheme.Warn : ArtworkTheme.Dim;
                    ArtworkTheme.DrawText(g, line, f, c, rx + 14 * s, ly + 8 * s + i * lineH, rw - 28 * s, lineH);
                }

            // Actions
            float ay = 588 * s, ax = left;
            if (_running)
            {
                ax = ActionButton(g, "act:stop", "Stop", ax, ay, false);
                ActionButton(g, "act:logs", "Open logs", ax, ay, false);
            }
            else if (_succeeded)
            {
                if (_jobKind == "install" && !_jobDry)
                    ax = ActionButton(g, "act:continue", Installed ? "Continue" : "Close", ax, ay, true);
                else
                    ax = ActionButton(g, "act:back", "Back", ax, ay, true);
                ActionButton(g, "act:logs", "Open logs", ax, ay, false);
            }
            else
            {
                ax = ActionButton(g, "act:resume", _jobKind == "install" ? "Resume" : "Retry", ax, ay, true);
                if (_jobKind != "bootstrap") ax = ActionButton(g, "act:back", "Back to files", ax, ay, false);
                if (_errAction == "msvc") ax = ActionButton(g, "act:msvc", "Install build tools", ax, ay, false);
                ActionButton(g, "act:logs", "Open logs", ax, ay, false);
            }
        }

        void PaintFooter(Graphics g, int W, int H)
        {
            float s = _s, left = 96 * s, bottom = H - 34 * s;
            using var dark = OnBlack();
            using (var bar = new SolidBrush(Color.Black)) g.FillRectangle(bar, 0, H - StatusH * s, W, StatusH * s);
            Hatch(g, 0, H - StatusH * s, W, StatusH * s, .07f);
            string text = _tips.TryGetValue(_hover, out var tip) && _modal == null ? tip : _status;
            Color col = text == _status ? ArtworkTheme.Muted : ArtworkTheme.Text;
            Color dot = text != _status ? ArtworkTheme.Muted : _running ? ArtworkTheme.Accent : _statusColor.R > 150 && _statusColor.G < 130 ? ArtworkTheme.Bad : ArtworkTheme.Ready;
            StatusMark(g, dot, left, bottom + 14 * s);
            using (var f = ArtworkTheme.Body(13.5f * s))
                ArtworkTheme.DrawText(g, text, f, col, left + 15 * s, bottom, W - 2 * left - 15 * s, 28 * s);
        }

        void PaintModal(Graphics g, int W, int H)
        {
            var m = _modal!;
            float s = _s;
            _hits.Clear();
            using (var b = new SolidBrush(Color.FromArgb(180, 0, 0, 0))) g.FillRectangle(b, 0, 0, W, H);

            float mw = (m.Mid != "" ? 720 : 540) * s, pad = 26 * s;
            float bodyH;
            using (var f = ArtworkTheme.Body(13.5f * s))
                bodyH = Math.Min(260 * s, g.MeasureString(m.Body, f, (int)(mw - 2 * pad)).Height + 4 * s);
            float mh = 60 * s + 22 * s + bodyH + 24 * s + 44 * s + pad;
            float mx = (W - mw) / 2, my = (H - mh) / 2;

            ArtworkTheme.Card(g, mx, my, mw, mh, s);
            PromptHead(g, m.Title, mx, my, mw);
            using (var f = ArtworkTheme.Body(13.5f * s))
                ArtworkTheme.DrawWrapped(g, m.Body, f, ArtworkTheme.Muted, mx + pad, my + 82 * s, mw - 2 * pad, bodyH);

            float gap = 12 * s, bh = 44 * s, by = my + mh - pad - bh;
            int nBtn = 1 + (m.Mid != "" ? 1 : 0) + (m.No != "" ? 1 : 0);
            float bw = Math.Min(190 * s, (mw - 2 * pad - gap * (nBtn - 1)) / nBtn);
            float yesX = mx + mw - pad - bw;
            ArtworkTheme.Button(g, m.Yes, yesX, by, bw, bh, s, primary: true, hot: _hover == "modal:yes");
            Hit("modal:yes", yesX, by, bw, bh);
            float left = yesX;
            if (m.Mid != "")
            {
                left -= gap + bw;
                ArtworkTheme.Button(g, m.Mid, left, by, bw, bh, s, primary: false, hot: _hover == "modal:mid");
                Hit("modal:mid", left, by, bw, bh);
            }
            if (m.No != "")
            {
                left -= gap + bw;
                ArtworkTheme.Button(g, m.No, left, by, bw, bh, s, primary: false, hot: _hover == "modal:no");
                Hit("modal:no", left, by, bw, bh);
            }
        }
}

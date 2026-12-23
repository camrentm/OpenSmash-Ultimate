// SPDX-License-Identifier: GPL-3.0-or-later
// What both launchers read from an update's output and say about it (OpenSmash.Launcher's LauncherForm.ForcedUpdate.cs and
// LauncherForm.cs, OpenSmash.Avalonia's StartUpdate.cs): the forced update's switch, how long the game's rebuild takes, the
// build's percent and time left, and the folder it still needs. No window code.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace OpenSmash.Core
{
    public static class UpdateText
    {
        /// <summary>OPENSMASH_FORCED_UPDATE: anything but "0" = on</summary>
        public static bool ForcedUpdateSwitch(string variable) => (variable ?? "").Trim() != "0";

        /// <summary>{0}: minutes on a 6-core PC</summary>
        public const string RecompileNote =
            "This update recompiles the game once: about {0} min on a 6-core PC, longer on slower ones. Leave OpenSmash open: it carries on at the next start if it is closed.";

        /// <summary>What the start screen says before the game's update: the release's game_build (opensmash-release.json, 0.6.0
        /// on), else nothing.</summary>
        public static string GameBuildNote(string kind, int minutes)
        {
            if (kind == "recompile")
                return string.Format(RecompileNote, minutes > 0 ? minutes : 10);
            if (kind == "runtime") return "A short update: about a minute.";
            if (kind == "none") return "A short update: only the files that changed.";
            return "";
        }

        /// <summary>The build writes the game's C again (tools/progress.py: "(writing the C code: main, 1 of 106 modules)").</summary>
        public static bool WritesC(string line) => line.Contains("(writing the C code: ", StringComparison.Ordinal);

        /// <summary>The build's own estimate in a line of it ("about 22 min left", tools/progress.py time_left), or "".</summary>
        public static string TimeLeft(string line)
        {
            var left = Regex.Match(line ?? "", @"about (?:\d+ h )?\d+ min left");
            return left.Success ? left.Value : "";
        }

        /// <summary>The percent a line of the build says, or -1.</summary>
        public static int Percent(string line)
        {
            var percent = Regex.Match(line ?? "", @"(?:^LOG percent (\d{1,3})$)|(?:\]\s+(\d{1,3})%)|(?: — (\d{1,3})%,)");
            if (!percent.Success) return -1;
            return int.TryParse(percent.Groups.Cast<Group>().Skip(1).First(g => g.Success).Value, out int pct) ? Math.Clamp(pct, 0, 100) : -1;
        }

        /// <summary>The list in a release's Markdown text: its bullets, with the headings that have some. A text with no list
        /// (the release workflow's own line on what to download) gives nothing.</summary>
        public static List<(bool Heading, string Text)> NoteLines(string markdown)
        {
            var lines = new List<(bool Heading, string Text)>();
            bool inBullet = false;
            foreach (string raw in Regex.Replace(markdown ?? "", @"<!--.*?-->", "", RegexOptions.Singleline).Replace("\r", "").Split('\n'))
            {
                var heading = Regex.Match(raw, @"^\s{0,3}#{1,6}\s+(.+?)\s*#*$");
                var bullet = Regex.Match(raw, @"^\s*(?:[-*+]|\d+[.)])\s+(.+)$");
                if (heading.Success || bullet.Success)
                {
                    inBullet = bullet.Success;
                    string text = PlainText(heading.Success ? heading.Groups[1].Value : bullet.Groups[1].Value);
                    if (heading.Success && lines.Count > 0 && lines[^1].Heading) lines.RemoveAt(lines.Count - 1);   // (nothing under it)
                    if (text.Length > 0) lines.Add((heading.Success, text)); else inBullet = false;
                }
                else if (inBullet && raw.StartsWith("  ", StringComparison.Ordinal) && raw.Trim().Length > 0)   // (a bullet's next line)
                    lines[^1] = (false, lines[^1].Text + " " + PlainText(raw));
                else inBullet = false;
                if (lines.Count >= 60) break;
            }
            if (lines.Count > 0 && lines[^1].Heading) lines.RemoveAt(lines.Count - 1);
            if (lines.Count > 0 && lines[0].Heading) { if (lines.Count(l => l.Heading) == 1) lines.RemoveAt(0); }   // (the screen has a title)
            return lines;
        }

        static string PlainText(string markdown)
        {
            string text = Regex.Replace(markdown, @"!\[[^\]]*\]\([^)]*\)", "");
            text = Regex.Replace(text, @"\[([^\]]+)\]\([^)]*\)", "$1");
            text = Regex.Replace(text, @"\s+by @\S+ in https?://\S+$", "");   // (GitHub's own list of pull requests)
            text = Regex.Replace(text, @"\s*\((?:#\d+(?:,\s*)?)+\)", "");
            return Regex.Replace(text, @"\*\*|`", "").Trim();
        }

        /// <summary>The folder the update's build stopped for ("game" or "keys": tools/build_game.py need_folder), or null.</summary>
        public static string NeededFolder(string output)
        {
            var m = Regex.Matches(output ?? "", @"(?m)^\s*__OPENSMASH_NEED_FOLDER__ (game|keys)\s*$");
            return m.Count > 0 ? m[m.Count - 1].Groups[1].Value : null;
        }

        /// <summary>The last line after the first that names an error, or "" (a step's message is "it stopped" and then the end
        /// of its output).</summary>
        public static string ErrorLine(string message) =>
            (message ?? "").Replace("\r", "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Skip(1)
                .LastOrDefault(l => Regex.IsMatch(l, @"\b(error|failed|fatal|cannot|could not|denied|in use)\b", RegexOptions.IgnoreCase)) ?? "";
    }
}

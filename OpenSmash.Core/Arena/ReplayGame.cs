// SPDX-License-Identifier: GPL-3.0-or-later
// A recorded match watched in OpenSmash's own game (runtime/hle_replay.c, SSBU_REPLAY): what the game needs for it. The game walks its
// menus by itself, unseen, sets up the same match and shows its window once the fighters stand on the stage. It plays on a copy of the
// player's save, which is made anew each time: nothing of a replay gets into the real one.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace OpenSmash.Core.Arena
{
    public static class ReplayGame
    {
        /// <summary>the game and the replay fit: two fighters and a stage this game has by name, and nobody who changes into another
        /// fighter on the way (Pyra and Mythra, the Trainer's Pokémon: hle_replay.c leads the one each player begins with)</summary>
        public static bool Fits(ReplayFile r) => r.Players.Count == 2 && ReplayScript.Match(r) != null && !r.Frames.Any(f => Enumerable.Range(0, r.Players.Count).Any(i => f.Main[i] == null && f.Of(i) != null));

        /// <summary>this build of the game can do it (one made before hle_replay.c would start as for playing, menus and all)</summary>
        public static bool Knows(string executable)
        {
            byte[] sign = Encoding.ASCII.GetBytes("SSBU_REPLAY_HIDE"), part = new byte[1 << 20]; int kept = 0;
            using var f = new FileStream(executable, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            for (int n; (n = f.Read(part, kept, part.Length - kept)) > 0;)
            {
                int have = kept + n; if (part.AsSpan(0, have).IndexOf(sign) >= 0) return true;
                kept = Math.Min(sign.Length - 1, have); Array.Copy(part, have - kept, part, 0, kept);
            }
            return false;
        }

        public static string Folder(string root) => Path.Combine(root, "build", "replay_play");
        public static bool HasSave(string root) => File.Exists(CompleteSave.SaveFile(root));

        /// <summary>the copy of the save and the match in the game's form; what the game is to be started with</summary>
        public static Dictionary<string, string> Prepare(string root, string replay)
        {
            var r = ReplayFile.Read(replay); if (!Fits(r)) throw new NotSupportedException("a match the game can't set up");
            string at = Folder(root), save = Path.Combine(at, "save"); if (Directory.Exists(at)) Directory.Delete(at, true); Directory.CreateDirectory(save);
            Copy(CompleteSave.SaveDir(root), Path.Combine(save, CompleteSave.User));
            // (everything unlocked and nothing new to announce: a notice would stand in the way of the menus' walk)
            string file = CompleteSave.SaveFile(at); byte[] bytes = File.ReadAllBytes(file); if (CompleteSave.CompleteIn(bytes, DateTime.Now) != null) File.WriteAllBytes(file, bytes);
            string script = Path.Combine(at, "match.osrp"); ReplayScript.Write(r, script);
            return new()
            {
                ["SSBU_DATA_ROOT"] = at, ["SSBU_REPLAY"] = script, ["SSBU_REPLAY_HIDE"] = "1", ["SSBU_DEBUG_MATCH"] = ReplayScript.Match(r), ["SSBU_SEQ"] = Walk,
                ["SSBU_DEBUG_END"] = (r.Frames.Max(f => f.Number) + 45).ToString(CultureInfo.InvariantCulture),   // (a moment after the last recorded frame)
                ["SSBU_FIXED_SEED"] = "1", ["SSBU_DETERMINISTIC"] = "1", ["SSBU_SPEED"] = "1", ["SSBU_RUNAHEAD"] = "0", ["SSBU_FRAME_RATE"] = "60", ["SSBU_MOTION"] = "off",
                ["SSBU_SKIP_MOVIES"] = "1", ["SSBU_ERROR_DIALOG"] = "0", ["SSBU_DISCORD"] = "0", ["SSBU_NEWS"] = "0", ["SSBU_RESULTS_LOBBY"] = "off",
            };
        }

        // From the title to the match (runtime/input_seq.h): each menu is known by how much is drawn in it. SSBU_DEBUG_MATCH puts in the
        // fighters and the stage, whatever is picked on the way.
        const string Walk = "@movie @draws:430-520/30 30:A @until:400-3000/40:A/150 300:A 300:A 300:A @until:2700-3400/30:A/300 60:SUP/30 20:SLEFT/18 30:A 90:PLUS 100:A @fight 1000000";

        static void Copy(string from, string to)
        {
            Directory.CreateDirectory(to);
            foreach (string f in Directory.GetFiles(from)) File.Copy(f, Path.Combine(to, Path.GetFileName(f)));
            foreach (string d in Directory.GetDirectories(from)) Copy(d, Path.Combine(to, Path.GetFileName(d)));
        }
    }
}

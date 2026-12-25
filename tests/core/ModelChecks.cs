// SPDX-License-Identifier: GPL-3.0-or-later
// The models of a recorded match: OpenSmash.Core/Arena/ReplayModels.cs, with the made-up ones of ModelSample.cs and, where
// a script can be a program, a stand-in for SSBU Arena's tool.
using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading;
using OpenSmash.Core.Arena;

static class ModelChecks
{
    public static void Run(Action<bool, string> check)
    {
        string dir = Path.Combine(Path.GetTempPath(), "opensmash-models-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(dir);
        try { Reading(check, dir); Places(check, dir); Tool(check, dir); }
        finally { Directory.Delete(dir, true); }
    }
    static bool Near(Vector3 a, Vector3 b) => (a - b).Length() < .001f;

    static void Reading(Action<bool, string> check, string dir)
    {
        string install = Path.Combine(dir, "read"), build = Path.Combine(install, "build"), match = Path.Combine(dir, "a.ssbv"); ReplayChecks.Small(match);
        check(ReplayModels.Made(build, match) == null, "models: none are there yet"); ModelSample.Make(build, match);
        var (m, why) = ReplayModels.Load(install, match, () => check(false, "models: what is there is not made again"), default).Result;
        check(why == null && m.Fighters.Length == 2 && m.Fighters.All(f => f != null) && m.Stage != null && m.Objects.ContainsKey((5, 3)) && m.Fighters[1].Scale == 1.1f, "models: fighters, stage and item of a match are read " + why);
        var a = m.Fighters[0]; var body = a.Model.Meshes[0]; var skin = new Matrix4x4[a.Model.Parent.Length];
        check(a.Model.Meshes.Count == 4 && a.Model.Meshes[3].Eye && body.Points.Length == body.Weights.Length / 4 && a.Motions.Count == 16, "models: meshes, weights and motions");
        a.Pose(null, 0, skin); check(skin.All(s => Near(Vector3.Transform(new Vector3(1, 2, 3), s), new Vector3(1, 2, 3))), "models: at rest no bone moves anything");
        // (the arm's bone turned a quarter about x: what was below it is behind it)
        var turn = new ReplayMotion(); turn.Bones[4] = new[] { new ReplayMotion.Place { Scale = Vector3.One, Turn = Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2), At = new Vector3(2.1f, 1.6f, 0) } };
        a.Pose(turn, 99, skin); var shoulder = new Vector3(2.1f, 10.2f, 0); check(Near(Vector3.Transform(shoulder - Vector3.UnitY, skin[4]), shoulder - Vector3.UnitZ) && Near(Vector3.Transform(shoulder - Vector3.UnitY, skin[5]), shoulder - Vector3.UnitZ) && Near(Vector3.Transform(shoulder, skin[2]), shoulder), "models: a bone takes the ones below it along, a frame past the end is the last one");
        var travel = new ReplayMotion(); travel.Bones[0] = new[] { new ReplayMotion.Place { Scale = Vector3.One, Turn = Quaternion.Identity, At = new Vector3(0, 0, 50) } }; a.Pose(travel, 0, skin); check(Near(Vector3.Transform(Vector3.Zero, skin[0]), Vector3.Zero), "models: the way a motion travels is left to the recorded place");
        var sword = a.Model.Meshes[2]; check(!ReplayActor.Shows(a.Model, sword, a.Motion(ReplayNames.Hash40("wait")), 3) && ReplayActor.Shows(a.Model, sword, a.Motion(ReplayNames.Hash40("attack_s4_s")), 3) && a.Motion(ReplayNames.Hash40("entry")) == null, "models: a motion shows and hides parts, an empty one is none");
        var all = File.ReadAllBytes(Path.Combine(build, "replay_assets", "red_c00_v5", "model.rvm")); int bad = 0; string cut = Path.Combine(dir, "cut"); Directory.CreateDirectory(cut);
        foreach (int n in new[] { 0, 3, 8, 200, all.Length / 2, all.Length - 1 }) { File.WriteAllBytes(Path.Combine(cut, "model.rvm"), all[..n]); try { ReplayModel.Read(cut); } catch (Exception e) when (e is IOException || e is InvalidDataException) { bad++; } }
        check(bad == 6, "models: one that is cut short is said to be damaged");
        Directory.Delete(Path.Combine(build, "replay_assets", "blue_m5"), true); check(ReplayModels.Made(build, match) == null, "models: a removed folder is made again");
    }

    static void Places(Action<bool, string> check, string dir)
    {
        // a stage of four parts, and a match with three platforms and a floor
        string at = Path.Combine(dir, "stage"); ModelSample.Make(Path.Combine(dir, "s", "build"), "x.ssbv"); Directory.Move(Path.Combine(dir, "s", "build", "replay_assets", "stage3_battlefield"), at);
        ReplayFile Match(params (float X1, float Y1, float X2, float Y2, int Flags)[] lines)
        {
            var r = new ReplayFile(); foreach (var l in lines) r.Lines.Add(new ReplayLine { X1 = l.X1, Y1 = l.Y1, X2 = l.X2, Y2 = l.Y2, Flags = l.Flags });
            r.Frames.Add(new ReplayFrame { Number = 5000, Main = Array.Empty<ReplayBody>(), LinesOn = ulong.MaxValue, Lines = r.Lines.Select(l => new[] { l.X1, l.Y1, l.X2, l.Y2 }).ToArray() }); return r;
        }
        Vector2?[] Now(ReplayFile r) => ReplayStage.Read(at).Places(r, r.Frames[0]);
        var one = Match((-90, 0, 90, 0, 1), (-20, 30, 20, 30, 3)); check(Now(one).All(p => p == Vector2.Zero), "models: a stage stands where it is");
        File.WriteAllText(Path.Combine(at, "moving.txt"), "1 2 5.0 10.0"); one.Frames[0].Lines[1] = new[] { 20f, 31, 60, 31 }; var moved = Now(one); check(moved[0] == Vector2.Zero && moved[1] == new Vector2(35, 21) && moved[2] == moved[1] && moved[3] == Vector2.Zero, "models: a platform that moves goes with its line");
        one.Frames[0].LinesOn = 1; check(Now(one)[1] == null, "models: and is gone with it"); File.Delete(Path.Combine(at, "moving.txt"));
        File.WriteAllLines(Path.Combine(at, "platforms.txt"), new[] { "1.5", "village_L 1", "village_C 2", "city_R 3" }); var town = Match((-90, 0, 90, 0, 1), (-60, 30, -40, 30, 3), (-10, 50, 10, 50, 3)); var on = Now(town); check(on[1] == new Vector2(-50, 28.5f) && on[2] == new Vector2(0, 48.5f) && on[3] == null, "models: each platform on its own line"); File.Delete(Path.Combine(at, "platforms.txt"));
        File.WriteAllLines(Path.Combine(at, "forms.txt"), new[] { "normal 1", "ice 2", "ground 3" });
        bool[] Form(params (float, float, float, float, int)[] lines) => Now(Match(lines)).Select(p => p != null).ToArray(); const int later = 400 << 8;
        check(Form((-90, 0, 90, 0, 1), (-60, 25, -20, 25, 3)).SequenceEqual(new[] { true, true, false, false }) && Form((-90, 0, 90, 0, 1), (-95, 0, 95, 2, 1 | later)).SequenceEqual(new[] { true, false, true, false }) && Form((-90, 0, 90, 0, 1), (-15, 40, 15, 40, 3 | later)).SequenceEqual(new[] { true, false, false, true }) && Form((-90, 0, 90, 0, 1)).SequenceEqual(new[] { true, false, false, false }), "models: a stage's transformations by the lines that are there");
    }

    static void Tool(Action<bool, string> check, string dir)
    {
        string install = Path.Combine(dir, "tool"), build = Path.Combine(install, "build"), match = Path.Combine(dir, "with space.ssbv"); ReplayChecks.Small(match); Directory.CreateDirectory(build);
        (ReplayModels Models, string Why) Load(CancellationToken stop = default, Action making = null) => ReplayModels.Load(install, match, making, stop).Result;
        check(ReplayModels.Tool(install, build, match) == null && Load().Why.Contains("not there"), "models: an install without the tool says so");
        string python = Path.Combine(install, "deps", "python", "python.exe"), script = Path.Combine(install, "tools", "replay", "replay_assets.py"), romfs = Path.Combine(dir, "game files", "romfs");
        foreach (string f in new[] { python, script, Path.Combine(romfs, "data.arcl") }) { Directory.CreateDirectory(Path.GetDirectoryName(f)); File.WriteAllText(f, ""); }
        check(ReplayModels.Tool(install, build, match) == null, "models: nor without the game's files");
        File.WriteAllText(Path.Combine(build, "state.json"), "{\"version\":1,\"dump\":{\"title\":\"x\",\"romfs\":" + System.Text.Json.JsonSerializer.Serialize(romfs) + "}}");
        var start = ReplayModels.Tool(install, build, match); check(start != null && start.FileName == python && start.WorkingDirectory == install && start.CreateNoWindow && start.ArgumentList.SequenceEqual(new[] { "-B", script, "--arc", Path.Combine(romfs, "data.arc"), "--out", Path.Combine(build, "replay_assets"), "--replay", match }), "models: the tool gets the game's files, also when they are only linked");
        if (OperatingSystem.IsWindows()) return;
        void Says(string text) { File.WriteAllText(python, "#!/bin/sh\n" + text + "\n"); File.SetUnixFileMode(python, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute); }
        ModelSample.Make(Path.Combine(dir, "made"), match); bool told = false;
        Says("echo it broke >&2; exit 3"); var broke = Load(); check(broke.Models == null && broke.Why.Contains("exit code 3") && broke.Why.Contains("it broke"), "models: a tool that fails is quoted");
        Says("sleep 30"); using (var stop = new CancellationTokenSource(300)) { var t = System.Diagnostics.Stopwatch.StartNew(); bool left = false; try { Load(stop.Token); } catch (AggregateException e) when (e.InnerException is OperationCanceledException) { left = true; } check(left && t.ElapsedMilliseconds < 8000, "models: a replay that is left stops the tool"); }
        Says("cp -r '" + Path.Combine(dir, "made", "replay_assets") + "' \"$6\""); var made = Load(making: () => told = true); check(told && made.Why.Contains("with OpenSmash's additions") && made.Models.Fighters.Length == 2 && made.Models.Fighters[0].Model.Meshes[0].Look == ModelLook.Unknown, "models: made by the tool, then read; without what ours adds when only its own way works " + made.Why);
        // (ours: a folder and a list of its own, and how each mesh is seen through)
        string ours = Path.Combine(dir, "ours"); Directory.Move(Path.Combine(dir, "made", "replay_assets"), ours); Directory.Move(Path.Combine(ours, "replays5"), Path.Combine(ours, "replays1")); File.WriteAllLines(Path.Combine(ours, "red_c00_v5", "looks.txt"), new[] { "cut front", "blend both", "solid both", "blend front" });
        Says("test -s \"$2\" && test \"$OPENSMASH_ARENA_TOOLS\" = '" + Path.GetDirectoryName(script) + "' && cp -r '" + ours + "/.' \"$6\""); var better = Load(); var meshes = better.Models?.Fighters[0].Model.Meshes;
        check(better.Why == null && meshes != null && meshes.Select(m => (m.Look, m.BothSides)).SequenceEqual(new[] { (ModelLook.Cut, false), (ModelLook.Blend, true), (ModelLook.Solid, true), (ModelLook.Blend, false) }), "models: made by the tool with OpenSmash's additions " + better.Why);
        told = false; Load(making: () => told = true); check(!told, "models: the second time they are there");
    }
}

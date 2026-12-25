// SPDX-License-Identifier: GPL-3.0-or-later
// How a fighter of a recorded match stands in each frame. The file says which motion they are in and which way they face; what
// the game does between two motions is not in it and is worked out here: it mixes the first frames of a motion with the one
// before, turns a body round over some frames, and moves it within a motion. The rules were found by comparing the bones with
// the hurt boxes of recorded matches, which are where the game had them (Mario, Link, Yoshi, Donkey Kong, the Ice Climbers, Steve).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace OpenSmash.Core.Arena
{
    public sealed class ReplayPoses
    {
        // From: the step whose pose stays while the new one comes in; Old: the motion that runs on instead
        struct Step { public ReplayBody Body; public float Facing, Swing, Fall, Weight, OldFrame; public int From; public ReplayMotion Old; }

        static ulong Name(string motion) => ReplayNames.Hash40(motion) & 0xffffffffff;
        static readonly ulong Wait = Name("wait");
        static readonly HashSet<ulong> Walks = new HashSet<ulong> { Name("walk_slow"), Name("walk_middle"), Name("walk_fast") };
        static readonly Dictionary<ulong, (ulong Front, ulong Back)> Falls = new[] { "fall", "fall_aerial" }.ToDictionary(Name, n => (Name(n + "_f"), Name(n + "_b")));
        // (degrees about the upright axis, frame by frame from the one in which the recorded facing changes)
        static readonly float[] SwingHit = { 180, 180, 180, 180, 175, 165, 150, 130, 105, 75, 40 }, SwingLand = { 180, 144, 104, 66, 42, 27, 14, 6 }, SwingSmash = SwingLand[2..], SwingOnce = { 180 };
        // (Steve's limbs hang from code, not from his motions: the joint, what follows it stiffly, its hurt box, and how far down that one ends)
        static readonly (string Joint, string Far, int Part, float End)[] Limbs = { ("ShoulderR", "ArmR", 4, 1.6f), ("ShoulderL", "ArmL", 5, 1.6f), ("LegR", "KneeR", 8, 2), ("LegL", "KneeL", 9, 2) };

        readonly ReplayActor _actor; readonly Step[] _steps; readonly int[] _at; readonly (int Joint, int Far, int Part, float End, bool[] Below)[] _limbs = Array.Empty<(int, int, int, float, bool[])>();

        /// <summary>body: the one of a frame, null where it is not there</summary>
        public ReplayPoses(ReplayActor actor, ReplayFile r, Func<ReplayFrame, ReplayBody> body)
        {
            _actor = actor; _at = new int[r.Frames.Count]; var steps = new List<Step>(r.Frames.Count); var number = new List<int>(r.Frames.Count);
            for (int i = 0; i < _at.Length; i++) { _at[i] = -1; if (body(r.Frames[i]) is { } b) { _at[i] = steps.Count; steps.Add(new Step { Body = b, Facing = b.Facing < 0 ? -1 : 1, Weight = 1, From = -1 }); number.Add(i); } }
            _steps = steps.ToArray(); Work(number);
            if (actor.Model.Names is { } names && Path(actor.Model.Folder).StartsWith("pickel_", StringComparison.Ordinal))
                _limbs = Limbs.Select(l => (Array.IndexOf(names, l.Joint), Array.IndexOf(names, l.Far), l.Part, l.End)).Where(l => l.Item1 >= 0 && l.Item2 >= 0).Select(l => (l.Item1, l.Item2, l.Part, l.End, Below(l.Item1))).ToArray();
            static string Path(string folder) => System.IO.Path.GetFileName(folder ?? "") ?? "";
        }
        bool[] Below(int joint) => Enumerable.Range(0, _actor.Model.Parent.Length).Select(b => { for (int deep = 0; b >= 0 && deep < 1000; deep++, b = _actor.Model.Parent[b]) if (b == joint) return true; return false; }).ToArray();

        void Work(List<int> number)
        {
            int n = _steps.Length; var held = new bool[n]; float before = 0, went = 0; int since = 0, over = 0; bool still = false, blends = false, runs = false; int from = -1; ReplayMotion old = null; float oldFrame = 0, rate = 1; bool oldLoops = false;
            ulong Of(int t) => _steps[t].Body.Motion & 0xffffffffff; int Status(int t) => _steps[t].Body.Status; float Way(int t) => _steps[t].Body.Facing < 0 ? -1 : 1;
            for (int t = 0; t < n; t++)
            {
                ref var s = ref _steps[t]; var (flags, blend) = _actor.Row(Of(t)); bool next = t > 0 && number[t] == number[t - 1] + 1, changed = !next || Of(t) != Of(t - 1), again = changed || s.Body.MotionFrame < _steps[t - 1].Body.MotionFrame - .01f;
                // a motion that turns the body itself: the facing from before it, to its end
                bool turns = (flags & 0x401) != 0 && !(Status(t) is >= 70 and <= 75);
                if (t == 0) before = Way(0); else if (changed || turns && again) before = Way(t - 1);
                if (turns) { s.Facing = before; held[t] = true; }

                float speed = next ? s.Body.X - _steps[t - 1].Body.X : 0, more = speed - went; went = speed;
                if (next && Falls.ContainsKey(Of(t)))
                {   // (which way the player holds is not recorded; how the body gets faster tells it)
                    float to = Math.Abs(more) > .02f ? Math.Sign(more) : Math.Abs(speed) > .5f ? Math.Sign(speed) : 0;
                    s.Fall = .9f * (Falls.ContainsKey(Of(t - 1)) ? _steps[t - 1].Fall : 0) + .1f * to * Way(t);
                }

                if (!next) { blends = false; continue; }
                bool hit = Status(t) is >= 71 and <= 73; ulong was = Of(t - 1);
                if (hit && again) (blends, still, runs, from, since, over) = (true, true, false, t - 1, -1, Status(t) == 71 && s.Body.Situation == 0 ? 3 : 6);
                else if (changed)
                {
                    float ran = t > 1 && Of(t - 2) == was ? Math.Clamp(_steps[t - 1].Body.MotionFrame - _steps[t - 2].Body.MotionFrame, 0, 3) : 1; int wasFlags = _actor.Row(was).Flags;
                    bool loops = (wasFlags & 6) != 0 || was == Wait, ended = !loops && _steps[t - 1].Body.MotionFrame + Math.Max(ran, 1) >= (_actor.Motion(was)?.Last ?? 0);
                    if (Walks.Contains(Of(t)) && Walks.Contains(was) && blends) { }        // (the running change goes on, towards the new walk)
                    else if (hit && Status(t - 1) is >= 71 and <= 73) { }
                    else
                    {
                        (blends, still, runs, since, over) = (blend > 0, false, true, 0, blend);
                        if (!ended && (wasFlags & 0x401) == 0) (old, oldFrame, rate, oldLoops) = (_actor.Motion(was), _steps[t - 1].Body.MotionFrame, ran, loops);
                        else if (ended && Walks.Contains(Of(t))) (old, oldFrame, rate, oldLoops) = (_actor.Motion(Wait), -1, 1, true);
                        else blends = false;
                        if (old == null) blends = false;
                    }
                }
                if (!blends) continue;
                if (++since >= over) { blends = false; continue; }
                s.Weight = Math.Max(0, (float)since / over);
                if (still) s.From = from;
                else if (runs) { float f = oldFrame + rate * since; if (oldLoops && old.Last > 0 && f > old.Last) f %= old.Last; (s.Old, s.OldFrame) = (old, Math.Clamp(f, 0, old.Last)); }
            }
            // a facing that changes within any other motion: the body swings round, also on through the next motions
            for (int t = 1; t < n; t++)
            {
                if (Way(t) == Way(t - 1) || number[t] != number[t - 1] + 1 || held[t]) continue; bool changed = Of(t) != Of(t - 1);
                var way = Status(t) switch { >= 71 and <= 73 => SwingHit, >= 22 and <= 25 when changed => SwingLand, >= 45 and <= 47 => SwingSmash, _ => changed ? SwingOnce : Array.Empty<float>() };
                if (way == SwingSmash) _steps[t - 1].Swing = -36;     // (the frame before has the old facing yet)
                for (int j = 0; j < way.Length && t + j < n && (j == 0 || Way(t + j) == Way(t) && !held[t + j]); j++) _steps[t + j].Swing = way[j];
            }
        }

        /// <summary>each bone from where it rests to where it is in this frame of the match, which way the body faces (1 or -1) and how far
        /// it has still to swing round (radians about the upright axis). False: not there, or its motion has no animation</summary>
        public bool Pose(int frame, Matrix4x4[] skin, out float facing, out float swing)
        {
            (facing, swing) = (1, 0); int at = frame >= 0 && frame < _at.Length ? _at[frame] : -1; if (at < 0 || _actor.Motion(_steps[at].Body.Motion) == null) return false;
            var s = _steps[at]; (facing, swing) = (s.Facing, s.Swing * MathF.PI / 180); var world = new Matrix4x4[skin.Length]; _actor.World(Places(at, 0), world);
            if (swing == 0) foreach (var l in _limbs) Hang(world, l, s);
            _actor.Skin(world, skin); return true;
        }

        ReplayMotion.Place[] Places(int at, int deep)
        {
            ref var s = ref _steps[at]; ulong id = s.Body.Motion & 0xffffffffff; float frame = s.Body.MotionFrame; var to = new ReplayMotion.Place[_actor.Model.Parent.Length];
            _actor.Places(_actor.Motion(id), frame, to, (_actor.Row(id).Flags & 4) == 0);
            if (Math.Abs(s.Fall) > .01f && Falls.TryGetValue(id, out var ways) && _actor.Motion(s.Fall > 0 ? ways.Front : ways.Back) is { } side)
            { var lean = new ReplayMotion.Place[to.Length]; _actor.Places(side, frame, lean, (_actor.Row(s.Fall > 0 ? ways.Front : ways.Back).Flags & 4) == 0); for (int i = 0; i < to.Length; i++) to[i] = ReplayMotion.Mix(to[i], lean[i], Math.Abs(s.Fall)); }
            ReplayMotion.Place[] old = null;
            if (s.Old != null) { old = new ReplayMotion.Place[to.Length]; _actor.Places(s.Old, s.OldFrame, old, false); }
            else if (s.From >= 0 && deep < 8 && _actor.Motion(_steps[s.From].Body.Motion) != null) old = Places(s.From, deep + 1);
            if (old != null) for (int i = 0; i < to.Length; i++) { var goes = to[i].At; to[i] = ReplayMotion.Mix(old[i], to[i], s.Weight); if (_actor.Model.Parent[i] < 0) to[i].At = goes; }
            return to;
        }

        // The limb turned about its joint, forwards and up, until its end is where the recorded hurt box ends.
        void Hang(Matrix4x4[] world, (int Joint, int Far, int Part, float End, bool[] Below) l, in Step s)
        {
            var box = s.Body.Hurts.Where(h => h.Part == l.Part).Cast<ReplayHurt?>().FirstOrDefault(); if (box is not { } h || !(_actor.Scale > 0)) return;
            var joint = world[l.Joint].Translation; var end = Vector3.Transform(new Vector3(l.End, 0, 0), world[l.Far]) - joint;
            float forward = (h.X2 - s.Body.X) * s.Facing / _actor.Scale - joint.Z, up = (h.Y2 - s.Body.Y) / _actor.Scale - joint.Y, by = MathF.Atan2(forward, up) - MathF.Atan2(end.Z, end.Y); if (!float.IsFinite(by)) return;
            var turn = Matrix4x4.CreateRotationX(by, joint); for (int i = 0; i < world.Length; i++) if (l.Below[i]) world[i] *= turn;
        }
    }
}

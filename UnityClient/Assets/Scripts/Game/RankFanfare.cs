using System;
using System.Collections.Generic;
using SharedLogic;

namespace Ricochet.Client.Game
{
    /// <summary>
    /// The timing and music of reaching a rank or division: every rank has its own, and the board's animation (AppUI.RankScenes)
    /// moves by these. They share the pulse of a shortest solve's tune (<see cref="SolveChime"/>) and its closing chord, always the
    /// last thing heard. Notes are the board's (<see cref="BoardScale"/>: 0, 5, 10 and 15 are home); times are seconds from when
    /// the old badge is there.
    /// </summary>
    public static class RankFanfare
    {
        public readonly struct Note
        {
            public readonly float At, Volume;
            public readonly int Pitch;
            public readonly RobotColor Robot;
            /// <summary>Left to sound on.</summary>
            public readonly bool Rings;

            public Note(float at, int pitch, RobotColor robot, float volume, bool rings = false)
            {
                (At, Pitch, Robot, Volume, Rings) = (at, pitch, robot, volume, rings);
            }
        }

        public sealed class Tune
        {
            /// <summary>When the new badge is there, the closing chord sounds, and the badge leaves.</summary>
            public readonly float Pop, Finish, Leaves;
            private readonly (float Heard, float Drawn)[] _clock;
            public readonly List<Note> Notes = new List<Note>();
            public readonly List<(float At, float Volume)> Booms = new List<(float At, float Volume)>();

            internal Tune(float pop, float finish, float holds, params (float Heard, float Drawn)[] clock) =>
                (Pop, Finish, Leaves, _clock) = (pop, finish, finish + holds, clock);

            /// <summary>The scene's own clock at a moment of the tune: it runs a bit faster or slower so that its hits land on the beat.</summary>
            public float Drawn(float t)
            {
                int last = _clock.Length - 1, i = 0;
                if (t <= _clock[0].Heard)
                    return _clock[0].Drawn + t - _clock[0].Heard;
                if (t >= _clock[last].Heard)
                    return _clock[last].Drawn + t - _clock[last].Heard;
                while (t >= _clock[i + 1].Heard)
                    i++;
                (float Heard, float Drawn) from = _clock[i], to = _clock[i + 1];
                return from.Drawn + (t - from.Heard) * (to.Drawn - from.Drawn) / (to.Heard - from.Heard);
            }

            // Home, the bass under it, the third, the fifth and the octave: the solve's closing chord. Higher ranks add to the top.
            internal Tune Chord(string robots, params int[] more)
            {
                Ring(Finish, 0f, robots, 0.625f, 5).Ring(Finish, 0f, "b", 0.425f, 0);
                var above = new List<int> { 7, 8, 10 };
                above.AddRange(more);
                for (int i = 0; i < above.Count; i++)
                    Ring(Finish, 0f, robots.Substring((i + 1) % robots.Length, 1), 0.36f, above[i]);
                return this;
            }

            internal Tune Play(float at, float gap, string robots, float volume, params int[] pitches) => Add(at, gap, robots, volume, false, pitches);
            internal Tune Ring(float at, float gap, string robots, float volume, params int[] pitches) => Add(at, gap, robots, volume, true, pitches);

            internal Tune Boom(float at, float volume)
            {
                Booms.Add((at, volume));
                return this;
            }

            private Tune Add(float at, float gap, string robots, float volume, bool rings, int[] pitches)
            {
                for (int i = 0; i < pitches.Length; i++)
                    Notes.Add(new Note(at + gap * i, pitches[i], Robot(robots[i % robots.Length]), volume, rings));
                return this;
            }

            internal Tune Sorted()
            {
                Notes.Sort((a, b) => a.At.CompareTo(b.At));
                Booms.Sort((a, b) => a.At.CompareTo(b.At));
                return this;
            }
        }

        private const float Beat = SolveChime.Beat, Late = SolveChime.LateHalf;

        // When things hit, by the scenes' own clocks (Tune.Drawn).
        public static readonly float[] Knocks = { 0.62f, 1.22f, 1.82f };
        public static readonly float[] Drops = { 0.75f, 1.4f, 2.05f };
        public static readonly float[] Stamps = { 0.35f, 0.85f, 1.35f, 1.85f }, StampsTogether = { 2.25f, 2.5f };
        public static readonly float[] Fireworks = { 4.75f, 5.1f, 5.45f, 5.75f };
        public const float Knock = 0.7f, Clash = 1f, CrownLands = 0.8f;
        private static readonly float[] TwoStamps = { 0.3f, 0.7f }, ThreeStamps = { 0.15f, 0.45f, 0.75f };

        public static float[] StarStamps(int stars) => stars > 2 ? ThreeStamps : TwoStamps;

        private const float StarsAfter = 0.3f, StarGap = 0.2f;

        /// <summary>When a division's star lights up, by the scene's clock; the last one's is the closing chord.</summary>
        public static float Lights(Tune tune, int star) => tune.Drawn(tune.Pop) + StarsAfter + star * StarGap;

        /// <summary>A new rank (from the second one: everyone starts in the first).</summary>
        public static Tune Rank(int level)
        {
            Tune tune;
            switch (level)
            {
                case 1:
                    tune = new Tune(3.2f, 4f, 1.15f, (0.8f, Knocks[0]), (1.6f, Knocks[1]), (2.4f, Knocks[2]), (2.7f, 2.07f), (3.2f, 2.75f), (4f, 3.75f));
                    int[] first = { 2, 3, 5 }, second = { 3, 5, 7 }, knocks = { 5, 7, 8 }, under = { 0, 2, 3 };
                    tune.Play(0f, 0f, "g", 0.45f, 5);
                    for (int i = 0; i < Knocks.Length; i++)
                    {
                        float hit = 2 * Beat * (i + 1);
                        tune.Play(hit - Beat, Late, "g", 0.42f, first[i], second[i]).Play(hit, 0f, "g", 0.64f, knocks[i]).Play(hit, 0f, "b", 0.28f, under[i])
                            .Boom(hit, i < 2 ? 0.3f : 0.34f);
                    }
                    tune.Play(2.8f, Late, "g", 0.42f, 8, 9).Play(tune.Pop, 0f, "g", 0.55f, 5, 10).Boom(tune.Pop, 0.5f)
                        .Play(3.2f + Late, 0f, "g", 0.48f, 8).Play(3.6f, Late, "g", 0.48f, 10, 8).Chord("g", 12);
                    break;
                case 2:
                    tune = new Tune(3.2f, 4.8f, 1.35f, (0.2f, 0.15f), (0.8f, Drops[0]), (1.6f, Drops[1]), (2.4f, Drops[2]), (3.2f, 2.95f), (4.8f, 4.35f));
                    int[] drops = { 12, 10, 8 }, echoes = { 8, 7, 5 }, last = { 7, 5, 3 };
                    tune.Ring(0f, 0f, "b", 0.35f, 5);
                    for (int i = 0; i < Drops.Length; i++)
                    {
                        float hit = 2 * Beat * (i + 1);
                        tune.Ring(hit, 0f, "b", 0.5f, drops[i]).Play(hit + Beat, 0f, "b", 0.24f, echoes[i]).Play(hit + Beat + Late, 0f, "b", 0.2f, last[i]);
                    }
                    int[] rise = { 0, 3, 5, 7, 8, 10, 12 };
                    for (int i = 0; i < rise.Length; i++)
                        tune.Ring(tune.Pop + i / 2 * Beat + i % 2 * Late, 0f, "b", 0.42f, rise[i]);
                    tune.Boom(tune.Pop, 0.26f).Chord("b", 13);
                    break;
                case 3:
                    tune = new Tune(2.4f, 4f, 1.2f, (0f, 0.1f), (2.4f, 2.45f), (4f, 3.8f));
                    // The two robots take turns, faster and faster.
                    float gap = Beat, at = 0f;
                    for (int i = 0; at < 2.33f; i++, at += gap, gap = Math.Max(0.075f, gap * 0.82f))
                        tune.Play(at, 0f, i % 2 == 0 ? "r" : "b", 0.34f + 0.02f * Math.Min(10, i), Math.Min(12, 2 + i % 2 + (int)(i * 0.75f)));
                    tune.Play(tune.Pop, 0f, "rb", 0.5f, 0, 5, 8, 10).Boom(tune.Pop, 0.62f)
                        .Play(2.8f, Late, "rb", 0.5f, 8, 8).Play(3.2f, Late, "rb", 0.5f, 10, 8).Play(3.6f, Late, "rb", 0.5f, 10, 12)
                        .Chord("rb", 13).Boom(tune.Finish, 0.36f);
                    break;
                case 4:
                    tune = new Tune(2.8f, 4.8f, 1.45f, (0f, -0.05f), (0.4f, Stamps[0]), (0.8f, Stamps[1]), (1.2f, Stamps[2]), (1.6f, Stamps[3]),
                        (2f, StampsTogether[0]), (2f + Late, StampsTogether[1]), (2.8f, 2.85f), (4.8f, 4.55f));
                    int[] low = { 0, 2, 3, 5 }, high = { 5, 7, 8, 10 };
                    for (int i = 0; i < Stamps.Length; i++)
                        tune.Play(Beat * (i + 1), 0f, "ybgr".Substring(i, 1), 0.62f, low[i]).Play(Beat * (i + 1), 0f, "ybgr".Substring(i, 1), 0.3f, high[i]).Boom(Beat * (i + 1), 0.6f);
                    foreach (float together in new[] { 2f, 2f + Late })
                        tune.Play(together, 0f, "brg", 0.42f, 0, 5, 7).Boom(together, 0.45f);
                    // Up with the crown on its way down.
                    tune.Play(tune.Pop, 0f, "brgy", 0.5f, 0, 3, 5, 8).Boom(tune.Pop, 0.4f).Play(3.2f, 0f, "y", 0.32f, 7).Play(3.6f, Late, "by", 0.32f, 8, 9)
                        .Play(4f, 0f, "b", 0.32f, 10).Play(4.4f, Late, "yb", 0.32f, 12, 11).Chord("ryg", 12, 13).Boom(tune.Finish, 0.8f);
                    break;
                default:
                    tune = new Tune(3.2f, 6.4f, 1.8f, (0.4f, 0.4f), (0.8f, 0.86f), (1.2f, 1.3f), (1.6f, 1.72f), (2f, 2.1f), (2.4f, 2.5f), (3.2f, 3.15f),
                        (4f, 3.15f + CrownLands), (4.8f, Fireworks[0]), (5.2f, Fireworks[1]), (5.6f, Fireworks[2]), (6f, Fireworks[3]), (6.4f, 6.2f));
                    tune.Play(0.4f, 0.07f, "y", 0.5f, 0, 2).Play(0.8f, 0.07f, "g", 0.5f, 3, 5).Play(1.2f, 0.07f, "b", 0.5f, 5, 7)
                        .Play(1.6f, 0.07f, "rb", 0.5f, 7, 8).Play(2f, 0f, "yrg", 0.5f, 5, 8, 10)
                        .Ring(tune.Pop, 0f, "brgb", 0.52f, 0, 5, 7, 10).Boom(tune.Pop, 0.85f)
                        .Play(4f, 0f, "yrb", 0.46f, 8, 10, 12).Boom(4f, 0.4f).Play(4f + Late, 0f, "y", 0.42f, 10).Play(4.4f, Late, "rg", 0.42f, 12, 13);
                    int[][] bursts = { new[] { 5, 8, 10 }, new[] { 7, 9, 12 }, new[] { 8, 10, 13 }, new[] { 9, 12, 14 } };
                    for (int i = 0; i < Fireworks.Length; i++)
                        tune.Play(4.8f + Beat * i, 0.02f, "gbr", 0.44f, bursts[i]).Boom(4.8f + Beat * i, 0.4f);
                    tune.Play(6f + Late, 0f, "y", 0.42f, 13).Chord("ryg", 12, 13, 15).Boom(tune.Finish, 0.8f);
                    break;
            }
            return tune.Sorted();
        }

        /// <summary>A new division, short: the star arrives the way that rank does things, then each star lights up in turn.</summary>
        public static Tune Division(int level, int stars)
        {
            bool three = stars > 2;
            Tune tune;
            // The stars before the last one, which has the chord.
            Tune Stars(float at, string robots, float volume, int first, bool rings = false)
            {
                for (int i = 0; i < stars - 1; i++)
                    (rings ? (Func<float, float, string, float, int[], Tune>)tune.Ring : tune.Play)(at + i * Late, 0f, robots.Substring(i % robots.Length, 1), volume, new[] { first + i });
                return tune;
            }
            switch (level)
            {
                case 2:
                    tune = Star(stars, 0.8f, 1.2f, 0.95f, (0.15f, 0.3f));
                    tune.Ring(0f, 0f, "b", 0.4f, 5).Play(Beat, Late, "b", 0.32f, three ? new[] { 12, 10 } : new[] { 10, 8 })
                        .Ring(tune.Pop, 0f, "b", 0.5f, three ? 13 : 12).Ring(tune.Pop, 0f, "b", 0.4f, 3).Boom(tune.Pop, 0.14f);
                    Stars(1.2f, "b", 0.42f, 7, rings: true).Chord("b", three ? new[] { 13 } : new int[0]);
                    break;
                case 3:
                    tune = Star(stars, 0.85f, 1.2f, Clash + 0.05f, (-0.1f, 0.1f), (0.8f, Clash));
                    float[] beats = three ? new[] { 0f, 0.2f, 0.4f, 0.52f, 0.62f, 0.71f } : new[] { 0f, 0.26f, 0.46f, 0.63f };
                    for (int i = 0; i < beats.Length; i++)
                        tune.Play(beats[i], 0f, i % 2 == 0 ? "r" : "b", 0.42f, 3 + i + (i > 2 ? 1 : 0));
                    tune.Play(0.8f, 0f, "rb", 0.5f, 3, 5, 8).Boom(0.8f, 0.45f);
                    Stars(1.2f, "rb", 0.5f, 8).Chord("rb", three ? new[] { 13 } : new int[0]);
                    break;
                case 4:
                    float[] stamps = StarStamps(stars);
                    // Three stamps, a breath, then the hammer.
                    tune = three ? Star(stars, 1.6f, 2f, 1.2f, (0f, stamps[0]), (0.4f, stamps[1]), (0.8f, stamps[2]), (1.2f, 0.88f))
                        : Star(stars, 0.8f, 1.2f, 1.2f, (0f, stamps[0]), (0.4f, stamps[1]));
                    int[] low = { 0, 2, 3 }, high = { 5, 7, 8 };
                    for (int i = 0; i < stamps.Length; i++)
                        tune.Play(Beat * i, 0f, i % 2 == 0 ? "y" : "b", 0.58f, low[i]).Play(Beat * i, 0f, i % 2 == 0 ? "g" : "r", 0.3f, high[i]).Boom(Beat * i, 0.5f);
                    tune.Play(tune.Pop, 0f, "brg", 0.52f, 0, 5, 8).Boom(tune.Pop, 0.6f);
                    Stars(tune.Pop + Beat, "ry", 0.48f, 8).Chord("ryg", three ? new[] { 13 } : new int[0]);
                    break;
                default:
                    tune = Star(stars, 0.8f + Late, 1.2f, 0.95f, (0.45f, 0.35f), (0.8f, Knock));
                    tune.Play(0f, 0f, "g", 0.5f, 5).Play(0f, 0f, "b", 0.3f, 0).Play(Beat, Late, "g", 0.44f, three ? new[] { 5, 8 } : new[] { 3, 5 })
                        .Play(0.8f, 0f, "g", 0.64f, three ? 10 : 8).Play(0.8f, 0f, "b", 0.3f, 3).Boom(0.8f, 0.34f);
                    Stars(1.2f, "g", 0.5f, 7).Chord("g", three ? new[] { 12 } : new int[0]);
                    break;
            }
            return tune.Sorted();
        }

        // A division's clock: the star is there, the stars light up from `lights`, and the last one with the chord, a beat after the first.
        private static Tune Star(int stars, float pop, float lights, float drawnPop, params (float Heard, float Drawn)[] before)
        {
            var clock = new List<(float Heard, float Drawn)>(before) { (pop, drawnPop) };
            for (int i = 0; i < stars; i++)
                clock.Add((i == stars - 1 ? lights + Beat : lights + i * Late, drawnPop + StarsAfter + i * StarGap));
            return new Tune(pop, lights + Beat, 1.25f, clock.ToArray());
        }

        private static RobotColor Robot(char robot)
        {
            switch (robot)
            {
                case 'r': return RobotColor.Red;
                case 'b': return RobotColor.Blue;
                case 'g': return RobotColor.Green;
                default: return RobotColor.Yellow;
            }
        }
    }
}

using System;
using System.Collections.Generic;
using SharedLogic;

namespace Ricochet.Client.Game
{
    /// <summary>
    /// The timing and music of reaching a rank or division: every rank has its own, and the board's animation (AppUI.RankScenes)
    /// moves by these. The closing chord is always the last thing heard, and rings out. Notes are the board's
    /// (<see cref="BoardScale"/>: 0, 5, 10 and 15 are home); times are seconds from when the old badge is there.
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
            public float Pop, Finish, Leaves;
            public readonly List<Note> Notes = new List<Note>();
            public readonly List<(float At, float Volume)> Booms = new List<(float At, float Volume)>();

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

        // When things hit, by scene. AppUI.RankScenes draws them at the same moments.
        public static readonly float[] Knocks = { 0.62f, 1.22f, 1.82f };
        public static readonly float[] Drops = { 0.75f, 1.4f, 2.05f };
        public static readonly float[] Stamps = { 0.35f, 0.85f, 1.35f, 1.85f }, StampsTogether = { 2.25f, 2.5f };
        public static readonly float[] Fireworks = { 4.75f, 5.1f, 5.45f, 5.75f };
        public const float Knock = 0.7f, Clash = 1f, CrownLands = 0.8f;
        private static readonly float[] TwoStamps = { 0.3f, 0.7f }, ThreeStamps = { 0.15f, 0.45f, 0.75f };

        public static float[] StarStamps(int stars) => stars > 2 ? ThreeStamps : TwoStamps;

        /// <summary>When a division's star lights up; the last one's is the closing chord.</summary>
        public static float Lights(Tune tune, int star) => tune.Pop + 0.3f + star * 0.2f;

        /// <summary>A new rank (from the second one: everyone starts in the first).</summary>
        public static Tune Rank(int level)
        {
            Tune tune;
            switch (level)
            {
                case 1:
                    tune = new Tune { Pop = 2.75f, Finish = 3.75f, Leaves = 4.9f };
                    int[][] slides = { new[] { 2, 3, 5 }, new[] { 3, 5, 7 }, new[] { 5, 7, 8 } };
                    int[] knocks = { 5, 7, 8 };
                    for (int i = 0; i < Knocks.Length; i++)
                        tune.Play(Knocks[i] - 0.28f, 0.07f, "g", 0.42f, slides[i]).Play(Knocks[i], 0f, "g", 0.62f, knocks[i]).Boom(Knocks[i], i < 2 ? 0.3f : 0.34f);
                    tune.Play(2.12f, 0.13f, "g", 0.4f, 7, 8, 9).Play(tune.Pop, 0f, "g", 0.55f, 5, 10).Boom(tune.Pop, 0.5f)
                        .Play(3.1f, 0.16f, "g", 0.5f, 8, 10, 8, 10).Ring(tune.Finish, 0f, "g", 0.5f, 5, 8, 10, 12);
                    break;
                case 2:
                    tune = new Tune { Pop = 2.95f, Finish = 4.35f, Leaves = 5.7f };
                    int[] drops = { 12, 10, 8 }, echoes = { 7, 5, 3 };
                    for (int i = 0; i < Drops.Length; i++)
                        tune.Ring(Drops[i], 0f, "b", 0.5f, drops[i]).Play(Drops[i] + 0.36f, 0f, "b", 0.24f, echoes[i]);
                    tune.Ring(tune.Pop, 0.15f, "b", 0.44f, 0, 3, 5, 7, 8, 10, 12).Boom(tune.Pop, 0.26f)
                        .Ring(tune.Finish, 0.03f, "b", 0.44f, 3, 5, 8, 10, 13);
                    break;
                case 3:
                    tune = new Tune { Pop = 2.45f, Finish = 3.8f, Leaves = 5f };
                    // The two robots take turns, faster and faster.
                    float gap = 0.31f, at = 0.2f;
                    for (int i = 0; at < 2.36f; i++, at += gap, gap = Math.Max(0.075f, gap * 0.86f))
                        tune.Play(at, 0f, i % 2 == 0 ? "r" : "b", 0.34f + 0.02f * Math.Min(10, i), Math.Min(12, 2 + i % 2 + (int)(i * 0.75f)));
                    tune.Play(tune.Pop, 0f, "rb", 0.5f, 2, 5, 8, 10).Boom(tune.Pop, 0.62f)
                        .Play(2.86f, 0.13f, "rb", 0.5f, 8, 8).Play(3.2f, 0f, "r", 0.5f, 10).Play(3.38f, 0f, "b", 0.46f, 9)
                        .Play(3.52f, 0.12f, "rb", 0.5f, 10, 12).Ring(tune.Finish, 0f, "brbrb", 0.48f, 5, 8, 10, 13, 15).Boom(tune.Finish, 0.36f);
                    break;
                case 4:
                    tune = new Tune { Pop = 2.85f, Finish = 4.55f, Leaves = 6f };
                    int[] low = { 0, 2, 3, 5 }, high = { 5, 7, 8, 10 };
                    for (int i = 0; i < Stamps.Length; i++)
                    {
                        string robot = "ybgr".Substring(i, 1);
                        tune.Play(Stamps[i], 0f, robot, 0.62f, low[i]).Play(Stamps[i] + 0.02f, 0f, robot, 0.3f, high[i]).Boom(Stamps[i], 0.6f);
                    }
                    foreach (float together in StampsTogether)
                        tune.Play(together, 0f, "brg", 0.42f, 0, 5, 7).Boom(together, 0.45f);
                    tune.Play(tune.Pop, 0f, "brgy", 0.5f, 0, 3, 5, 8).Boom(tune.Pop, 0.4f).Play(3.25f, 0.21f, "yb", 0.3f, 7, 8, 9, 10, 11, 12)
                        .Ring(tune.Finish, 0f, "bbyrgb", 0.5f, 0, 5, 8, 10, 12, 15).Boom(tune.Finish, 0.8f);
                    break;
                default:
                    tune = new Tune { Pop = 3.15f, Finish = 6.2f, Leaves = 8f };
                    tune.Play(0.4f, 0.07f, "y", 0.5f, 0, 2).Play(0.86f, 0.07f, "g", 0.52f, 3, 5).Play(1.3f, 0.07f, "b", 0.52f, 5, 7)
                        .Play(1.72f, 0.07f, "rb", 0.52f, 7, 8).Play(2.1f, 0f, "yrg", 0.5f, 5, 8, 10)
                        .Ring(tune.Pop, 0f, "brgb", 0.52f, 0, 5, 7, 10).Boom(tune.Pop, 0.85f)
                        .Play(tune.Pop + CrownLands, 0f, "yrb", 0.46f, 8, 10, 12).Boom(tune.Pop + CrownLands, 0.4f).Play(4.22f, 0.12f, "yrg", 0.44f, 10, 12, 13);
                    int[][] bursts = { new[] { 5, 8, 10 }, new[] { 7, 9, 12 }, new[] { 8, 10, 13 }, new[] { 9, 12, 14 } };
                    for (int i = 0; i < Fireworks.Length; i++)
                        tune.Play(Fireworks[i], 0.02f, "gbr", 0.44f, bursts[i]).Boom(Fireworks[i], 0.4f);
                    tune.Play(6f, 0.06f, "ybr", 0.42f, 12, 13, 14).Ring(tune.Finish, 0f, "bbyrgb", 0.52f, 0, 5, 8, 10, 12, 15).Boom(tune.Finish, 0.8f);
                    break;
            }
            return tune.Sorted();
        }

        /// <summary>A new division, short: the star arrives the way that rank does things, then each star lights up in turn.</summary>
        public static Tune Division(int level, int stars)
        {
            bool three = stars > 2;
            float pop = level == 3 ? 1.05f : level == 4 ? 1.2f : 0.95f, finish = pop + 0.3f + (stars - 1) * 0.2f;
            var tune = new Tune { Pop = pop, Finish = finish, Leaves = finish + 1.25f };
            void Star(string robots, float volume, int first, bool rings = false)
            {
                for (int i = 0; i < stars - 1; i++)
                    (rings ? (Func<float, float, string, float, int[], Tune>)tune.Ring : tune.Play)(Lights(tune, i), 0f, robots.Substring(i % robots.Length, 1), volume, new[] { first + i });
            }
            switch (level)
            {
                case 2:
                    tune.Ring(pop, 0f, "b", 0.5f, three ? 13 : 12).Ring(pop + 0.05f, 0f, "b", 0.4f, 5).Boom(pop, 0.14f);
                    Star("b", 0.42f, 7, rings: true);
                    tune.Ring(finish, 0.04f, "b", 0.44f, three ? new[] { 3, 5, 8, 10, 13 } : new[] { 3, 7, 10 });
                    break;
                case 3:
                    float[] beats = three ? new[] { 0.15f, 0.35f, 0.52f, 0.66f, 0.78f, 0.88f } : new[] { 0.2f, 0.45f, 0.66f, 0.83f };
                    for (int i = 0; i < beats.Length; i++)
                        tune.Play(beats[i], 0f, i % 2 == 0 ? "r" : "b", 0.42f, 3 + i + (i > 2 ? 1 : 0));
                    tune.Play(Clash, 0f, "rb", 0.5f, 2, 5, 8).Boom(Clash, 0.45f);
                    Star("rb", 0.5f, 8);
                    tune.Ring(finish, 0f, "brbr", 0.48f, three ? new[] { 5, 8, 10, 13 } : new[] { 3, 7, 10 });
                    break;
                case 4:
                    float[] stamps = StarStamps(stars);
                    int[] low = { 0, 2, 3 }, high = { 5, 7, 8 };
                    for (int i = 0; i < stamps.Length; i++)
                        tune.Play(stamps[i], 0f, i % 2 == 0 ? "y" : "b", 0.58f, low[i]).Play(stamps[i] + 0.02f, 0f, i % 2 == 0 ? "g" : "r", 0.3f, high[i]).Boom(stamps[i], 0.5f);
                    tune.Play(pop, 0f, "brg", 0.5f, 0, 5, 8).Boom(pop, 0.6f);
                    Star("ry", 0.48f, 8);
                    tune.Ring(finish, 0f, "bryg", 0.48f, three ? new[] { 0, 5, 8, 10, 13 } : new[] { 0, 3, 7, 10 });
                    break;
                default:
                    tune.Play(0.38f, 0.08f, "g", 0.42f, three ? new[] { 3, 5, 7, 8 } : new[] { 2, 3, 5, 7 }).Play(Knock, 0f, "g", 0.6f, three ? 10 : 8).Boom(Knock, 0.34f);
                    Star("g", 0.5f, 7);
                    tune.Ring(finish, 0f, "g", 0.46f, three ? new[] { 5, 8, 10, 12 } : new[] { 3, 7, 10 });
                    break;
            }
            return tune.Sorted();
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

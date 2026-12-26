using System.Collections.Generic;
using SharedLogic;

namespace Ricochet.Client.Game
{
    /// <summary>
    /// The music of reaching a rank or division, in time with the badge on the board: low notes while it shakes, a chord as it
    /// pops into the new one, a higher one as a crown lands. Each rank has the robots of its badge's colour and is bigger than
    /// the last; a division is a note per star. Notes are the board's (<see cref="BoardScale"/>: 0, 5, 10 and 15 are home).
    /// </summary>
    public static class RankFanfare
    {
        // Seconds from when the old badge is there (AppUI.RankMoment moves by these too).
        public const float Pop = 0.6f, CrownLands = 1.35f;

        private const float StarGap = 0.22f;

        public readonly struct Note
        {
            public readonly float At, Volume;
            public readonly int Pitch;
            public readonly RobotColor Robot;

            public Note(float at, int pitch, RobotColor robot, float volume)
            {
                (At, Pitch, Robot, Volume) = (at, pitch, robot, volume);
            }
        }

        /// <summary>A new rank's music, earliest note first (none for the first rank: everyone starts there).</summary>
        public static List<Note> Rank(int level)
        {
            var notes = new List<Note>();
            switch (level)
            {
                case 1:
                    Add(notes, 0f, 0.3f, "g", 0.55f, 5, 8);
                    Add(notes, Pop, 0.03f, "g", 0.6f, 7, 10);
                    Add(notes, 0.95f, 0.25f, "g", 0.52f, 8, 10);
                    break;
                case 2:
                    Add(notes, 0f, 0.2f, "b", 0.5f, 2, 3, 5);
                    Add(notes, Pop, 0.04f, "b", 0.48f, 5, 7, 8);
                    Add(notes, 0.95f, 0.2f, "b", 0.42f, 7, 8);
                    Add(notes, CrownLands, 0.04f, "b", 0.5f, 8, 10);
                    break;
                case 3:
                    Add(notes, 0f, 0.15f, "rb", 0.52f, 2, 5, 3, 7);
                    Add(notes, Pop, 0.04f, "br", 0.46f, 5, 7, 8, 10);
                    Add(notes, 0.9f, 0.15f, "rb", 0.44f, 8, 10, 12);
                    Add(notes, CrownLands, 0.04f, "br", 0.46f, 8, 10, 13);
                    break;
                case 4:
                    Add(notes, 0f, 0.15f, "brby", 0.5f, 0, 3, 5, 7);
                    Add(notes, Pop, 0.03f, "bbyrg", 0.46f, 0, 5, 7, 8, 10);
                    Add(notes, 0.9f, 0.15f, "yrg", 0.45f, 8, 10, 12);
                    Add(notes, CrownLands, 0f, "b", 0.45f, 5);
                    Add(notes, CrownLands, 0.04f, "byrg", 0.46f, 10, 12, 13, 15);
                    break;
                case 5:
                    Add(notes, 0f, 0.075f, "ybrg", 0.6f, 0, 1, 2, 3, 4, 5, 6, 7);
                    Add(notes, Pop, 0.03f, "byrb", 0.48f, 5, 7, 8, 10);
                    Add(notes, 0.8f, 0.08f, "ybrg", 0.45f, 5, 6, 7, 8, 9, 10, 11);
                    Add(notes, CrownLands, 0f, "byrb", 0.4f, 5, 7, 8, 10);
                    Add(notes, CrownLands + 0.03f, 0.05f, "byrb", 0.45f, 10, 12, 13, 15);
                    Add(notes, 1.85f, 0.09f, "ybrgy", 0.32f, 12, 13, 14, 15, 16);
                    break;
            }
            return Sorted(notes);
        }

        /// <summary>A new division: one note per star, from when the badge pops.</summary>
        public static List<Note> Division(int level, int stars)
        {
            var notes = new List<Note>();
            string robots = level == 1 ? "g" : level == 3 ? "rb" : level == 4 ? "r" : "b";
            Add(notes, 0f, 0.2f, robots, 0.5f, 5, 7, 8);
            for (int i = 0; i < stars; i++)
            {
                notes.Add(new Note(Pop + StarGap * i, 10, Robot(robots, i), 0.6f));
                notes.Add(new Note(Pop + StarGap * i + 0.02f, 7, Robot(robots, i + 1), 0.36f));
            }
            return Sorted(notes);
        }

        private static List<Note> Sorted(List<Note> notes)
        {
            notes.Sort((a, b) => a.At.CompareTo(b.At));
            return notes;
        }

        private static void Add(List<Note> notes, float at, float gap, string robots, float volume, params int[] pitches)
        {
            for (int i = 0; i < pitches.Length; i++)
                notes.Add(new Note(at + gap * i, pitches[i], Robot(robots, i), volume));
        }

        private static RobotColor Robot(string robots, int i)
        {
            switch (robots[i % robots.Length])
            {
                case 'r': return RobotColor.Red;
                case 'b': return RobotColor.Blue;
                case 'g': return RobotColor.Green;
                default: return RobotColor.Yellow;
            }
        }
    }
}

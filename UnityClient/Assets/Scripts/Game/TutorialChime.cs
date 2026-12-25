using System.Collections.Generic;
using SharedLogic;

namespace Ricochet.Client.Game
{
    /// <summary>
    /// The tutorial's done screen: each robot pops up on its own note, then all four hop together on a chord. Notes are the
    /// board's (<see cref="BoardScale"/>).
    /// </summary>
    public static class TutorialChime
    {
        public const float AllHop = 1.35f, HopSeconds = 0.36f;

        private static readonly float[] Arrives = { 0.3f, 0.5f, 0.7f, 0.9f };

        public static float ArrivesAt(int robot) => Arrives[robot];

        /// <summary>Earliest first.</summary>
        public static List<RankFanfare.Note> Notes()
        {
            var notes = new List<RankFanfare.Note>();
            int[] own = { 5, 7, 8, 10 };
            for (int i = 0; i < own.Length; i++)
                notes.Add(new RankFanfare.Note(Arrives[i], own[i], (RobotColor)i, 0.6f));
            int[] chord = { 0, 5, 8, 10, 12, 15 };
            RobotColor[] robots = { RobotColor.Blue, RobotColor.Blue, RobotColor.Yellow, RobotColor.Red, RobotColor.Yellow, RobotColor.Blue };
            for (int i = 0; i < chord.Length; i++)
                notes.Add(new RankFanfare.Note(AllHop + 0.035f * i, chord[i], robots[i], 0.45f));
            return notes;
        }
    }
}

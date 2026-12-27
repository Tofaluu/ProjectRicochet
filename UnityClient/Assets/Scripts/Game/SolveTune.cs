using System;
using System.Collections.Generic;
using SharedLogic;

namespace Ricochet.Client.Game
{
    /// <summary>
    /// The tune a shortest solve plays, a note per move: up or right steps up, down or left steps down, a long slide steps
    /// further. So it's the solve's own, but stays near the home note and walks back to it at the end. Bars of four counts
    /// (short, short, long); the last four moves run straight onto the closing chord, whose first note is the last move.
    /// </summary>
    public static class SolveTune
    {
        public readonly struct Note
        {
            public readonly float At, Volume;
            public readonly int Pitch; // a BoardScale note
            public readonly RobotColor Robot;
            public readonly int Move; // the move it stands for, -1 for the notes under and after the tune

            public Note(float at, int pitch, RobotColor robot, float volume, int move = -1)
            {
                At = at;
                Pitch = pitch;
                Robot = robot;
                Volume = volume;
                Move = move;
            }
        }

        private const int RunIn = 4, Lowest = -4, Highest = 5;

        /// <summary>The notes in the order they sound; <paramref name="width"/> is the board's, for what counts as a long slide.</summary>
        public static List<Note> Of(IReadOnlyList<(RobotColor Robot, GridPos From, GridPos At)> moves, GridPos target, int width)
        {
            var notes = new List<Note>();
            if (moves.Count == 0)
                return notes;
            int count = moves.Count, last = count - 1;
            // In the middle of the range, so the lowest bass and the chord's top both fit.
            int home = Math.Max(5, Math.Min(10, BoardScale.Note(target, target)));
            RobotColor winner = moves[last].Robot;
            float gap = Math.Max(0.13f, Math.Min(0.25f, 0.278f - 0.0095f * count)), at = 0f; // a short solve takes its time
            int[] melody = Melody(moves, width);
            for (int i = 0; i < count; i++)
            {
                int left = last - i;
                bool barStarts = left == 0 || left == RunIn || (left > RunIn && (left - RunIn - 1) % 3 == 2);
                notes.Add(new Note(at, home + melody[i], moves[i].Robot, left == 0 ? 1.1f : barStarts ? 1f : 0.85f, i));
                if (left == 0 || (barStarts && count > RunIn))
                    notes.Add(new Note(at, home - (left == RunIn ? 7 : 5), RobotColor.Blue, left == 0 ? 0.6f : 0.45f));
                if (left > 0)
                    at += IsLong(left) ? 2f * gap : gap;
            }
            // The fifth, the octave and the third above it, two to a count.
            for (int i = 0; i < 3; i++)
                notes.Add(new Note(at + (i + 1) * gap / 2f, home + 3 + 2 * i, winner, 0.95f));
            return notes;
        }

        private static bool IsLong(int left) => left > RunIn && (left - RunIn - 1) % 3 == 0;

        // Steps from the home note.
        private static int[] Melody(IReadOnlyList<(RobotColor Robot, GridPos From, GridPos At)> moves, int width)
        {
            var melody = new int[moves.Count];
            int note = 0;
            for (int i = 0; i < melody.Length - 1; i++)
            {
                int left = melody.Length - 1 - i, room = Math.Min(Highest, left * 2);
                int climb = moves[i].At.X + moves[i].At.Y - moves[i].From.X - moves[i].From.Y;
                int step = Math.Sign(climb) * (Math.Abs(climb) * 16 > 6 * width ? 2 : 1);
                if (i == 0)
                    step += Math.Sign(step);
                if (Math.Abs(note + step) > room || note + step < Lowest)
                    step = -step;
                int next = note + step, degree = (next % 5 + 5) % 5;
                if (IsLong(left) && (degree == 1 || degree == 4)) // a long note rests on the chord
                    next += Math.Sign(step);
                next = Math.Max(Math.Max(Lowest, -room), Math.Min(room, next));
                if (left == 1 && next == 0)
                    next = step > 0 ? 1 : -1;
                if (next == note)
                    next += next > 0 ? -1 : 1;
                melody[i] = note = next;
            }
            return melody;
        }
    }
}

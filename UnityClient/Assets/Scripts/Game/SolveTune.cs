using System;
using System.Collections.Generic;
using SharedLogic;

namespace Ricochet.Client.Game
{
    /// <summary>
    /// The tune a shortest solve plays, a note per move: up or right steps up, down or left steps down, a long slide steps
    /// further. So it's the solve's own, but stays near the home note and walks back to it at the end. The burst is its first
    /// beat and the last move the closing chord's first note, with one steady, swung pulse in between.
    /// </summary>
    public static class SolveTune
    {
        public readonly struct Note
        {
            public readonly float At, Volume;
            public readonly int Pitch; // a BoardScale note
            public readonly RobotColor Robot;
            public readonly int Move; // the move it stands for, -1 for the notes under the tune
            public readonly bool Rings;

            public Note(float at, int pitch, RobotColor robot, float volume, int move = -1, bool rings = false)
            {
                At = at;
                Pitch = pitch;
                Robot = robot;
                Volume = volume;
                Move = move;
                Rings = rings;
            }
        }

        private const int Lowest = -4, Highest = 5;
        private const float Beat = SolveChime.Beat;
        private const int Bass = BoardScale.LowestBass, Root = Bass + 5, Fifth = Root + 8, Octave = Root + 10, Third = Root + 12;

        /// <summary>The notes in the order they sound; <paramref name="width"/> is the board's, for what counts as a long slide.</summary>
        public static List<Note> Of(IReadOnlyList<(RobotColor Robot, GridPos From, GridPos At)> moves, GridPos target, int width)
        {
            var notes = new List<Note>();
            if (moves.Count == 0)
                return notes;
            int count = moves.Count;
            // In the middle of the range, so the melody and its bass both fit.
            int home = Math.Max(5, Math.Min(10, BoardScale.Note(target, target)));
            RobotColor winner = moves[count - 1].Robot;
            notes.Add(new Note(0f, home, winner, 1.25f));
            notes.Add(new Note(0f, home - 5, RobotColor.Blue, 0.75f));

            List<(int Beat, float Within)> places = Places(count);
            var strong = new bool[count];
            for (int i = 0; i < count; i++)
                strong[i] = places[i + 1].Within == 0f && places[i + 1].Beat % 2 == 0;
            int[] melody = Melody(moves, width, strong);
            for (int i = 0; i < count; i++)
            {
                (int beat, float within) = places[i + 1];
                float at = At(beat, within);
                bool last = i == count - 1;
                notes.Add(new Note(at, home + melody[i], moves[i].Robot, last ? 1.15f : within > 0f ? 0.72f : 1f, i, last));
                if (strong[i] && !last)
                    notes.Add(new Note(at, home - (beat % 4 == 0 ? 5 : 7), RobotColor.Blue, 0.45f));
            }
            // The closing chord is spread from low to high: close together, its notes blur.
            float end = At(places[count].Beat, 0f);
            notes.Add(new Note(end, Bass, RobotColor.Blue, 0.7f, rings: true));
            notes.Add(new Note(end, Root, RobotColor.Blue, 0.6f, rings: true));
            foreach (int note in new[] { Fifth, Octave, Third })
                if (note != home)
                    notes.Add(new Note(end, note, winner, 0.6f, rings: true));
            return notes;
        }

        // The burst's place, then every move's: spread evenly over a whole number of half bars, so both ends fall on a strong beat.
        private static List<(int Beat, float Within)> Places(int count)
        {
            int beats = SolveChime.Beats(count), each = count / beats, extra = count % beats;
            var places = new List<(int, float)>();
            for (int beat = 0; beat < beats; beat++)
            {
                int here = each + ((beat + 1) * extra / beats > beat * extra / beats ? 1 : 0);
                if (each == 0) // fewer notes than beats: a rest after the burst
                    here = beat == 0 || beat > beats - count ? 1 : 0;
                for (int i = 0; i < here; i++)
                    places.Add((beat, here == 3 && i > 0 ? 0.25f + 0.25f * i : i / (float)here));
            }
            places.Add((beats, 0f));
            return places;
        }

        // The second half of a beat comes late: that's the bounce.
        private static float At(int beat, float within) =>
            Beat * (beat + (within <= 0.5f ? within * 1.28f : 0.64f + (within - 0.5f) * 0.72f));

        // Steps from the home note.
        private static int[] Melody(IReadOnlyList<(RobotColor Robot, GridPos From, GridPos At)> moves, int width, bool[] strong)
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
                if (strong[i] && (degree == 1 || degree == 4)) // a strong beat has a note of the chord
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

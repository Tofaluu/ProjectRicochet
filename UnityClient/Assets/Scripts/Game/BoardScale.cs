using System;
using SharedLogic;

namespace Ricochet.Client.Game
{
    /// <summary>
    /// The board as an instrument: every tile has a note, higher towards the top right, tuned so the target is the home note
    /// (a solution always ends where the tune wants to). A five-note scale, so no two tiles clash.
    /// </summary>
    public static class BoardScale
    {
        /// <summary>The lowest and highest note of any 16x16 board, whatever its target.</summary>
        public const int Lowest = -2, Highest = 17;
        /// <summary>The bass under a shortest solve's last chord, below every tile's note.</summary>
        public const int LowestBass = -5;
        private const int NotesPerOctave = 5;
        private const double Base = 196; // G3
        private static readonly int[] Semitones = { 0, 2, 4, 7, 9 };

        public static int Note(GridPos cell, GridPos target)
        {
            int home = target.X + target.Y;
            // Whole octaves, so the home note stays home but every board uses the same three octaves.
            int octaves = (int)Math.Floor(home / (2.0 * NotesPerOctave) + 0.5);
            return (int)Math.Floor((cell.X + cell.Y - home) / 2.0) + octaves * NotesPerOctave;
        }

        public static double Frequency(int note)
        {
            int octave = (int)Math.Floor(note / (double)NotesPerOctave);
            return Base * Math.Pow(2, octave + Semitones[note - octave * NotesPerOctave] / 12.0);
        }
    }
}

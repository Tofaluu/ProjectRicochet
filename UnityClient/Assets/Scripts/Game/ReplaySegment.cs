using System;
using System.Collections.Generic;
using SharedLogic;

namespace Ricochet.Client.Game
{
    /// <summary>One solution to replay from the round's start, e.g. "Bob's solution" or "Shortest possible".</summary>
    public sealed class ReplaySegment
    {
        public string Label { get; }
        public IReadOnlyList<Move> Moves { get; }
        public float StepSeconds { get; }
        /// <summary>The solver's shortest solution (drawn in the "algorithm" colour) rather than a player's.</summary>
        public bool IsShortest { get; }
        /// <summary>The player's own solution, as short as possible: the frame is coloured at its end, as when they found it.</summary>
        public bool IsPerfect { get; }

        /// <summary>Whose it is, to read after "Replay: ".</summary>
        public string Name => IsShortest ? "shortest solution" : Label.StartsWith("Your ") ? "y" + Label.Substring(1) : Label;

        /// <summary>
        /// Which move comes first when only <paramref name="room"/> of <paramref name="count"/> moves fit: it stays at
        /// <paramref name="first"/> until the move being shown gets to an end, then goes along.
        /// </summary>
        public static int FirstShown(int first, int step, int count, int room)
        {
            int shown = step - 1;
            if (shown < first + 1)
                first = shown - 1;
            else if (shown > first + room - 2)
                first = shown - room + 2;
            return Math.Max(0, Math.Min(first, count - room));
        }

        public ReplaySegment(string label, IReadOnlyList<Move> moves, float stepSeconds, bool isShortest = false, bool isPerfect = false)
        {
            Label = label;
            Moves = moves;
            StepSeconds = stepSeconds;
            IsShortest = isShortest;
            IsPerfect = isPerfect;
        }
    }
}

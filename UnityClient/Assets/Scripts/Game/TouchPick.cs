using System.Collections.Generic;

namespace Ricochet.Client.Game
{
    /// <summary>What a finger meant on a board whose squares are smaller than a fingertip.</summary>
    public static class TouchPick
    {
        // CSS pixels: how far off a tap may land, and how far a finger may slip before it's a swipe.
        private const float TapReach = 26f, Slip = 10f;
        // On bigger squares the reach is about the square itself, so tapping empty wood does nothing.
        private const float LeastReach = 0.75f, MostReach = 1.6f;

        /// <summary>In cells, for squares <paramref name="cell"/> CSS pixels wide.</summary>
        public static float Reach(float cell) => System.Math.Max(LeastReach, System.Math.Min(MostReach, TapReach / cell));

        public static float SwipeFrom(float cell) => System.Math.Min(0.5f, Slip / cell);

        /// <summary>The index of the spot nearest to a point, or -1 when none is within <paramref name="reach"/>; the first wins a tie.</summary>
        public static int Nearest(float x, float y, IReadOnlyList<(float X, float Y)> spots, float reach)
        {
            int nearest = -1;
            float best = reach * reach;
            for (int i = 0; i < spots.Count; i++)
            {
                float dx = spots[i].X - x, dy = spots[i].Y - y, distance = dx * dx + dy * dy;
                if (distance < best)
                    (nearest, best) = (i, distance);
            }
            return nearest;
        }
    }
}

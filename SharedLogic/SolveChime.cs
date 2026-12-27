namespace SharedLogic
{
    /// <summary>How long a shortest solve's tune takes; a match waits for it.</summary>
    public static class SolveChime
    {
        public const float Beat = 0.4f;

        /// <summary>For the last chord to ring.</summary>
        public const float Ring = 0.6f;

        /// <summary>From the burst to the last chord.</summary>
        public static int Beats(int moves) => moves <= 2 ? 2 : moves <= 10 ? 4 : 6;

        public static float Seconds(int moves) => Beats(moves) * Beat + Ring;
    }
}

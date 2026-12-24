namespace SharedLogic
{
    /// <summary>The rules for a player's display name, the same on the server and in the client.</summary>
    public static class PlayerNames
    {
        public const int MaxLength = 20;

        /// <summary>
        /// Trimmed and cut to the length limit (may be empty). Angle brackets are dropped: the client's labels read
        /// them as rich text, so a name could restyle other players' screens.
        /// </summary>
        public static string Clean(string name)
        {
            name = (name ?? "").Replace("<", "").Replace(">", "").Trim();
            return name.Length > MaxLength ? name.Substring(0, MaxLength).TrimEnd() : name;
        }
    }
}

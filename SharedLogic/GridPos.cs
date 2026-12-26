using System;

namespace SharedLogic
{
    /// <summary>An integer cell coordinate. (0, 0) is the bottom-left cell.</summary>
    public readonly struct GridPos : IEquatable<GridPos>
    {
        /// <summary>Where a robot that isn't in play stands: the others never meet it.</summary>
        public static readonly GridPos OffBoard = new GridPos(-100, -100);

        public readonly int X;
        public readonly int Y;

        public GridPos(int x, int y)
        {
            X = x;
            Y = y;
        }

        public GridPos Step(Direction direction)
        {
            return new GridPos(X + direction.DeltaX(), Y + direction.DeltaY());
        }

        public bool Equals(GridPos other) => X == other.X && Y == other.Y;
        public override bool Equals(object obj) => obj is GridPos other && Equals(other);
        public override int GetHashCode() => (X * 397) ^ Y;
        public static bool operator ==(GridPos a, GridPos b) => a.Equals(b);
        public static bool operator !=(GridPos a, GridPos b) => !a.Equals(b);
        public override string ToString() => $"({X}, {Y})";
    }
}

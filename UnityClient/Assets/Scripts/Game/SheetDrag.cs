using System;
using System.Collections.Generic;

namespace Ricochet.Client.Game
{
    /// <summary>
    /// A finger on the phone panel's handle: where the panel is while dragged and where it goes once let go. A flick goes its
    /// way however short it was; a slow drag only has to leave its end. Positions are panel units (down is more), 1 = up.
    /// </summary>
    public sealed class SheetDrag
    {
        private const float TapSlop = 6f, FlickSpeed = 250f, FlickWindow = 0.1f, LeaveShare = 0.15f;

        private readonly List<(float Y, float Time)> _recent = new List<(float, float)>();
        private readonly float _startY, _startT, _range;
        private readonly bool _wasUp;
        private bool _moved;

        public SheetDrag(float y, float now, float sheetT, bool wasUp, float range)
        {
            _startY = y;
            _startT = sheetT;
            _wasUp = wasUp;
            _range = Math.Max(1f, range);
            _recent.Add((y, now));
        }

        /// <summary>The panel's place under the finger, 0 (down) to 1 (up).</summary>
        public float Move(float y, float now)
        {
            _moved |= Math.Abs(y - _startY) > TapSlop;
            _recent.Add((y, now));
            while (_recent.Count > 2 && now - _recent[1].Time >= FlickWindow)
                _recent.RemoveAt(0);
            return Math.Max(0f, Math.Min(1f, _startT - (y - _startY) / _range));
        }

        /// <summary>Let go: does the panel go up? A tap flips it.</summary>
        public bool EndsUp(float y, float now)
        {
            float t = Move(y, now);
            if (!_moved)
                return !_wasUp;
            (float fromY, float fromTime) = _recent[0];
            // A resting finger sends nothing, so an old position still held when the window began.
            float speed = (y - fromY) / Math.Max(0.016f, Math.Min(FlickWindow, now - fromTime));
            if (Math.Abs(speed) > FlickSpeed)
                return speed < 0f;
            return _wasUp ? t > 1f - LeaveShare : t > LeaveShare;
        }
    }
}

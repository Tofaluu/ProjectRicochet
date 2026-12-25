using System.Collections.Generic;
using Ricochet.Client.Board;
using Ricochet.Client.Game;
using Ricochet.Client.Scratchpad;
using SharedLogic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Ricochet.Client.App
{
    // A replay's player, in the row under the board: play / pause and a square per move, in its robot's colour with the
    // way it went. Tapping a square, or dragging along them, goes to that move. A round's replays only show the squares.
    public sealed partial class AppUI
    {
        private const float MinSquareWidth = 14f, NarrowSquare = 24f;

        private VisualElement _replayTrack;
        private Button _replayClose;
        private readonly List<VisualElement> _replaySquares = new List<VisualElement>();
        private ReplaySegment _squaresOf;
        private int _firstSquare, _squareCount;
        private bool _replayPlaying, _scrubbing;

        private void BindReplay()
        {
            _replayTrack = _root.Q("replay-track");
            _replayClose = Click("replay-close", () => Scratchpad.Perform(ControlAction.Reset));
            _replayPause.generateVisualContent += DrawPlayIcon;
            _replayClose.generateVisualContent += DrawCross;
            _replayTrack.RegisterCallback<PointerDownEvent>(e =>
            {
                if (!Session.CanControlReplay)
                    return;
                _scrubbing = true;
                _replayTrack.CapturePointer(e.pointerId);
                ScrubTo(e.position.x);
            });
            _replayTrack.RegisterCallback<PointerMoveEvent>(e =>
            {
                if (_scrubbing)
                    ScrubTo(e.position.x);
            });
            _replayTrack.RegisterCallback<PointerUpEvent>(e => _replayTrack.ReleasePointer(e.pointerId));
            _replayTrack.RegisterCallback<PointerCaptureOutEvent>(_ => _scrubbing = false);
        }

        // Left of the first square is the start.
        private void ScrubTo(float x)
        {
            if (_squareCount == 0)
                return;
            int step = _firstSquare;
            for (int i = 0; i < _squareCount; i++)
                if (x >= _replaySquares[i].worldBound.xMin - 2f)
                    step = _firstSquare + i + 1;
            Scratchpad.SeekReplay(step);
        }

        private void ShowReplayBar()
        {
            ReplaySegment replay = Session.CurrentReplay;
            Display(_replayBar, replay != null);
            if (replay == null)
            {
                _squaresOf = null;
                return;
            }
            Display(_replayPause, Session.CanControlReplay);
            Display(_replayClose, Session.CanStopReplay);
            bool playing = !Session.ReplayPaused && !Session.ReplayFinished;
            if (playing != _replayPlaying)
            {
                _replayPlaying = playing;
                _replayPause.MarkDirtyRepaint();
            }

            float width = _replayTrack.contentRect.width;
            if (float.IsNaN(width) || width <= 0f)
                return;
            int count = replay.Moves.Count, room = Mathf.Min(count, Mathf.Max(3, Mathf.FloorToInt(width / MinSquareWidth)));
            _replayTrack.EnableInClassList("is-narrow", width / room < NarrowSquare);
            int step = Session.CanControlReplay ? Scratchpad.ReplayGoal : Session.ReplayStep;
            int first = ReplaySegment.FirstShown(replay == _squaresOf ? _firstSquare : 0, step, count, room);
            if (replay != _squaresOf || first != _firstSquare || room != _squareCount)
                FillReplay(replay, first, room);
            for (int i = 0; i < room; i++)
            {
                _replaySquares[i].EnableInClassList("is-played", first + i < step);
                _replaySquares[i].EnableInClassList("is-current", first + i == step - 1);
            }
        }

        private void FillReplay(ReplaySegment replay, int first, int room)
        {
            (_squaresOf, _firstSquare, _squareCount) = (replay, first, room);
            while (_replaySquares.Count < room)
            {
                var square = new VisualElement { pickingMode = PickingMode.Ignore };
                square.AddToClassList("replay-square");
                var arrow = new VisualElement { pickingMode = PickingMode.Ignore };
                arrow.AddToClassList("replay-arrow");
                arrow.style.backgroundImage = new StyleBackground(ShapeSprites.Arrow);
                square.Add(arrow);
                _replayTrack.Add(square);
                _replaySquares.Add(square);
            }
            for (int i = 0; i < _replaySquares.Count; i++)
            {
                Display(_replaySquares[i], i < room);
                if (i < room)
                    PaintMove(_replaySquares[i], _replaySquares[i][0], replay.Moves[first + i]);
            }
        }

        // Direction runs clockwise from Up, a quarter turn each.
        private void PaintMove(VisualElement square, VisualElement arrow, Move move)
        {
            square.style.backgroundColor = Theme.RobotColor(move.Robot);
            arrow.style.unityBackgroundImageTintColor = move.Robot == RobotColor.Yellow
                ? new Color(0.11f, 0.11f, 0.16f, 0.85f) : new Color(1f, 1f, 1f, 0.95f);
            arrow.style.rotate = new Rotate(90f * (int)move.Direction);
        }

        private void DrawPlayIcon(MeshGenerationContext context)
        {
            Painter2D painter = context.painter2D;
            Vector2 centre = _replayPause.contentRect.center;
            painter.fillColor = _replayPause.resolvedStyle.color;
            if (_replayPlaying)
            {
                Fill(painter, centre, new Vector2(-6f, -8f), new Vector2(-2f, -8f), new Vector2(-2f, 8f), new Vector2(-6f, 8f));
                Fill(painter, centre, new Vector2(2f, -8f), new Vector2(6f, -8f), new Vector2(6f, 8f), new Vector2(2f, 8f));
            }
            else
                Fill(painter, centre, new Vector2(-5f, -8f), new Vector2(8f, 0f), new Vector2(-5f, 8f));
        }

        private void DrawCross(MeshGenerationContext context)
        {
            Painter2D painter = context.painter2D;
            Vector2 centre = _replayClose.contentRect.center;
            painter.strokeColor = _replayClose.resolvedStyle.color;
            painter.lineWidth = 2.5f;
            painter.lineCap = LineCap.Round;
            painter.BeginPath();
            painter.MoveTo(centre + new Vector2(-5f, -5f));
            painter.LineTo(centre + new Vector2(5f, 5f));
            painter.MoveTo(centre + new Vector2(5f, -5f));
            painter.LineTo(centre + new Vector2(-5f, 5f));
            painter.Stroke();
        }

        private static void Fill(Painter2D painter, Vector2 centre, params Vector2[] points)
        {
            painter.BeginPath();
            painter.MoveTo(centre + points[0]);
            for (int i = 1; i < points.Length; i++)
                painter.LineTo(centre + points[i]);
            painter.ClosePath();
            painter.Fill();
        }
    }
}

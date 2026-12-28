using System;
using System.Collections.Generic;
using Ricochet.Client.Board;
using Ricochet.Client.Game;
using Ricochet.Client.Theme;
using SharedLogic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Ricochet.Client.App
{
    // A new rank, a new division, or losing one. A rank reached for the first time takes over the board for a moment, and so
    // does a division from Apprentice on (a little shorter); the rest plays on the result card.
    public partial class AppUI
    {
        // On the card: when the new badge is there.
        private const float RankPop = 0.6f, StepSwap = 0.1f, DropSwap = 0.42f;

        private enum RankKind { Waiting, Step, Rank, Drop }

        private RankStage _rankMoment;
        private long _rankMoveId;
        private float _rankMoveSeen, _rankMoveAt = float.PositiveInfinity;
        private float _rankTime = float.PositiveInfinity; // seconds into it; negative = still to come, infinity = nothing to show
        private bool _rankWaved;
        private float _rankLeaves;
        private float RankOver => _rankLeaves + RankStage.Leaving;

        private static float EaseOut(float v) => 1f - Mathf.Pow(1f - Mathf.Clamp01(v), 3f);

        // Overshoots a little, then settles at 1.
        private static float Settle(float v)
        {
            v = Mathf.Clamp01(v) - 1f;
            return 1f + 2.4f * v * v * v + 1.4f * v * v;
        }

        private bool BigRankMove(RatedState rated) => rated.Result != null && rated.IsBigMoment && !_still;

        /// <summary>A big moment is still on its way or on the board: the card doesn't give it away yet.</summary>
        private bool RankPending(RatedState rated) => BigRankMove(rated) && (_rankMoveId != rated.Result.Id || _rankTime < RankOver);

        private void ShowRankMove(RatedState rated)
        {
            RatedResult result = rated.Result;
            if (result == null || rated.RankMove == 0 || _still)
            {
                _rankTime = float.PositiveInfinity;
                HideRankMoment();
                return;
            }
            float now = Time.time;
            bool big = rated.IsBigMoment;
            if (_rankMoveId != result.Id)
            {
                _rankMoveId = result.Id;
                _rankMoveSeen = now;
                _rankMoveAt = float.PositiveInfinity;
                _rankWaved = false;
                _rankLeaves = 0f;
                if (big)
                {
                    _rankMoment.Set(result.Status.RankFrom, rated.NewLevel != null);
                    _rankLeaves = _rankMoment.Tune.Leaves;
                }
            }
            if (float.IsInfinity(_rankMoveAt))
            {
                // After the board's own celebration, which starts only when the robot has landed.
                float ends = Scratchpad.View.CelebrationEnds;
                bool landing = result.Moves > 0 && ends <= 0f && now - _rankMoveSeen < 1.5f;
                if (!landing && (big || !Compact || _sheetT > 0.95f))
                    _rankMoveAt = Mathf.Max(now + 0.5f, ends);
            }
            // The tune can still shift a little once it has begun.
            if (big && !float.IsInfinity(_rankMoveAt) && now < _rankMoveAt - RankStage.Enters)
                _rankMoveAt = Mathf.Max(_rankMoveAt, Scratchpad.View.NextBar);
            _rankTime = float.IsInfinity(_rankMoveAt) ? -1f : now - _rankMoveAt;

            int from = RatingRules.LevelOf(result.RankBefore).Index, to = RatingRules.LevelOf(result.Status.RankFrom).Index;
            if (!big)
            {
                if (to > from && !_rankWaved && _rankTime >= RankPop && _rankTime < RankPop + 1f)
                {
                    _rankWaved = true;
                    Scratchpad.View.PlayRankWave(RankWaves(to));
                }
                HideRankMoment();
                return;
            }
            _rankMoment.Warm();
            if (_rankTime >= RankOver)
            {
                HideRankMoment();
                return;
            }
            _rankMoment.PlayMusic(Scratchpad.View, _rankTime);
            _rankMoment.Show(BoardOnPanel(), _rankTime);
            if (_rankTime >= 0f && _rankTime < _rankLeaves)
                Scratchpad.View.StepAside(_rankMoment.Cast);
            else
                Scratchpad.View.ComeBack();
            if (!_rankWaved && _rankTime >= _rankMoment.Tune.Finish)
            {
                _rankWaved = true;
                Scratchpad.View.CheerForRank(0f);
            }
        }

        private void HideRankMoment()
        {
            _rankMoment.Hide();
            Scratchpad.View.ComeBack();
        }


        // One wave in the rank's colour, two for the silver crown, and every rank's colour then gold for the top.
        private Color[][] RankWaves(int level)
        {
            Color own = RankBadge.RobotColorOf(Theme, level);
            if (level < RatingRules.LevelCount - 2)
                return new[] { new[] { own } };
            if (level == RatingRules.LevelCount - 2)
                return new[] { new[] { own }, new[] { own } };
            var all = new Color[RatingRules.LevelCount];
            for (int i = 0; i < all.Length; i++)
                all[i] = RankBadge.RobotColorOf(Theme, i);
            return new[] { all, new[] { own } };
        }

        private RankKind KindOf(RatedState rated) => RankPending(rated) ? RankKind.Waiting
            : rated.RankMove < 0 ? RankKind.Drop
            : RatingRules.LevelOf(rated.Result.Status.RankFrom).Index > RatingRules.LevelOf(rated.Result.RankBefore).Index ? RankKind.Rank
            : RankKind.Step;

        /// <summary>Stars flying out from the middle.</summary>
        private sealed class StarBurst : VisualElement
        {
            private readonly float[] _angle, _speed, _radius, _life;
            private readonly Color[] _colors = new Color[4];
            private float _t = -1f, _from, _reach, _star;

            public StarBurst(int count)
            {
                pickingMode = PickingMode.Ignore;
                style.position = Position.Absolute;
                style.left = style.top = style.right = style.bottom = 0f;
                _angle = new float[count];
                _speed = new float[count];
                _radius = new float[count];
                _life = new float[count];
                for (int i = 0; i < count; i++)
                {
                    _angle[i] = (i + UnityEngine.Random.value) / count * 2f * Mathf.PI;
                    _speed[i] = UnityEngine.Random.Range(0.45f, 1f);
                    _radius[i] = UnityEngine.Random.Range(0.6f, 1.3f);
                    _life[i] = UnityEngine.Random.Range(0.7f, 1.3f);
                }
                generateVisualContent += Draw;
            }

            /// <param name="t">Seconds since it began; outside 0 to 1.3 there's nothing.</param>
            public void Show(float t, Color color, float from, float reach, float star)
            {
                bool on = t > 0f && t < 1.3f;
                if (!on && _t < 0f)
                    return;
                (_t, _from, _reach, _star) = (on ? t : -1f, from, reach, star);
                _colors[0] = color;
                _colors[1] = Color.Lerp(color, Color.white, 0.45f);
                _colors[2] = RankBadge.Gold;
                _colors[3] = Color.white;
                MarkDirtyRepaint();
            }

            private void Draw(MeshGenerationContext context)
            {
                if (_t < 0f)
                    return;
                Painter2D painter = context.painter2D;
                var middle = new Vector2(layout.width, layout.height) / 2f;
                for (int i = 0; i < _angle.Length; i++)
                {
                    float q = _t / _life[i];
                    if (q >= 1f)
                        continue;
                    float far = _from + EaseOut(q) * _speed[i] * _reach;
                    Vector2 at = middle + new Vector2(Mathf.Cos(_angle[i]), Mathf.Sin(_angle[i])) * far + new Vector2(0f, q * q * _reach * 0.15f);
                    Color color = _colors[i % 4];
                    color.a = 1f - q * q;
                    painter.fillColor = color;
                    painter.BeginPath();
                    for (int p = 0; p < 10; p++)
                    {
                        float turn = Mathf.PI * p / 5f + q * 4f, r = _star * _radius[i] * (p % 2 == 0 ? 1f : 0.47f);
                        var point = at + new Vector2(Mathf.Sin(turn), -Mathf.Cos(turn)) * r;
                        if (p == 0) painter.MoveTo(point);
                        else painter.LineTo(point);
                    }
                    painter.ClosePath();
                    painter.Fill();
                }
            }
        }
    }
}

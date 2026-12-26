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
        // Seconds into it: the old badge bursts into the new one, the crown starts to fall, it leaves the board, it's over.
        private const float RankPop = RankFanfare.Pop, CrownFall = 0.4f, CrownFalls = RankFanfare.CrownLands - CrownFall, RankLeaves = 2.9f, DivisionLeaves = 2.2f, RankLeaving = 0.5f;
        // On the card: when the new badge is there.
        private const float StepSwap = 0.1f, DropSwap = 0.42f;

        private enum RankKind { Waiting, Step, Rank, Drop }

        private RankMoment _rankMoment;
        private long _rankMoveId;
        private float _rankMoveSeen, _rankMoveAt = float.PositiveInfinity;
        private float _rankTime = float.PositiveInfinity; // seconds into it; negative = still to come, infinity = nothing to show
        private bool _rankWaved;
        private List<RankFanfare.Note> _rankNotes;
        private int _rankNote; // the next one to play
        private float _rankLeaves = RankLeaves;
        private float RankOver => _rankLeaves + RankLeaving;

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
                _rankMoment.Hide();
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
                _rankNotes = null;
                _rankLeaves = rated.NewLevel != null ? RankLeaves : DivisionLeaves;
            }
            if (float.IsInfinity(_rankMoveAt))
            {
                // After the board's own celebration, which starts only when the robot has landed.
                float ends = Scratchpad.View.CelebrationEnds;
                bool landing = result.Moves > 0 && ends <= 0f && now - _rankMoveSeen < 1.5f;
                if (!landing && (big || !Compact || _sheetT > 0.95f))
                    _rankMoveAt = Mathf.Max(now + 0.5f, ends);
            }
            _rankTime = float.IsInfinity(_rankMoveAt) ? -1f : now - _rankMoveAt;

            int from = RatingRules.LevelOf(result.RankBefore).Index, to = RatingRules.LevelOf(result.Status.RankFrom).Index;
            if ((to > from || big) && !_rankWaved && _rankTime >= RankPop && _rankTime < RankOver)
            {
                _rankWaved = true;
                Scratchpad.View.PlayRankWave(to > from ? RankWaves(to) : new[] { new[] { RankBadge.RobotColorOf(Theme, to) } });
            }
            if (big)
                PlayRankMusic(rated.NewLevel != null, result.Status.RankFrom);
            if (big && _rankTime < RankOver)
                _rankMoment.Show(BoardOnPanel(), result.RankBefore, result.Status.RankFrom, _rankTime, _rankLeaves);
            else
                _rankMoment.Hide();
        }

        // By the animation's clock: a tap that ends it ends the music too.
        private void PlayRankMusic(bool newRank, int rankFrom)
        {
            if (_rankNotes == null)
            {
                int level = RatingRules.LevelOf(rankFrom).Index;
                _rankNotes = newRank ? RankFanfare.Rank(level) : RankFanfare.Division(level, RatingRules.DivisionOf(rankFrom));
                _rankNote = 0;
            }
            for (; _rankNote < _rankNotes.Count && _rankNotes[_rankNote].At <= _rankTime; _rankNote++)
            {
                RankFanfare.Note note = _rankNotes[_rankNote];
                if (_rankTime - note.At < 0.25f) // after a hidden tab they'd all come at once
                    Scratchpad.View.PlayNote(note.Pitch, note.Robot, note.Volume);
            }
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

        /// <summary>The big badge over the board. A tap ends it.</summary>
        private sealed class RankMoment : VisualElement
        {
            private readonly GameTheme _theme;
            private readonly VisualElement _dim = Fill(), _holder = new VisualElement { pickingMode = PickingMode.Ignore }, _flash = new VisualElement { pickingMode = PickingMode.Ignore };
            private readonly StarBurst _stars = new StarBurst(46), _crownStars = new StarBurst(40);
            private readonly Label _name = new Label { pickingMode = PickingMode.Ignore }, _line = new Label { pickingMode = PickingMode.Ignore };
            // Behind the words: over walls and waves they can't be read without it.
            private readonly VisualElement _plate = new VisualElement { pickingMode = PickingMode.Ignore };
            private RankBadge _badge;
            private float _side;

            public RankMoment(GameTheme theme, Action skip)
            {
                _theme = theme;
                style.position = Position.Absolute;
                style.display = DisplayStyle.None;
                style.overflow = Overflow.Hidden;
                _name.AddToClassList("rank-moment-name");
                _line.AddToClassList("rank-moment-line");
                _holder.style.position = _flash.style.position = Position.Absolute;
                _holder.Add(_stars);
                _holder.Add(_crownStars);
                Add(_dim);
                Add(_holder);
                Add(_flash);
                _plate.AddToClassList("rank-moment-plate");
                _plate.Add(_name);
                _plate.Add(_line);
                Add(_plate);
                RegisterCallback<PointerDownEvent>(e =>
                {
                    e.StopPropagation();
                    skip();
                });
            }

            private static VisualElement Fill()
            {
                var fill = new VisualElement { pickingMode = PickingMode.Ignore };
                fill.style.position = Position.Absolute;
                fill.style.left = fill.style.top = fill.style.right = fill.style.bottom = 0f;
                return fill;
            }

            public void Hide()
            {
                if (style.display != DisplayStyle.None)
                    style.display = DisplayStyle.None;
            }

            public void Show(Rect board, int rankBefore, int rankFrom, float t, float leaves)
            {
                int to = RatingRules.LevelOf(rankFrom).Index;
                if (t < -0.35f)
                {
                    Hide();
                    return;
                }
                style.display = DisplayStyle.Flex;
                style.left = board.x;
                style.top = board.y;
                style.width = board.width;
                style.height = board.height;
                if (_badge == null || Mathf.Abs(board.width - _side) > 1f)
                    Size(board.width);

                float p = t - RankPop, enter = Mathf.Clamp01((t + 0.35f) / 0.35f), leave = Mathf.Clamp01((t - leaves) / RankLeaving);
                // Dark for the old badge, then light enough to see the wave.
                _dim.style.backgroundColor = new Color(0.12f, 0.08f, 0.04f, 0.58f * enter * (1f - 0.78f * Mathf.Clamp01(p / 0.25f)) * (1f - leave));

                bool changed = p >= 0f;
                float scale, turn = 0f;
                _badge.RankFrom = changed ? rankFrom : rankBefore;
                bool newLevel = RatingRules.LevelOf(rankBefore).Index != to;
                bool crowned = newLevel && to >= RatingRules.LevelCount - 2;
                float hit = t - CrownFalls - CrownFall;
                if (changed)
                {
                    scale = 0.55f + 0.45f * Settle(p / 0.38f);
                    float fall = Mathf.Clamp01((t - CrownFalls) / CrownFall);
                    float bounce = hit > 0f && hit < 0.36f ? 5f * Mathf.Sin(hit / 0.36f * Mathf.PI) : 0f;
                    _badge.Crown(!crowned ? 0f : t < CrownFalls ? (float?)null : fall < 1f ? -46f * (1f - fall * fall) : -bounce);
                    _badge.Face(p > 0.3f, hit > 0f && crowned ? Mathf.Max(0f, 1f - hit / 0.35f) * Mathf.Cos(hit * 18f) : 0f);
                }
                else
                {
                    float shake = Mathf.Clamp01(t / RankPop);
                    turn = Mathf.Sin(t * 46f) * 7.5f * shake;
                    scale = EaseOut(enter) * (1f + 0.12f * shake);
                    _badge.Crown(0f);
                    _badge.Face(false, 0f);
                }
                scale *= 1f - 0.6f * leave;
                _holder.style.scale = new Scale(new Vector3(scale, scale, 1f));
                _holder.style.rotate = new Rotate(turn);
                _holder.style.translate = new Translate(0f, leave * leave * board.height * 0.5f);
                _holder.style.opacity = 1f - leave * leave;
                Color color = RankBadge.RobotColorOf(_theme, to);
                _stars.Show(p, color, board.width * 0.1f, board.width * 0.5f, board.width * 0.02f);
                _crownStars.Show(crowned ? hit : -1f, RankBadge.Gold, board.width * 0.1f,
                    board.width * (to == RatingRules.LevelCount - 1 ? 0.7f : 0.5f), board.width * 0.022f);
                _flash.style.opacity = changed && p < 0.22f ? 0.65f * (1f - p / 0.22f) : 0f;

                float named = Mathf.Clamp01((p - 0.1f) / 0.3f), nameScale = 1.7f - 0.7f * Settle(named);
                _name.text = newLevel ? RatingRules.Level(to).Name : RatingRules.RankName(rankFrom);
                _name.style.color = Color.Lerp(color, Color.white, 0.35f);
                _plate.style.opacity = named * (1f - leave);
                _plate.style.scale = new Scale(new Vector3(nameScale, nameScale, 1f));
                _line.text = to == RatingRules.LevelCount - 1 ? "The hardest boards there are"
                    : newLevel ? "Harder boards from here" : "Next up: " + Next(rankFrom);
            }

            private static string Next(int rankFrom)
            {
                RatingLevel level = RatingRules.LevelOf(rankFrom);
                int division = RatingRules.DivisionOf(rankFrom);
                return division < RatingRules.Divisions ? $"{level.Name} {division + 1}" : RatingRules.Level(level.Index + 1).Name;
            }

            private void Size(float side)
            {
                _side = side;
                _badge?.RemoveFromHierarchy();
                float size = side * 0.39f;
                _badge = new RankBadge(_theme, size);
                _holder.Insert(0, _badge);
                _holder.style.width = _holder.style.height = size;
                _holder.style.left = (side - size) / 2f;
                _holder.style.top = side * 0.44f - size / 2f;
                float flash = size * 1.5f;
                _flash.style.width = _flash.style.height = flash;
                _flash.style.left = (side - flash) / 2f;
                _flash.style.top = side * 0.44f - flash / 2f;
                _flash.style.backgroundColor = Color.white;
                _flash.style.borderTopLeftRadius = _flash.style.borderTopRightRadius = _flash.style.borderBottomLeftRadius = _flash.style.borderBottomRightRadius = flash / 2f;
                _plate.style.top = side * 0.66f;
                _plate.style.left = _plate.style.right = side * 0.16f;
                _name.style.fontSize = side * 0.092f;
                _line.style.fontSize = Mathf.Max(15f, side * 0.044f);
            }
        }
    }
}

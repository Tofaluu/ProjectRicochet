using System;
using System.Collections.Generic;
using Ricochet.Client.Board;
using Ricochet.Client.Game;
using Ricochet.Client.Network;
using Ricochet.Client.Theme;
using SharedLogic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Ricochet.Client.App
{
    // The rating (Home, the daily result), the Puzzles screen, the rated board's screen, and the daily reminder and streak freeze.
    public partial class AppUI
    {
        /// <summary>A rank's badge: the board's robot on walnut, its colour the rank (the first is unpainted, the top two crowned), its stars the division.</summary>
        private sealed class RankBadge : VisualElement
        {
            public static readonly Color Gold = new Color32(0xff, 0xcf, 0x5c, 255);
            private static readonly Color Silver = new Color32(0xe4, 0xe8, 0xee, 255),
                Walnut = new Color32(0x5a, 0x38, 0x20, 255), Edge = new Color32(0xec, 0xde, 0xc1, 255), Ink = new Color32(0x2b, 0x1a, 0x0e, 255),
                Unpainted = new Color32(0xcf, 0xa5, 0x6e, 255), Purple = new Color32(0x96, 0x64, 0xe0, 255),
                Grey = new Color32(0x9a, 0x92, 0x88, 255);

            private readonly float _size;
            private readonly GameTheme _theme;
            private readonly VisualElement _over = new VisualElement { pickingMode = PickingMode.Ignore };
            private Lids _lids;
            private VisualElement _pawn;
            private PlayMark _play;
            private int _level = -1, _stars, _gone;
            private bool _ahead;
            private float _lastStar = 1f;
            private float? _crown = 0f;

            public static Color RobotColorOf(GameTheme theme, int level) => level switch
            {
                0 => Unpainted,
                1 => theme.RobotColor(RobotColor.Green),
                2 => theme.RobotColor(RobotColor.Blue),
                3 => Purple,
                4 => theme.RobotColor(RobotColor.Red),
                _ => theme.RobotColor(RobotColor.Yellow),
            };

            public RankBadge(GameTheme theme, float size, int level = 0)
            {
                _theme = theme;
                _size = size;
                style.width = style.height = size;
                style.flexShrink = 0;
                pickingMode = PickingMode.Ignore;
                generateVisualContent += DrawTile;
                _over.style.position = Position.Absolute;
                _over.style.left = _over.style.top = _over.style.right = _over.style.bottom = 0f;
                _over.generateVisualContent += DrawMarks;
                Level = level;
            }

            private bool Crowned => _level >= 4;

            /// <summary>The rank by itself, no stars.</summary>
            public int Level
            {
                set => Set(value, 0);
            }

            /// <summary>The rank and division, as the rating they start at.</summary>
            public int RankFrom
            {
                set => Set(RatingRules.LevelOf(value).Index, RatingRules.DivisionOf(value));
            }

            /// <summary>Not earned yet: grey and faint.</summary>
            public bool Ahead
            {
                set
                {
                    if (_ahead == value)
                        return;
                    _ahead = value;
                    style.opacity = value ? 0.35f : 1f;
                    PaintPawn(_pawn, PawnColor);
                    MarkDirtyRepaint();
                    _over.MarkDirtyRepaint();
                }
            }

            private Color PawnColor => _ahead ? Grey : RobotColorOf(_theme, _level);

            /// <summary>A play mark in its corner: a tap plays its animation again.</summary>
            public bool CanPlay
            {
                set
                {
                    if (value == (_play != null))
                        return;
                    if (value)
                        Add(_play = new PlayMark(Mathf.Max(17f, _size * 0.31f)));
                    else
                    {
                        _play.RemoveFromHierarchy();
                        _play = null;
                    }
                }
            }

            /// <summary>How big the last star is: a new one pops in.</summary>
            public float LastStar
            {
                set
                {
                    if (_lastStar == value)
                        return;
                    _lastStar = value;
                    _over.MarkDirtyRepaint();
                }
            }

            /// <summary>Stars that aren't on it, a bit each.</summary>
            public int Gone
            {
                set
                {
                    if (_gone == value)
                        return;
                    _gone = value;
                    _over.MarkDirtyRepaint();
                }
            }

            public void Set(int level, int stars)
            {
                if (_level == level && _stars == stars)
                    return;
                (_level, _stars) = (level, stars);
                bool starred = _stars > 0;
                float across = _size * (!starred ? (Crowned ? 0.62f : 0.72f) : Crowned ? 0.5f : 0.62f);
                float middle = _size * (Crowned ? (starred ? 0.52f : 0.575f) : starred ? 0.42f : 0.49f);
                Clear();
                _pawn = Pawn("rank-pawn", across);
                _pawn.style.position = Position.Absolute;
                _pawn.style.left = (_size - across) / 2f;
                _pawn.style.top = middle - across / 2f;
                PaintPawn(_pawn, PawnColor);
                _lids = new Lids(_pawn, across);
                Add(_pawn);
                Add(_over);
                if (_play != null)
                    Add(_play);
                MarkDirtyRepaint();
                _over.MarkDirtyRepaint();
            }

            /// <summary>How far the crown is from the head, in the badge's 40 units (above is negative); null = not there yet.</summary>
            public void Crown(float? away)
            {
                if (_crown == away)
                    return;
                _crown = away;
                _over.MarkDirtyRepaint();
            }

            /// <summary>The robot's eyes close happily (or, <paramref name="blink"/>, just closes them), squashed by 0 to 1 and lifted by a hop.</summary>
            public void Face(bool closed, float squash, float hop = 0f, bool blink = false)
            {
                _pawn.style.scale = new Scale(new Vector3(1f + 0.25f * squash, 1f - 0.3f * squash, 1f));
                _pawn.style.translate = new Translate(0f, -hop * _size / 40f);
                _lids.Show(closed, blink);
            }

            private void DrawTile(MeshGenerationContext context)
            {
                float k = _size / 40f;
                Painter2D painter = context.painter2D;
                const float a = 1.5f, b = 38.5f, r = 8f;
                painter.BeginPath();
                painter.MoveTo(new Vector2(a + r, a) * k);
                painter.ArcTo(new Vector2(b, a) * k, new Vector2(b, b) * k, r * k);
                painter.ArcTo(new Vector2(b, b) * k, new Vector2(a, b) * k, r * k);
                painter.ArcTo(new Vector2(a, b) * k, new Vector2(a, a) * k, r * k);
                painter.ArcTo(new Vector2(a, a) * k, new Vector2(b, a) * k, r * k);
                painter.ClosePath();
                painter.fillColor = Walnut;
                painter.Fill();
                painter.strokeColor = _level == RatingRules.LevelCount - 1 && !_ahead ? Gold : Edge;
                painter.lineWidth = 2.5f * k;
                painter.Stroke();
            }

            private void DrawMarks(MeshGenerationContext context)
            {
                float k = _size / 40f;
                Painter2D painter = context.painter2D;
                painter.lineJoin = LineJoin.Round;
                if (Crowned && _crown is float y)
                {
                    painter.fillColor = _ahead ? Grey : _level == RatingRules.LevelCount - 1 ? Gold : Silver;
                    Shape(new Vector2(12.5f, y + 14.5f), new Vector2(11f, y + 5.5f), new Vector2(16f, y + 9.5f), new Vector2(20f, y + 4.5f),
                        new Vector2(24f, y + 9.5f), new Vector2(29f, y + 5.5f), new Vector2(27.5f, y + 14.5f));
                }
                painter.fillColor = _ahead ? Grey : Gold;
                for (int i = 0; i < _stars; i++)
                {
                    if ((_gone & 1 << i) != 0)
                        continue;
                    float x = 20f + (i - (_stars - 1) / 2f) * 10.5f, big = i == _stars - 1 ? _lastStar : 1f;
                    var star = new Vector2[10];
                    for (int p = 0; p < 10; p++)
                    {
                        float turn = Mathf.PI * p / 5f, reach = (p % 2 == 0 ? 4.8f : 2.2f) * big;
                        star[p] = new Vector2(x + Mathf.Sin(turn) * reach, 32.5f - Mathf.Cos(turn) * reach);
                    }
                    Shape(star);
                }

                void Shape(params Vector2[] points)
                {
                    painter.BeginPath();
                    painter.MoveTo(points[0] * k);
                    for (int p = 1; p < points.Length; p++)
                        painter.LineTo(points[p] * k);
                    painter.ClosePath();
                    // A dark rim, so it stands out from the robot it overlaps.
                    painter.strokeColor = Ink;
                    painter.lineWidth = 2f * k;
                    painter.Stroke();
                    painter.Fill();
                }
            }
        }

        private sealed class PlayMark : VisualElement
        {
            private static readonly Color Face = new Color32(0xff, 0xc2, 0x33, 255), Rim = new Color32(0x2c, 0x21, 0x1b, 255), Ink = new Color32(0x2b, 0x17, 0x08, 255);
            private readonly float _side;

            public PlayMark(float side)
            {
                _side = side;
                pickingMode = PickingMode.Ignore;
                style.position = Position.Absolute;
                style.right = style.bottom = -side * 0.27f;
                style.width = style.height = side;
                style.backgroundColor = Face;
                style.borderTopWidth = style.borderRightWidth = style.borderBottomWidth = style.borderLeftWidth = 2f;
                style.borderTopColor = style.borderRightColor = style.borderBottomColor = style.borderLeftColor = Rim;
                style.borderTopLeftRadius = style.borderTopRightRadius = style.borderBottomLeftRadius = style.borderBottomRightRadius = side * 0.33f;
                generateVisualContent += Draw;
            }

            private void Draw(MeshGenerationContext context)
            {
                Painter2D painter = context.painter2D;
                painter.fillColor = painter.strokeColor = Ink;
                painter.lineWidth = _side * 0.06f;
                painter.lineJoin = LineJoin.Round;
                painter.BeginPath();
                painter.MoveTo(new Vector2(0.38f, 0.29f) * _side);
                painter.LineTo(new Vector2(0.72f, 0.5f) * _side);
                painter.LineTo(new Vector2(0.38f, 0.71f) * _side);
                painter.ClosePath();
                painter.Fill();
                painter.Stroke();
            }
        }

        /// <summary>A robot's eyes closed: happy (curved up), or just a blink.</summary>
        private sealed class Lids : VisualElement
        {
            private readonly VisualElement _pawn;
            private readonly float _across;
            private bool _closed, _blink;

            public Lids(VisualElement pawn, float across)
            {
                (_pawn, _across) = (pawn, across);
                pickingMode = PickingMode.Ignore;
                style.position = Position.Absolute;
                style.left = style.top = style.right = style.bottom = 0f;
                generateVisualContent += Draw;
                pawn.Add(this);
            }

            public void Show(bool closed, bool blink)
            {
                if (_closed == closed && _blink == blink)
                    return;
                (_closed, _blink) = (closed, blink);
                _pawn.Query(className: "pawn-eye").ForEach(eye => eye.style.visibility = closed ? Visibility.Hidden : Visibility.Visible);
                MarkDirtyRepaint();
            }

            private void Draw(MeshGenerationContext context)
            {
                if (!_closed)
                    return;
                float d = _across;
                Painter2D painter = context.painter2D;
                painter.strokeColor = new Color32(0x29, 0x17, 0x08, 255);
                painter.lineWidth = d * 0.05f;
                painter.lineCap = LineCap.Round;
                foreach (float side in new[] { -1f, 1f })
                {
                    painter.BeginPath();
                    if (_blink)
                        painter.Arc(new Vector2(d * (0.5f + side * 0.128f), d * 0.41f), d * 0.085f, 20f, 160f);
                    else
                        painter.Arc(new Vector2(d * (0.5f + side * 0.128f), d * 0.48f), d * 0.078f, 198f, 342f);
                    painter.Stroke();
                }
            }
        }

        /// <summary>The rating over the last days, as a line with a dot on today.</summary>
        private sealed class RatingLine : VisualElement
        {
            private int[] _values = new int[0];

            public RatingLine()
            {
                AddToClassList("rating-line");
                pickingMode = PickingMode.Ignore;
                generateVisualContent += Draw;
            }

            public int[] Values
            {
                set
                {
                    if (ReferenceEquals(_values, value))
                        return;
                    _values = value ?? new int[0];
                    MarkDirtyRepaint();
                }
            }

            private void Draw(MeshGenerationContext context)
            {
                if (_values.Length < 2)
                    return;
                const float pad = 5f;
                float w = layout.width - 2 * pad, h = layout.height - 2 * pad;
                int low = Mathf.Min(_values), high = Mathf.Max(_values);
                // A quiet month stays quiet: the line never magnifies a few points into a mountain.
                float range = Mathf.Max(60f, high - low), middle = (low + high) / 2f;
                Vector2 At(int i) => new Vector2(pad + w * i / (_values.Length - 1), pad + h * (0.5f - (_values[i] - middle) / range));
                Painter2D painter = context.painter2D;
                painter.strokeColor = new Color32(0xc0, 0x8a, 0x4c, 255);
                painter.lineWidth = 3f;
                painter.lineJoin = LineJoin.Round;
                painter.lineCap = LineCap.Round;
                painter.BeginPath();
                painter.MoveTo(At(0));
                for (int i = 1; i < _values.Length; i++)
                    painter.LineTo(At(i));
                painter.Stroke();
                painter.fillColor = new Color32(0xff, 0xd4, 0x66, 255);
                painter.BeginPath();
                painter.Arc(At(_values.Length - 1), 4.5f, 0f, 360f);
                painter.Fill();
            }
        }

        /// <summary>Tile, rating, level and how far to the next one. Home shows the last days' line instead of the bar.</summary>
        /// <summary>What each kind of solve does to the rating at the player's rank, as arrows.</summary>
        private sealed class StakesRow : VisualElement
        {
            private static readonly string[] Names = { "Shortest", "1 over", "2 over", "3+ over" };
            private readonly VisualElement[] _tiles = new VisualElement[Names.Length];
            private readonly int[] _worth = new int[Names.Length];

            public StakesRow()
            {
                AddToClassList("stakes");
                for (int i = 0; i < Names.Length; i++)
                {
                    int at = i;
                    var column = new VisualElement();
                    column.AddToClassList("stake");
                    VisualElement tile = _tiles[i] = new VisualElement();
                    tile.AddToClassList("stake-tile");
                    tile.generateVisualContent += context => Draw(context.painter2D, tile, _worth[at]);
                    column.Add(tile);
                    var name = new Label(Names[i]);
                    name.AddToClassList("stake-name");
                    column.Add(name);
                    Add(column);
                }
            }

            public void Show(int rating)
            {
                for (int i = 0; i < _tiles.Length; i++)
                {
                    int worth = RatingRules.Worth(rating, RatedOutcome.Shortest - i);
                    if (worth == _worth[i])
                        continue;
                    _worth[i] = worth;
                    _tiles[i].EnableInClassList("is-loss", worth < 0);
                    _tiles[i].MarkDirtyRepaint();
                }
            }

            private static void Draw(Painter2D painter, VisualElement tile, int worth)
            {
                const float Half = 8f, Height = 9f, Gap = 2f;
                int count = Mathf.Abs(worth);
                Vector2 centre = tile.contentRect.center;
                float top = centre.y - (count * Height + (count - 1) * Gap) / 2f;
                painter.fillColor = tile.resolvedStyle.color;
                for (int i = 0; i < count; i++, top += Height + Gap)
                {
                    float tip = worth > 0 ? top : top + Height, flat = worth > 0 ? top + Height : top;
                    painter.BeginPath();
                    painter.MoveTo(new Vector2(centre.x, tip));
                    painter.LineTo(new Vector2(centre.x + Half, flat));
                    painter.LineTo(new Vector2(centre.x - Half, flat));
                    painter.ClosePath();
                    painter.Fill();
                }
            }
        }

        private sealed class RatingView
        {
            private readonly GameTheme _theme;
            private readonly RankBadge _tile;
            private readonly Label _number = new Label(), _change = new Label(), _level = new Label(), _recent = new Label(), _best;
            private readonly VisualElement _fill = new VisualElement(), _gain = new VisualElement(), _flash = new VisualElement();
            private readonly StarBurst _stars = new StarBurst(12);
            private readonly RatingLine _line;
            // Home: a bar to the next badge instead of the rank's name.
            private readonly VisualElement _goal;
            private readonly RankBadge _next;
            private readonly float _size;
            private bool _posed;

            public RankBadge Tile => _tile;

            public RatingView(GameTheme theme, VisualElement slot, bool line = false, float size = 44f, bool best = false)
            {
                _size = size;
                var row = new VisualElement();
                row.AddToClassList("rating-row");
                _theme = theme;
                _tile = new RankBadge(theme, size);
                row.Add(_tile);
                var text = new VisualElement();
                text.AddToClassList("rating-text");
                var top = new VisualElement();
                top.AddToClassList("rating-top");
                _number.AddToClassList("rating-number");
                _change.AddToClassList("rating-change");
                _level.AddToClassList("rating-level");
                if (line)
                {
                    var title = new Label("Puzzles");
                    title.AddToClassList("rating-title");
                    top.Add(title);
                }
                top.Add(_number);
                top.Add(_change);
                text.Add(top);
                text.Add(_level);
                if (best)
                {
                    _best = new Label();
                    _best.AddToClassList("rating-level");
                    text.Add(_best);
                }
                row.Add(text);
                slot.Add(row);
                var bar = new VisualElement();
                bar.AddToClassList("rating-bar");
                _fill.AddToClassList("rating-fill");
                _gain.AddToClassList("rating-gain");
                bar.Add(_fill);
                bar.Add(_gain);
                if (line)
                {
                    _goal = new VisualElement();
                    _goal.AddToClassList("rating-goal");
                    _goal.Add(bar);
                    _goal.Add(_next = new RankBadge(theme, 24f));
                    text.Add(_goal);
                    var side = new VisualElement();
                    side.AddToClassList("rating-side");
                    _line = new RatingLine();
                    _recent.AddToClassList("rating-recent");
                    side.Add(_line);
                    side.Add(_recent);
                    row.Add(side);
                    return;
                }
                _flash.AddToClassList("rating-flash");
                bar.Add(_flash);
                slot.Add(bar);
            }

            /// <summary>
            /// The rank changing, <paramref name="t"/> seconds into it (<see cref="AppUI._rankTime"/>). Until then the card
            /// still says the old one.
            /// </summary>
            public void Pose(RatingStatus status, int change, int rankBefore, RankKind kind, float t)
            {
                if (kind == RankKind.Waiting || t < 0f)
                {
                    Show(new RatingStatus { Rating = status.Rating, Best = status.Best, RankFrom = rankBefore }, change);
                    return;
                }
                Fill(status, change);
                if (!_posed)
                {
                    _posed = true;
                    _fill.style.transitionDuration = _gain.style.transitionDuration = new List<TimeValue> { new TimeValue(0f) };
                    _level.style.transformOrigin = new TransformOrigin(0f, Length.Percent(50f));
                    _level.style.alignSelf = Align.FlexStart; // only as wide as its text: popping wouldn't fit the card
                }
                bool drop = kind == RankKind.Drop;
                float swap = kind == RankKind.Rank ? RankPop : drop ? DropSwap : StepSwap, p = t - swap;
                bool done = p >= 0f;
                int held = done ? status.RankFrom : rankBefore, level = RatingRules.LevelOf(held).Index;
                Color color = RankBadge.RobotColorOf(_theme, level);
                _tile.RankFrom = held;
                if (_stars.parent == null)
                    _tile.Add(_stars); // a changed badge starts over
                if (!done)
                    _level.text = RatingRules.RankName(rankBefore);

                float progress = RatedState.Progress(status.Rating, status.RankFrom);
                float shown = !done ? (drop ? 0f : 1f) : progress * EaseOut(drop ? (p - 0.15f) / 0.7f : (p - 0.1f) / 0.5f);
                _fill.style.width = Length.Percent(shown * 100f);
                _fill.style.backgroundColor = color;
                _gain.style.width = 0f;
                _flash.style.opacity = drop ? 0f : 1f - Mathf.Clamp01(t / 0.35f);

                float scale = 1f, wide = 1f, turn = 0f, hop = 0f, sink = 0f;
                if (drop)
                {
                    // Quiet: it sinks and, for another rank, turns over like a coin, with the eyes closed for a moment.
                    sink = Mathf.SmoothStep(0f, 1f, t / swap) * (1f - Mathf.SmoothStep(0f, 1f, p / 0.45f));
                    if (RatingRules.LevelOf(rankBefore).Index != RatingRules.LevelOf(status.RankFrom).Index)
                        wide = Mathf.Max(0.04f, Mathf.Abs(Mathf.Cos(Mathf.PI / 2f * (done ? 1f - Mathf.SmoothStep(0f, 1f, p / 0.38f) : Mathf.SmoothStep(0f, 1f, t / swap)))));
                    _level.style.opacity = done ? Mathf.Clamp01(p / 0.3f) : 1f - Mathf.Clamp01((t - 0.12f) / 0.3f);
                    _level.style.translate = new Translate(0f, done ? -9f * (1f - EaseOut(p / 0.35f)) : 9f * Mathf.Clamp01((t - 0.12f) / 0.3f));
                    _tile.Face(t > 0.12f && p < 0.38f, 0f, 0f, blink: true);
                }
                else
                {
                    if (kind == RankKind.Step)
                        hop = done && p < 0.68f ? Mathf.Abs(Mathf.Sin(p / 0.45f * Mathf.PI)) * (p < 0.45f ? 7f : 3f) : 0f;
                    else if (done)
                        scale = 0.55f + 0.45f * Settle(p / 0.38f);
                    else
                        (turn, scale) = (Mathf.Sin(t * 46f) * 7.5f * t / swap, 1f + 0.12f * t / swap);
                    float pop = done ? 1.35f - 0.35f * Settle(p / 0.35f) : 1f;
                    _level.style.scale = new Scale(new Vector3(pop, pop, 1f));
                    _level.style.color = done ? new StyleColor(Color.Lerp(color, Color.white, 0.3f)) : StyleKeyword.Null;
                    _tile.Face(done && p < 1.3f, 0f, hop);
                    _tile.LastStar = kind == RankKind.Step && done ? Settle(p / 0.35f) : 1f;
                    _stars.Show(p, color, _size * 0.45f, _size * (kind == RankKind.Rank ? 0.9f : 0.5f), _size * 0.06f);
                }
                scale *= 1f - 0.05f * sink;
                _tile.style.scale = new Scale(new Vector3(scale * wide, scale, 1f));
                _tile.style.rotate = new Rotate(turn);
                _tile.style.translate = new Translate(0f, 4f * sink);
                _tile.style.opacity = 1f - 0.3f * sink;
            }

            private void Rest()
            {
                if (!_posed)
                    return;
                _posed = false;
                _stars.RemoveFromHierarchy();
                _fill.style.transitionDuration = _gain.style.transitionDuration = StyleKeyword.Null;
                _flash.style.opacity = 0f;
                _level.style.scale = _tile.style.scale = StyleKeyword.Null;
                _level.style.translate = _tile.style.translate = StyleKeyword.Null;
                _level.style.opacity = _tile.style.opacity = StyleKeyword.Null;
                _level.style.color = StyleKeyword.Null;
                _level.style.alignSelf = StyleKeyword.Null;
                _tile.style.rotate = StyleKeyword.Null;
                _tile.Face(false, 0f);
                _tile.LastStar = 1f;
            }

            public void Show(RatingStatus status, int? change = null)
            {
                Rest();
                Fill(status, change);
            }

            private void Fill(RatingStatus status, int? change)
            {
                int level = RatingRules.LevelOf(status.RankFrom).Index;
                _tile.RankFrom = status.RankFrom;
                _number.text = RatedState.Number(status.Rating);
                _level.text = RatedState.LevelLine(status);
                if (_best != null)
                {
                    _best.text = RatedState.BestLine(status);
                    _best.style.display = _best.text.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
                }
                _change.style.display = change.HasValue ? DisplayStyle.Flex : DisplayStyle.None;
                if (change is int by)
                {
                    _change.text = RatedState.Signed(by);
                    _change.EnableInClassList("is-loss", by < 0);
                }
                if (_line != null)
                {
                    int recent = RatedState.RecentChange(status);
                    _line.Values = status.History;
                    _line.style.visibility = status.History != null && status.History.Length > 1 ? Visibility.Visible : Visibility.Hidden;
                    _recent.text = recent == 0 ? "" : $"{RatedState.Signed(recent)} this month";
                    _recent.EnableInClassList("is-loss", recent < 0);
                    int division = RatingRules.DivisionOf(status.RankFrom);
                    Display(_goal, division > 0);
                    Display(_level, division == 0); // the top rank has nothing after it
                    if (division > 0)
                        _next.RankFrom = RatingRules.DivisionFrom(RatingRules.LevelOf(status.RankFrom), division + 1);
                }
                float now = RatedState.Progress(status.Rating, status.RankFrom);
                float before = Math.Min(now, RatedState.Progress(status.Rating - Math.Max(0, change ?? 0), status.RankFrom));
                _fill.style.width = Length.Percent(before * 100f);
                _fill.style.backgroundColor = RankBadge.RobotColorOf(_theme, level);
                _gain.style.width = Length.Percent((now - before) * 100f);
            }
        }

        private RatedController _rated;
        private ReminderController _reminder;
        private RatingView _homeRating, _puzzlesRating, _dailyRating, _ratedNow, _ratedAfter;
        private Button _homeRated, _puzzlesPlay, _ratedGiveUp, _ratedNext, _ratedWatch, _ratedRetry, _ratedShare, _ratedNextLevel;
        private VisualElement _ratedNowCard, _ratedBoardCard, _ratedResultCard, _ratedLevelCard, _ratedSquares, _dailyRatedSlot;
        private Label _speedGone, _ratedHeadline, _ratedDetail, _ratedFacts, _ratedNotice, _ratedLevelTitle, _ratedLevelNumber, _ratedLevelChange;
        private VisualElement _speedFill, _sheetBar, _sheetBarFill, _puzzlesRows;
        private RatingLine _puzzlesLine;
        private readonly StakesRow _stakes = new StakesRow();
        private Label _puzzlesRecent, _puzzlesBoardNote;
        private readonly List<VisualElement> _ranks = new List<VisualElement>();
        private RatingLeaderboard _shownRatingBoard;
        private readonly List<VisualElement> _levelPawns = new List<VisualElement>(), _levelSteps = new List<VisualElement>();
        private RankBadge _ratedLevelTile, _profileTile, _topbarTile;
        private string _shownRatedSquares;
        private float _giveUpAskedUntil;
        private long _ratedBoardSeen, _ratedResultSeen, _ratedLevelSeen;

        private Label _homeDailyFreeze;
        private VisualElement _homeSaved, _homeSavedDays;
        private Label _homeSavedTitle, _homeSavedText;
        private string _shownSavedDays;

        private VisualElement _dailyReminder, _reminderButtons;
        private Label _dailyReminderTitle, _dailyReminderText;
        private Button _reminderYes, _reminderEmail, _reminderNo;
        private bool _reminderShowHow, _launchedDaily;
        private VisualElement _reminderRow, _offerTimeRow, _reminderTimeRow, _reminderEmailRow;
        private Label _offerTime, _reminderTime, _reminderMessage;

        private void BindRated()
        {
            _screens[Screen.Rated] = _root.Q("screen-rated");
            _homeRating = new RatingView(Theme, _root.Q("home-rating-slot"), line: true);
            _dailyRatedSlot = _root.Q("daily-rating-slot");
            _dailyRating = new RatingView(Theme, _dailyRatedSlot);
            _ratedNow = new RatingView(Theme, _root.Q("rated-now-slot"));
            _ratedAfter = new RatingView(Theme, _root.Q("rated-after-slot"));
            _homeRated = Click("home-rated", OpenRated);
            Click("daily-one-more", OpenRated);

            _ratedNowCard = _root.Q("rated-now");
            _ratedBoardCard = _root.Q("rated-board");
            _ratedBoardCard.Add(_stakes);
            _ratedResultCard = _root.Q("rated-result");
            _ratedLevelCard = _root.Q("rated-level");
            _speedFill = _root.Q("rated-speed-fill");
            _speedGone = _root.Q<Label>("rated-speed-gone");
            _sheetBar = _root.Q("sheet-bar");
            _sheetBarFill = _root.Q("sheet-bar-fill");
            _ratedGiveUp = Click("rated-give-up", GiveUpRated);
            _ratedHeadline = _root.Q<Label>("rated-headline");
            _ratedDetail = _root.Q<Label>("rated-detail");
            _ratedFacts = _root.Q<Label>("rated-facts");
            _ratedSquares = _root.Q("rated-squares");
            _ratedNext = Click("rated-next", _rated.Next);
            _ratedWatch = Click("rated-watch", () =>
            {
                _rated.WatchShortest();
                _ratedResultSeen = _rated.State.BoardId;
                _sheetTarget = 0f;
            });
            Click("rated-done", DoneForToday);
            Click("rated-level-done", DoneForToday);
            _ratedNotice = _root.Q<Label>("rated-notice");
            _ratedRetry = Click("rated-retry", _rated.Retry);

            _rankMoment = new RankStage(Theme, () => _rankMoveAt = Mathf.Min(_rankMoveAt, Time.time - RankOver));
            _boardOverlay.parent.Insert(_boardOverlay.parent.IndexOf(_boardOverlay), _rankMoment);
            _ratedLevelTile = new RankBadge(Theme, 104f);
            _root.Q("rated-level-tile").Add(_ratedLevelTile);
            _ratedLevelTitle = _root.Q<Label>("rated-level-title");
            _ratedLevelNumber = _root.Q<Label>("rated-level-number");
            _ratedLevelChange = _root.Q<Label>("rated-level-change");
            VisualElement crew = _root.Q("rated-level-crew"), steps = _root.Q("rated-level-steps");
            for (int i = 0; i < 4; i++)
            {
                VisualElement pawn = Pawn("tutorial-pawn", 40f);
                pawn.style.transitionDelay = new List<TimeValue> { new TimeValue(0.25f + 0.09f * i), new TimeValue(0.25f + 0.09f * i) };
                crew.Add(pawn);
                _levelPawns.Add(pawn);
            }
            for (int i = 0; i < RatingRules.LevelCount; i++)
            {
                RatingLevel level = RatingRules.Level(i);
                var step = new VisualElement();
                step.AddToClassList("level-step");
                step.Add(new RankBadge(Theme, 34f, i));
                step.Add(new Label(RatedState.Number(level.From)));
                steps.Add(step);
                _levelSteps.Add(step);
            }
            _ratedNextLevel = Click("rated-level-next", _rated.Next);
            _ratedShare = Click("rated-level-share", _rated.ShareLevel);

            _profileAvatar.Add(_profileTile = new RankBadge(Theme, 34f));
            _root.Q("topbar-avatar").Add(_topbarTile = new RankBadge(Theme, 36f));
            _profileTile.AddToClassList("avatar-badge");
            _topbarTile.AddToClassList("avatar-badge");

            BindPuzzles();
            BindReminder();
            _daily.PlayerChanging += _rated.ChangePlayer;
            _daily.PlayerChanged += _reminder.Forget;
            _account.SignedInNow += _reminder.Reload;
        }

        // The Puzzles tab: the rating and the leaderboard. No board yet, so no clock.
        private void BindPuzzles()
        {
            _screens[Screen.Puzzles] = _root.Q("screen-puzzles");
            _puzzlesRating = new RatingView(Theme, _root.Q("puzzles-rating-slot"), size: 76f, best: true);
            _puzzlesLine = new RatingLine();
            _root.Q("puzzles-line-slot").Add(_puzzlesLine);
            PlaceTrend();
            _puzzlesRecent = _root.Q<Label>("puzzles-recent");
            _puzzlesPlay = Click("puzzles-play", OpenRated);
            _puzzlesRows = _root.Q("puzzles-rows");
            _puzzlesBoardNote = _root.Q<Label>("puzzles-board-note");
            SetUpRankReplay();
            _puzzlesRating.Tile.pickingMode = PickingMode.Position;
            _puzzlesRating.Tile.RegisterCallback<ClickEvent>(e => ReplayRank(_rated.State.Status.RankFrom));
            _ranksHint = _root.Q<Label>("puzzles-ranks-hint");
            VisualElement ranks = _root.Q("puzzles-ranks");
            for (int i = RatingRules.LevelCount - 1; i >= 0; i--)
            {
                RatingLevel level = RatingRules.Level(i);
                var row = new VisualElement();
                row.AddToClassList("rank-row");
                var text = new VisualElement();
                text.AddToClassList("rank-text");
                var name = new Label(level.Name);
                name.AddToClassList("lb-name");
                text.Add(name);
                var from = new Label(RatedState.Number(level.From));
                from.AddToClassList("rank-from");
                text.Add(from);
                row.Add(text);
                int divisions = i < RatingRules.LevelCount - 1 ? RatingRules.Divisions : 1;
                for (int division = 1; division <= divisions; division++)
                {
                    int start = divisions > 1 ? RatingRules.DivisionFrom(level, division) : level.From;
                    var tile = new VisualElement();
                    tile.AddToClassList("rank-tile");
                    var badge = new RankBadge(Theme, 42f, i);
                    badge.RankFrom = start;
                    tile.Add(badge);
                    tile.RegisterCallback<ClickEvent>(e =>
                    {
                        if (HasReached(start))
                            ReplayRank(start);
                    });
                    row.Add(tile);
                    _tiles.Add((start, tile, badge));
                }
                ranks.Add(row);
                _ranks.Insert(0, row);
            }
        }

        private readonly List<(int Start, VisualElement Tile, RankBadge Badge)> _tiles = new List<(int Start, VisualElement Tile, RankBadge Badge)>();
        private Label _ranksHint;

        // The month's line: beside the rating, or on a row of its own where the card is narrow.
        private void PlaceTrend()
        {
            VisualElement trend = _root.Q("puzzles-trend");
            if (Compact || _medium)
                _puzzlesPlay.parent.Insert(1, trend);
            else
                _puzzlesRating.Tile.parent.Add(trend);
        }

        private bool HasReached(int rankFrom) => Mathf.Max(_rated.State.Status.Best, _rated.State.Status.RankFrom) >= rankFrom;

        private void ShowPuzzles()
        {
            _rated.RefreshLeaderboard();
            RatingStatus status = _rated.State.Status;
            _puzzlesRating.Show(status);
            bool line = status.History != null && status.History.Length > 1;
            Display(_puzzlesLine.parent.parent, line);
            _puzzlesLine.Values = status.History;
            int recent = RatedState.RecentChange(status);
            _puzzlesRecent.text = recent == 0 ? "Last 30 days" : $"{RatedState.Signed(recent)} this month";
            _puzzlesPlay.text = PuzzleWaiting ? "Back to your puzzle" : "Play";
            int rank = RatingRules.LevelOf(status.RankFrom).Index;
            for (int i = 0; i < _ranks.Count; i++)
            {
                _ranks[i].EnableInClassList("is-me", i == rank);
                _ranks[i].EnableInClassList("is-ahead", !HasReached(RatingRules.Level(i).From));
            }
            foreach ((int start, VisualElement tile, RankBadge badge) in _tiles)
            {
                bool reached = HasReached(start), plays = reached && start >= RatingRules.Level(1).From && !_still;
                badge.Ahead = !reached;
                badge.CanPlay = plays;
                tile.EnableInClassList("rank-tap", plays);
            }
            bool any = HasReached(RatingRules.Level(1).From) && !_still;
            _ranksHint.text = !any ? "" : Compact || Viewport.TouchPrimary ? "Tap a badge to replay it" : "Click a badge to replay it";
            _puzzlesRating.Tile.CanPlay = rank > 0 && !_still;
            _puzzlesRating.Tile.EnableInClassList("rank-tap", rank > 0 && !_still);

            RatingLeaderboard board = _rated.Leaderboard;
            if (board == null)
            {
                _puzzlesRows.Clear();
                _shownRatingBoard = null;
                _puzzlesBoardNote.text = "Loading...";
            }
            else if (board != _shownRatingBoard)
            {
                _shownRatingBoard = board;
                _puzzlesRows.Clear();
                foreach (RatingEntry entry in board.Top)
                    _puzzlesRows.Add(RatingRow(entry.Rank, entry.IsMe ? "You" : entry.Name, entry.Rating, entry.RankFrom, entry.IsMe));
                if (board.MyRank > 0 && !Array.Exists(board.Top, e => e.IsMe))
                    _puzzlesRows.Add(RatingRow(board.MyRank, "You", status.Rating, status.RankFrom, true));
                _puzzlesBoardNote.text = board.Needed > 0 ? "Finish a puzzle to get on it." : "";
            }
            Display(_puzzlesBoardNote, _puzzlesBoardNote.text.Length > 0);
        }

        private VisualElement RatingRow(int place, string name, int rating, int rankFrom, bool me)
        {
            var row = new VisualElement();
            row.AddToClassList("lb-row");
            row.EnableInClassList("is-me", me);
            var rank = new Label(place.ToString());
            rank.AddToClassList("lb-rank");
            if (place <= 3)
                rank.AddToClassList($"lb-rank--{place}");
            var badge = new RankBadge(Theme, 26f) { RankFrom = rankFrom };
            badge.AddToClassList("lb-badge");
            var who = new Label(name);
            who.AddToClassList("lb-name");
            var number = new Label(RatedState.Number(rating));
            number.AddToClassList("lb-streak");
            row.Add(rank);
            row.Add(badge);
            row.Add(who);
            row.Add(number);
            return me ? OwnRow(row) : row;
        }

        private bool PuzzleWaiting => _rated.State.Status.Waiting || _rated.State.Stage == RatedStage.Playing;

        private void OpenRated()
        {
            if (_game.Match.InLobby)
            {
                AskToLeave(OpenRated);
                return;
            }
            if (_daily.State.IsActive || _daily.Shown.IsOpen)
                _daily.Close(backToPractice: true);
            _mini.Close(backToPractice: true);
            _chosen = Screen.Puzzles;
            _rated.Open();
        }

        // It costs rating, so the first click only asks.
        private void GiveUpRated()
        {
            if (Time.time >= _giveUpAskedUntil)
            {
                _giveUpAskedUntil = Time.time + 4f;
                return;
            }
            _giveUpAskedUntil = 0f;
            _sheetTarget = 0f; // the shortest plays on the board
            _rated.GiveUp();
        }

        private static void Display(VisualElement element, bool shown) => element.style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;

        // The rating wherever it's shown outside the rated screen.
        private void ShowRating(Screen screen)
        {
            RatingStatus status = _rated.State.Status;
            if ((screen == Screen.Home && !_tutorial.IsActive) || screen == Screen.Puzzles || screen == Screen.Daily)
                _rated.RefreshStatus();
            if (screen == Screen.Home && !_tutorial.IsActive)
                _rated.RefreshLeaderboard(); // ready before Puzzles is opened
            if (screen != Screen.Rated)
                HideRankMoment();
            ShowRankReplay(screen);
            // The profile picture: the rank badge once there is a rank, a plain robot before that.
            _profileTile.RankFrom = _topbarTile.RankFrom = screen == Screen.Rated && RankPending(_rated.State) ? _rated.State.Result.RankBefore : status.RankFrom;
            foreach (VisualElement avatar in new[] { _profileAvatar, _topbarAvatar })
                avatar.EnableInClassList("is-ranked", status.Played > 0);
            Display(_sheetBar, screen == Screen.Rated && _rated.State.Stage == RatedStage.Playing);
            if (screen == Screen.Home)
            {
                _homeRating.Show(status);
                _homeRated.text = PuzzleWaiting ? "Keep going" : "Play a puzzle";
            }
            else if (screen == Screen.Puzzles)
                ShowPuzzles();
            else if (screen == Screen.Daily)
                _dailyRating.Show(status);
        }

        private bool _speedInView;

        // The sheet's head while playing: how far to the next rank. The speed bonus takes its place only where the phone is
        // too short to show the card's own bar.
        private void ShowSheetBar(RatingStatus status, float speedLeft)
        {
            VisualElement bar = _speedFill.parent;
            _speedInView = bar.worldBound.yMax <= _side.worldBound.yMax;
            _sheetBarFill.style.width = Length.Percent((_speedInView ? RatedState.Progress(status.Rating, status.RankFrom) : speedLeft) * 100f);
            _sheetBarFill.style.backgroundColor = _speedInView
                ? RankBadge.RobotColorOf(Theme, RatingRules.LevelOf(status.RankFrom).Index) : new StyleColor(StyleKeyword.Null);
        }

        private void ShowRated()
        {
            RatedState rated = _rated.State;
            bool result = rated.Result != null, sending = rated.Stage == RatedStage.Sending, loading = rated.Stage == RatedStage.Loading;
            ShowRankMove(rated);
            bool pending = RankPending(rated), level = result && rated.NewLevel != null && !pending;
            bool board = rated.Stage == RatedStage.Playing || sending;
            Display(_ratedNowCard, !result && !(Compact && board));
            Display(_ratedBoardCard, board);
            Display(_ratedResultCard, result && !level);
            Display(_ratedLevelCard, level);
            Display(_ratedGiveUp, rated.Stage == RatedStage.Playing);
            Display(_ratedRetry, rated.Stage == RatedStage.Error);
            string notice = rated.Stage == RatedStage.Error ? rated.Error : sending ? "Checking..." : loading && !result ? "Finding your puzzle..." : "";
            _ratedNotice.text = notice;
            Display(_ratedNotice, notice.Length > 0);

            _ratedNow.Show(rated.Status);
            if (board)
            {
                float left = rated.SpeedLeft(Time.time);
                _speedFill.style.width = Length.Percent(left * 100f);
                ShowSheetBar(rated.Status, left);
                _stakes.Show(rated.Status.Rating);
                _speedGone.text = left > 0f ? "" : "Gone";
                _ratedGiveUp.text = Time.time < _giveUpAskedUntil
                    ? $"Sure? {(Touch ? "Tap" : "Click")} again to give up" : "Give up and see the shortest";
            }
            foreach (Button next in new[] { _ratedNext, _ratedNextLevel })
            {
                next.text = loading ? "Finding a puzzle..." : _shortLabels ? "Next puzzle" : "Next puzzle  (N)";
                next.SetEnabled(!loading);
            }
            if (result)
                ShowRatedResult(rated, level);
            var keyboard = UnityEngine.InputSystem.Keyboard.current;
            if (rated.Stage == RatedStage.Done && keyboard != null && keyboard.nKey.wasPressedThisFrame && !IsTyping())
                _rated.Next();

            // Compact: the board while playing and for the shortest, then the result.
            if (rated.Stage == RatedStage.Playing && _ratedBoardSeen != rated.BoardId)
            {
                _ratedBoardSeen = rated.BoardId;
                _giveUpAskedUntil = 0f;
                _sheetTarget = 0f;
            }
            if (rated.Stage == RatedStage.Done && _ratedResultSeen != rated.BoardId && (rated.Result.Moves > 0 || Session.ReplayFinished) && !pending && BurstDone())
            {
                _ratedResultSeen = rated.BoardId;
                _sheetTarget = 1f;
            }
        }

        private void ShowRatedResult(RatedState rated, bool level)
        {
            RatedResult result = rated.Result;
            if (level)
            {
                _ratedLevelTile.RankFrom = result.Status.RankFrom;
                float pop = 1.35f - 0.35f * Settle((_rankTime - RankOver) / 0.35f);
                _ratedLevelTile.style.scale = new Scale(new Vector3(pop, pop, 1f));
                _ratedLevelTitle.text = $"You made {rated.NewLevel.Name}";
                _ratedLevelNumber.text = RatedState.Number(result.Status.Rating);
                _ratedLevelChange.text = RatedState.Signed(result.Change);
                _ratedShare.text = _rated.Copied ? "Copied!" : "Share";
                for (int i = 0; i < _levelSteps.Count; i++)
                    _levelSteps[i].EnableInClassList("is-current", i == rated.NewLevel.Index);
                if (_ratedLevelSeen == result.Id)
                    return;
                _ratedLevelSeen = result.Id;
                for (int i = 0; i < _levelPawns.Count; i++)
                {
                    VisualElement pawn = _levelPawns[i];
                    PaintPawn(pawn, Theme.RobotColor((RobotColor)i));
                    if (_still)
                        continue;
                    pawn.AddToClassList("is-hidden");
                    pawn.schedule.Execute(() => pawn.RemoveFromClassList("is-hidden")).ExecuteLater(60);
                }
                return;
            }
            _ratedHeadline.text = rated.Headline;
            _ratedDetail.text = RankPending(rated) ? "" : rated.Detail;
            Display(_ratedDetail, _ratedDetail.text.Length > 0);
            // "You're Skilled 2 now!" comes with the badge, not before it.
            bool early = !_still && rated.RankMove > 0 && _rankTime < (RankPending(rated) || KindOf(rated) == RankKind.Rank ? RankPop : StepSwap);
            _ratedDetail.style.visibility = early ? Visibility.Hidden : Visibility.Visible;
            _ratedFacts.text = rated.Facts;
            if (rated.RankMove != 0 && !_still)
                _ratedAfter.Pose(result.Status, result.Change, result.RankBefore, KindOf(rated), _rankTime);
            else
                _ratedAfter.Show(result.Status, result.Change);
            Display(_ratedWatch, result.Moves != rated.Shortest.Length);
            FillSquares(_ratedSquares, rated.Moves ?? new Move[0], ref _shownRatedSquares);
        }

        // A square per move in the robot's colour, with the way it went; rebuilt only when the moves change.
        private void FillSquares(VisualElement squares, Move[] moves, ref string shown)
        {
            string key = string.Join(",", moves);
            // Loading the next board clears the moves while the result is still up.
            if (key == shown || (moves.Length == 0 && _rated.State.Stage == RatedStage.Loading && squares == _ratedSquares))
                return;
            shown = key;
            squares.Clear();
            Display(squares, moves.Length > 0);
            foreach (Move move in moves)
            {
                var square = new VisualElement();
                square.AddToClassList("square");
                var arrow = new VisualElement();
                arrow.AddToClassList("square-arrow");
                arrow.style.backgroundImage = new StyleBackground(ShapeSprites.Arrow);
                PaintMove(square, arrow, move);
                square.Add(arrow);
                squares.Add(square);
            }
        }

        // ---- The streak freeze ----

        // The day after a missed one: the streak is still going, and why.
        private void ShowSavedStreak(HomeDaily home)
        {
            bool saved = home.HasData && home.JustSaved;
            Display(_homeSaved, saved);
            if (!saved)
                return;
            _homeSavedTitle.text = $"Still {Days(home.Streak)}";
            _homeSavedText.text = home.SavedLine;
            string key = home.Number + "/" + home.Streak;
            if (key == _shownSavedDays)
                return;
            _shownSavedDays = key;
            _homeSavedDays.Clear();
            foreach (StreakDay day in home.LastDays())
            {
                var column = new VisualElement();
                column.AddToClassList("saved-day");
                var tile = new VisualElement();
                tile.AddToClassList("saved-tile");
                tile.EnableInClassList("is-solved", day.Solved);
                tile.EnableInClassList("is-frozen", day.Frozen);
                bool solved = day.Solved, frozen = day.Frozen;
                tile.generateVisualContent += context => DrawDayMark(context, solved, frozen);
                column.Add(tile);
                column.Add(new Label(day.Letters));
                _homeSavedDays.Add(column);
            }
        }

        private static void DrawDayMark(MeshGenerationContext context, bool solved, bool frozen)
        {
            if (!solved && !frozen)
                return;
            var center = new Vector2(context.visualElement.layout.width, context.visualElement.layout.height) / 2f;
            Painter2D painter = context.painter2D;
            painter.lineCap = LineCap.Round;
            painter.lineJoin = LineJoin.Round;
            painter.strokeColor = solved ? Color.white : new Color32(0xcf, 0xe5, 0xff, 255);
            painter.lineWidth = solved ? 3f : 2.4f;
            painter.BeginPath();
            if (solved)
            {
                painter.MoveTo(center + new Vector2(-6f, 0.5f));
                painter.LineTo(center + new Vector2(-1.8f, 5f));
                painter.LineTo(center + new Vector2(6.5f, -4.5f));
            }
            else
                for (int i = 0; i < 3; i++)
                {
                    float turn = Mathf.PI * (0.5f + i / 3f);
                    var arm = new Vector2(Mathf.Cos(turn), Mathf.Sin(turn)) * 8f;
                    painter.MoveTo(center - arm);
                    painter.LineTo(center + arm);
                }
            painter.Stroke();
        }

        // ---- The daily reminder: the offer after the daily, and Settings ----

        private void BindReminder()
        {
            _homeDailyFreeze = _root.Q<Label>("home-daily-freeze");
            _homeSaved = _root.Q("home-saved");
            _homeSavedDays = _root.Q("home-saved-days");
            _homeSavedTitle = _root.Q<Label>("home-saved-title");
            _homeSavedText = _root.Q<Label>("home-saved-text");

            _dailyReminder = _root.Q("daily-reminder");
            _reminderButtons = _root.Q("reminder-buttons");
            _dailyReminderTitle = _root.Q<Label>("reminder-title");
            _dailyReminderText = _root.Q<Label>("reminder-text");
            _reminderYes = Click("reminder-yes", () =>
            {
                if (_reminder.Way == ReminderWay.HomeScreen)
                    _reminderShowHow = true;
                else
                    _reminder.TurnOn(byEmail: false, fromOffer: true);
            });
            _reminderEmail = Click("reminder-email", () => RemindByEmail(fromOffer: true));
            _reminderNo = Click("reminder-no", _reminder.Decline);
            _offerTimeRow = new VisualElement();
            _offerTimeRow.AddToClassList("offer-time");
            _offerTimeRow.Add(new Label("Time"));
            _offerTimeRow.Add(HourStepper(out _offerTime));
            _dailyReminder.Insert(_dailyReminder.IndexOf(_reminderButtons), _offerTimeRow);

            VisualElement list = _root.Q("settings-reminder");
            _reminderRow = AddRow(list);
            AddSwitch(_reminderRow, "Daily reminder", () => _reminder.Info != null && _reminder.Info.On, ToggleReminder);
            _reminderTimeRow = AddRow(list);
            _reminderTimeRow.Add(SettingLabel("Time"));
            _reminderTimeRow.Add(HourStepper(out _reminderTime));
            _reminderEmailRow = AddRow(list);
            AddSwitch(_reminderEmailRow, "Send it by email", () => _reminder.Info != null && _reminder.Info.ByEmail,
                () => _reminder.TurnOn(!_reminder.Info.ByEmail));
            _reminderMessage = new Label();
            _reminderMessage.AddToClassList("setting-hint");
            _reminderMessage.AddToClassList("reminder-message");
            list.Add(_reminderMessage);

            ReminderPush.Clicked += () =>
            {
                UsageTracker.Track("reminder_open");
                OpenDaily();
            };
            ReminderPush.ListenForClicks();
        }

        private VisualElement HourStepper(out Label time)
        {
            var stepper = new VisualElement();
            stepper.AddToClassList("mini-stepper");
            time = new Label();
            time.AddToClassList("mini-stepper-value");
            stepper.Add(HourButton("−", -1));
            stepper.Add(time);
            stepper.Add(HourButton("+", 1));
            return stepper;
        }

        private Button HourButton(string text, int step)
        {
            var button = new Button { text = text };
            button.AddToClassList("btn");
            AddShadow(button);
            button.clicked += () =>
            {
                if (_reminder.Info != null)
                    _reminder.SetHour(_reminder.Info.Hour + step);
                button.Blur();
            };
            return button;
        }

        // Email goes to the account's address, so a guest signs in first.
        private void RemindByEmail(bool fromOffer = false)
        {
            if (!string.IsNullOrEmpty(_reminder.Info?.Email))
                _reminder.TurnOn(byEmail: true, fromOffer);
            else if (!_profilePopover.ClassListContains("is-open"))
                TogglePopover(_profilePopover);
        }

        private void ToggleReminder()
        {
            if (_reminder.Info == null)
                return;
            if (_reminder.Info.On)
                _reminder.TurnOff();
            else if (_reminder.Way == ReminderWay.Push)
                _reminder.TurnOn(byEmail: false);
            else
                RemindByEmail();
        }

        private void ShowReminder(Screen screen)
        {
            _reminder.Tick();
            if (_game.LaunchedIntoDaily && !_launchedDaily)
            {
                _launchedDaily = true;
                OpenDaily();
            }
            bool settings = _settings.ClassListContains("is-open");
            bool solved = screen == Screen.Daily && _daily.State.Stage == DailyStage.Playing && _daily.State.HasSolved;
            if (settings || screen == Screen.Daily || (screen == Screen.Home && !_tutorial.IsActive))
                _reminder.Load(); // before it's needed: the card then comes with the rest
            ReminderInfo info = _reminder.Info;
            ReminderWay way = settings || solved ? _reminder.Way : ReminderWay.None;

            bool offer = solved && !ReminderWaits && info != null && (_reminder.JustTurnedOn || (!info.On && way != ReminderWay.None && !_reminder.Declined));
            Display(_dailyReminder, offer);
            if (offer)
            {
                bool on = info.On, guest = string.IsNullOrEmpty(info.Email);
                _dailyReminderTitle.text = on ? "Reminder on" : "Remind you tomorrow?";
                string phone = guest
                    ? "Sign in first to bring your streak. Then in Safari tap Share, Add to Home Screen, and open Ricochet from there."
                    : "In Safari tap Share, then Add to Home Screen, and open Ricochet from there.";
                _dailyReminderText.text = on ? $"See you at {ReminderOffer.Hour(info.Hour)}. Change it in Settings."
                    : _reminder.Message ?? (way != ReminderWay.HomeScreen ? "One a day, and only if you haven't solved it."
                    : _reminderShowHow ? phone
                    : info.CanEmail ? "Add Ricochet to your Home Screen for notifications, or get an email."
                    : "Add Ricochet to your Home Screen for notifications.");
                Display(_reminderButtons, !on);
                Display(_offerTimeRow, !on && (way == ReminderWay.Push || (info.CanEmail && !guest && !_reminderShowHow)));
                _offerTime.text = ReminderOffer.Hour(info.Hour);
                Display(_reminderYes, way == ReminderWay.Push || (way == ReminderWay.HomeScreen && !_reminderShowHow));
                _reminderYes.text = _reminder.Busy ? "Turning on..." : way == ReminderWay.HomeScreen ? "Show me how" : "Remind me";
                Display(_reminderEmail, way == ReminderWay.Email || (way == ReminderWay.HomeScreen && info.CanEmail));
                _reminderEmail.text = guest ? "Sign in for emails" : "Email me";
                Display(_reminderNo, way != ReminderWay.HomeScreen || !info.CanEmail || _reminderShowHow);
                _reminderYes.SetEnabled(!_reminder.Busy);
                _reminderEmail.SetEnabled(!_reminder.Busy);
            }

            if (!settings)
                return;
            bool available = info != null && (info.On || way != ReminderWay.None);
            bool canEmail = info != null && info.On && info.CanEmail && !string.IsNullOrEmpty(info.Email) && (way == ReminderWay.Push || !info.ByEmail);
            Display(_reminderRow, available);
            Display(_reminderTimeRow, available && info.On);
            Display(_reminderEmailRow, available && canEmail);
            if (available)
                _reminderTime.text = ReminderOffer.Hour(info.Hour);
            string message = _reminder.Message ?? (available && !info.On && way != ReminderWay.Push && string.IsNullOrEmpty(info.Email)
                ? "Sign in to get it by email." : "");
            _reminderMessage.text = message;
            Display(_reminderMessage, message.Length > 0);
        }
    }
}

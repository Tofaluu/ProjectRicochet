using System;
using System.Collections.Generic;
using Ricochet.Client.Theme;
using SharedLogic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Ricochet.Client.App
{
    // The tabs' icons and the streak flame: the board's robots and wood, drawn once. Their animations only move, turn and scale
    // the finished parts, and play once.
    public partial class AppUI
    {
        private const float IconSize = 30f;

        private enum NavIconKind { Home, Daily, Mini, Puzzles, Friends, Practice, Settings }

        private enum FlameState { Waiting, Lit, Frozen }

        /// <summary>A drawing on a 48 x 48 grid, made of parts that can move by themselves.</summary>
        private abstract class Drawing : VisualElement
        {
            protected readonly float K;
            private IVisualElementScheduledItem _run;
            private Action<float> _pose;
            private float _start, _length;

            protected Drawing(float size)
            {
                K = size / 48f;
                pickingMode = PickingMode.Ignore;
                style.width = style.height = size;
                style.flexShrink = 0;
            }

            /// <summary>Plays the pose from 0 to <paramref name="length"/> seconds; ending on the last one is up to the pose.</summary>
            protected void Play(Action<float> pose, float length)
            {
                _run?.Pause();
                _pose = pose;
                _length = length;
                _start = Time.unscaledTime;
                pose(0f);
                _run = schedule.Execute(Step).Every(0).Until(() => _pose == null);
            }

            protected bool Playing => _pose != null;

            protected void Stop()
            {
                _run?.Pause();
                _pose = null;
            }

            private void Step()
            {
                float t = Mathf.Min(Time.unscaledTime - _start, _length);
                _pose?.Invoke(t);
                if (t >= _length)
                    _pose = null;
            }

            protected VisualElement Part(VisualElement parent, string className = null, Action<Painter2D> draw = null)
            {
                var part = new VisualElement { pickingMode = PickingMode.Ignore, usageHints = UsageHints.DynamicTransform };
                part.style.position = Position.Absolute;
                part.style.left = part.style.top = part.style.right = part.style.bottom = 0f;
                if (className != null)
                    part.AddToClassList(className);
                if (draw != null)
                    part.generateVisualContent += context => draw(context.painter2D);
                parent.Add(part);
                return part;
            }

            protected VisualElement Robot(VisualElement parent, float x, float y, float radius, Color color, float look = 0f)
            {
                VisualElement pawn = Pawn("icon-pawn", 2f * radius * K, new Vector2(look, 0f));
                pawn.usageHints = UsageHints.DynamicTransform;
                pawn.style.position = Position.Absolute;
                pawn.style.left = (x - radius) * K;
                pawn.style.top = (y - radius) * K;
                PaintPawn(pawn, color);
                parent.Add(pawn);
                return pawn;
            }

            protected void Move(VisualElement part, float x, float y) => part.style.translate = new Translate(x * K, y * K);

            protected static void Size(VisualElement part, float x, float y) => part.style.scale = new Scale(new Vector2(x, y));

            protected Vector2 At(float x, float y) => new Vector2(x, y) * K;

            protected void Box(Painter2D painter, float x, float y, float w, float h, float r, Color color)
            {
                painter.fillColor = color;
                painter.BeginPath();
                painter.MoveTo(At(x + r, y));
                painter.ArcTo(At(x + w, y), At(x + w, y + h), r * K);
                painter.ArcTo(At(x + w, y + h), At(x, y + h), r * K);
                painter.ArcTo(At(x, y + h), At(x, y), r * K);
                painter.ArcTo(At(x, y), At(x + w, y), r * K);
                painter.ClosePath();
                painter.Fill();
            }

            protected void Disc(Painter2D painter, float x, float y, float r, Color color)
            {
                painter.fillColor = color;
                painter.BeginPath();
                painter.Arc(At(x, y), r * K, 0f, 360f);
                painter.Fill();
            }

            protected void Line(Painter2D painter, float width, Color color, params Vector2[] points)
            {
                painter.strokeColor = color;
                painter.lineWidth = width * K;
                painter.lineCap = LineCap.Round;
                painter.lineJoin = LineJoin.Round;
                painter.BeginPath();
                painter.MoveTo(points[0] * K);
                for (int i = 1; i < points.Length; i++)
                    painter.LineTo(points[i] * K);
                painter.Stroke();
            }

            /// <summary>The value at <paramref name="t"/> between keys given as time, value, time, value...</summary>
            protected static float Key(float t, float[] keys, bool even = false)
            {
                if (t <= keys[0])
                    return keys[1];
                for (int i = 2; i < keys.Length; i += 2)
                    if (t < keys[i])
                    {
                        float u = (t - keys[i - 2]) / (keys[i] - keys[i - 2]);
                        return Mathf.Lerp(keys[i - 1], keys[i + 1], even ? u : 1f - (1f - u) * (1f - u));
                    }
                return keys[keys.Length - 1];
            }
        }

        /// <summary>A tab's icon. It plays when its tab opens.</summary>
        private sealed class NavIcon : Drawing
        {
            private static readonly Color Maple = new Color32(0xe3, 0xbd, 0x84, 255), MapleEdge = new Color32(0xc9, 0x9a, 0x5b, 255),
                Walnut = new Color32(0x99, 0x61, 0x2f, 255), WalnutEdge = new Color32(0x55, 0x30, 0x0f, 255), Doorway = new Color32(0x3b, 0x22, 0x12, 255),
                Paper = new Color32(0xfb, 0xf0, 0xd9, 255), PaperEdge = new Color32(0xcb, 0xb6, 0x8c, 255), Square = new Color32(0xd9, 0xc7, 0x9f, 255),
                Star = new Color32(0xc9, 0x7a, 0x0c, 255), StarTile = new Color32(0xf3, 0xc0, 0x4a, 255), Trail = new Color32(0x8f, 0xd9, 0xa8, 255),
                Gear = new Color32(0xb5, 0x8b, 0x5c, 255), GearEdge = new Color32(0x6b, 0x4a, 0x2c, 255), GearFace = new Color32(0xcb, 0xa8, 0x77, 255),
                GearHole = new Color32(0x2b, 0x1a, 0x0d, 255),
                Mug = new Color32(0x3a, 0xa3, 0x9c, 255), MugEdge = new Color32(0x1f, 0x6a, 0x66, 255), MugRim = new Color32(0x6c, 0xc9, 0xc1, 255);

            private const float Onto = 19.5f, Length = 0.78f;
            private static readonly float[] Pop = { 0f, 13f, 0.27f, -2.5f, 0.5f, 0f }, Lid = { 0f, 0f, 0.16f, -3f, 0.32f, 0.6f, 0.45f, 0f },
                StampSize = { 0.12f, 2.2f, 0.5f, 1f }, StampShown = { 0.12f, 0f, 0.3f, 1f },
                Slide = { 0f, 0f, 0.25f, 20f, 0.32f, 21f, 0.41f, 18.7f, 0.55f, Onto }, Back = { 0f, Onto, 0.2f, 0f },
                Bump = { 0f, -5f, 0.2f, 2f, 0.33f, -2f, 0.5f, 0f }, Across = { 0f, -23f, 0.23f, 0f }, Up = { 0.27f, 20f, 0.46f, -1.5f, 0.55f, 0f },
                Dots = { 0f, 0.05f, 0.1f, 0.18f, 0.32f }, Turn = { 0f, -90f, 0.4f, 5f, 0.55f, 0f }, Blink = { 0.6f, 1f, 0.68f, 0.1f, 0.76f, 1f };

            private readonly NavIconKind _kind;
            private readonly List<VisualElement> _eyes, _dots = new List<VisualElement>();
            private readonly VisualElement _robot, _other;
            private bool _active;

            public NavIcon(NavIconKind kind, GameTheme theme) : base(IconSize)
            {
                _kind = kind;
                AddToClassList("nav-icon");
                switch (kind)
                {
                    case NavIconKind.Home:
                        Part(this, draw: p =>
                        {
                            Box(p, 9f, 23f, 30f, 20f, 3f, MapleEdge);
                            Box(p, 9f, 21f, 30f, 19.5f, 3f, Maple);
                            Box(p, 14f, 21f, 20f, 19f, 9.5f, Doorway);
                            Box(p, 14f, 31f, 20f, 9f, 0.5f, Doorway);
                        });
                        // Only the doorstep hides the robot; the roof is drawn over it.
                        VisualElement door = Part(this);
                        door.style.bottom = 8f * K;
                        door.style.overflow = Overflow.Hidden;
                        _robot = Robot(Part(door, "nav-lift"), 24f, 33f, 8.6f, theme.RobotColor(RobotColor.Red));
                        _other = Part(this, draw: p =>
                        {
                            Line(p, 7f, WalnutEdge, new Vector2(5f, 23.5f), new Vector2(24f, 7.5f), new Vector2(43f, 23.5f));
                            Line(p, 6f, Walnut, new Vector2(5f, 22f), new Vector2(24f, 6f), new Vector2(43f, 22f));
                        });
                        break;
                    case NavIconKind.Daily:
                        Color strip = theme.RobotColor(RobotColor.Red);
                        _robot = Robot(Part(this, "nav-lift"), 24f, 16f, 11.5f, theme.RobotColor(RobotColor.Blue));
                        Part(this, draw: p =>
                        {
                            Box(p, 6f, 21f, 36f, 23f, 4.5f, PaperEdge);
                            Box(p, 6f, 19f, 36f, 22.5f, 4.5f, strip);
                            Box(p, 6f, 27f, 36f, 14.5f, 4.5f, Paper);
                            Box(p, 6f, 27f, 36f, 6f, 0.1f, Paper);
                            for (int i = 0; i < 6; i++)
                                Box(p, 11f + 7.3f * (i % 4), i < 4 ? 30f : 35.5f, 5f, 4f, 1.2f, Square);
                        });
                        Color done = theme.RobotColor(RobotColor.Green);
                        _other = Part(this, draw: p => Box(p, 25.6f, 35.5f, 5f, 4f, 1.2f, done));
                        _other.style.transformOrigin = new TransformOrigin(28.1f * K, 37.5f * K);
                        break;
                    case NavIconKind.Mini:
                        // A coffee break's puzzle.
                        _robot = Robot(Part(this, "nav-lift"), 20.5f, 16f, 12f, theme.RobotColor(RobotColor.Yellow));
                        Part(this, draw: p =>
                        {
                            Line(p, 4.5f, MugEdge, new Vector2(35f, 28f), new Vector2(41.5f, 28f), new Vector2(44f, 30.5f), new Vector2(44f, 35.5f), new Vector2(41.5f, 38f), new Vector2(34f, 38f));
                            Line(p, 3.5f, Mug, new Vector2(35f, 27f), new Vector2(41.5f, 27f), new Vector2(44f, 29.5f), new Vector2(44f, 34.5f), new Vector2(41.5f, 37f), new Vector2(34f, 37f));
                            Box(p, 5f, 22f, 31f, 23.5f, 7f, MugEdge);
                            Box(p, 5f, 20.5f, 31f, 23f, 7f, Mug);
                            Box(p, 3.5f, 20f, 34f, 5.5f, 2.5f, MugRim);
                        });
                        break;
                    case NavIconKind.Puzzles:
                        Part(this, draw: p =>
                        {
                            Box(p, 4f, 5f, 40f, 40f, 5f, MapleEdge);
                            Box(p, 4f, 3.5f, 40f, 39.5f, 5f, Maple);
                            Box(p, 24f, 23f, 17f, 17f, 0.5f, StarTile);
                            for (int i = 0; i < 3; i++)
                            {
                                Line(p, 1.3f, MapleEdge, new Vector2(14f + 10f * i, 4.5f), new Vector2(14f + 10f * i, 41.5f));
                                Line(p, 1.3f, MapleEdge, new Vector2(5f, 13.5f + 9.5f * i), new Vector2(43f, 13.5f + 9.5f * i));
                            }
                            p.fillColor = Star;
                            p.BeginPath();
                            for (int i = 0; i < 10; i++)
                            {
                                float turn = Mathf.PI * i / 5f, reach = i % 2 == 0 ? 7.2f : 3.7f;
                                Vector2 point = At(33f + Mathf.Sin(turn) * reach, 31.5f - Mathf.Cos(turn) * reach);
                                if (i == 0)
                                    p.MoveTo(point);
                                else
                                    p.LineTo(point);
                            }
                            p.ClosePath();
                            p.Fill();
                            Line(p, 5f, WalnutEdge, new Vector2(42.5f, 24.5f), new Vector2(42.5f, 41.5f), new Vector2(25.5f, 41.5f));
                            Line(p, 4f, Walnut, new Vector2(42.5f, 23.5f), new Vector2(42.5f, 40.5f), new Vector2(25.5f, 40.5f));
                        });
                        _robot = Robot(Part(this, "nav-start"), 13.5f, 30.5f, 8.8f, theme.RobotColor(RobotColor.Yellow), 1f);
                        break;
                    case NavIconKind.Friends:
                        _robot = Robot(Part(this, "nav-left"), 12f, 24f, 13f, theme.RobotColor(RobotColor.Red), 1f);
                        _other = Robot(Part(this, "nav-right"), 36f, 24f, 13f, theme.RobotColor(RobotColor.Blue), -1f);
                        break;
                    case NavIconKind.Practice:
                        for (int i = 0; i < Dots.Length; i++)
                        {
                            float x = 5f + 8.5f * Mathf.Min(i, 3), y = i < 4 ? 42f : 34f;
                            _dots.Add(Part(this, draw: p => Disc(p, x, y, 2.7f, Trail)));
                        }
                        _robot = Robot(Part(this, "nav-lift"), 30.5f, 16f, 14f, theme.RobotColor(RobotColor.Green));
                        break;
                    default:
                        _other = Part(Part(this, "nav-turn"), draw: p =>
                        {
                            Wheel(p, 1.2f, GearEdge);
                            Wheel(p, 0f, Gear);
                            Disc(p, 24f, 24f, 10f, GearFace);
                            Disc(p, 24f, 24f, 5.5f, GearHole);
                        });
                        break;
                }
                _eyes = this.Query(className: "pawn-eye").ToList();
            }

            public void Show(bool active, bool still)
            {
                if (_active == active)
                    return;
                _active = active;
                if (still)
                {
                    Stop();
                    Pose(Length);
                }
                else if (active)
                    Play(Pose, Length);
                else if (_kind == NavIconKind.Puzzles)
                    Play(t => Move(_robot, Key(t, Back), 0f), 0.2f);
                else
                {
                    Stop();
                    Pose(Length);
                }
            }

            private void Pose(float t)
            {
                switch (_kind)
                {
                    case NavIconKind.Home:
                        Move(_robot, 0f, Key(t, Pop));
                        Move(_other, 0f, Key(t, Lid));
                        break;
                    case NavIconKind.Daily:
                        Move(_robot, 0f, Key(t, Pop));
                        float size = Key(t, StampSize);
                        Size(_other, size, size);
                        _other.style.opacity = Key(t, StampShown);
                        break;
                    case NavIconKind.Mini:
                        Move(_robot, 0f, Key(t, Pop));
                        break;
                    case NavIconKind.Puzzles:
                        Move(_robot, _active ? Key(t, Slide, even: true) : 0f, 0f);
                        break;
                    case NavIconKind.Friends:
                        Move(_robot, Key(t, Bump), 0f);
                        Move(_other, -Key(t, Bump), 0f);
                        break;
                    case NavIconKind.Practice:
                        Move(_robot, Key(t, Across, even: true), Key(t, Up, even: true));
                        for (int i = 0; i < _dots.Count; i++)
                            _dots[i].style.opacity = Mathf.Clamp01((t - Dots[i]) / 0.12f);
                        break;
                    default:
                        _other.style.rotate = new Rotate(Angle.Degrees(Key(t, Turn)));
                        break;
                }
                foreach (VisualElement eye in _eyes)
                    Size(eye, 1f, Key(t, Blink));
            }

            private void Wheel(Painter2D painter, float drop, Color color)
            {
                Disc(painter, 24f, 24f + drop, 14.5f, color);
                for (int i = 0; i < 4; i++)
                {
                    float turn = Mathf.PI * i / 4f;
                    Vector2 middle = new Vector2(24f, 24f + drop), spoke = new Vector2(Mathf.Cos(turn), Mathf.Sin(turn)) * 17f;
                    Line(painter, 7.5f, color, middle - spoke, middle + spoke);
                }
            }
        }

        private abstract class FlameDrawing : Drawing
        {
            protected FlameDrawing(float size) : base(size) { }

            protected void Flame(Painter2D p, float drop, Color color)
            {
                p.fillColor = color;
                p.BeginPath();
                p.MoveTo(At(24f, 2f + drop));
                Curve(26f, 10f, 41f, 15f, 41f, 30.5f);
                Curve(41f, 39.6f, 33.4f, 47f, 24f, 47f);
                Curve(14.6f, 47f, 7f, 39.6f, 7f, 30.5f);
                Curve(7f, 23f, 11.5f, 20f, 13.5f, 14f);
                Curve(16f, 16f, 17f, 18f, 17.5f, 20.5f);
                Curve(21f, 16f, 24f, 9f, 24f, 2f);
                p.ClosePath();
                p.Fill();

                void Curve(float ax, float ay, float bx, float by, float x, float y) =>
                    p.BezierCurveTo(At(ax, ay + drop), At(bx, by + drop), At(x, y + drop));
            }

            protected void InnerFlame(Painter2D p, Color color)
            {
                p.fillColor = color;
                p.BeginPath();
                p.MoveTo(At(24.5f, 14f));
                p.BezierCurveTo(At(26f, 19f), At(35f, 22f), At(35f, 32f));
                p.BezierCurveTo(At(35f, 38.6f), At(30.1f, 44f), At(24f, 44f));
                p.BezierCurveTo(At(17.9f, 44f), At(13f, 38.6f), At(13f, 32f));
                p.BezierCurveTo(At(13f, 27f), At(16f, 25f), At(17.5f, 22.5f));
                p.BezierCurveTo(At(19f, 24f), At(19.5f, 25f), At(20f, 26.5f));
                p.BezierCurveTo(At(22.5f, 23.5f), At(24.5f, 19f), At(24.5f, 14f));
                p.ClosePath();
                p.Fill();
            }
        }

        /// <summary>A lit flame without the robot, small enough for a leaderboard row.</summary>
        private sealed class SmallFlame : FlameDrawing
        {
            public SmallFlame(float size) : base(size) => Part(this, draw: p =>
            {
                Flame(p, 0f, new Color32(0xf0, 0x62, 0x2d, 255));
                InnerFlame(p, new Color32(0xff, 0xc0, 0x4a, 255));
            });
        }

        /// <summary>The streak's flame with a robot in it: asleep until today is solved, blue the day after a freeze.</summary>
        private sealed class StreakFlame : FlameDrawing
        {
            private static readonly Color[] Outer = { new Color32(0x5b, 0x4a, 0x3a, 255), new Color32(0xf0, 0x62, 0x2d, 255), new Color32(0x4f, 0x9f, 0xe0, 255) },
                Inner = { new Color32(0x75, 0x61, 0x4c, 255), new Color32(0xff, 0xc0, 0x4a, 255), new Color32(0xbf, 0xe6, 0xff, 255) };
            private static readonly Color Asleep = new Color32(0xa0, 0x8a, 0x6c, 255);
            private static readonly float[] Tall = { 0f, 0.5f, 0.25f, 1.16f, 0.42f, 0.95f, 0.56f, 1.03f, 0.7f, 1f },
                Wide = { 0f, 0.7f, 0.25f, 1.04f, 0.42f, 1f }, Hop = { 0.12f, 0f, 0.32f, -5f, 0.5f, 0f },
                Sway = { 0f, 0f, 0.14f, -6f, 0.3f, 5f, 0.43f, -2f, 0.55f, 0f }, Lick = { 0f, 1f, 0.14f, 1.12f, 0.3f, 0.95f, 0.43f, 1.04f, 0.55f, 1f },
                Wink = { 0.2f, 1f, 0.28f, 0.1f, 0.38f, 1f };
            private const float FlickerLength = 0.62f;

            private readonly GameTheme _theme;
            private readonly VisualElement _outer, _inner, _robot, _lids;
            private readonly List<VisualElement> _eyes;
            private FlameState? _wanted;
            private FlameState _state;

            public StreakFlame(GameTheme theme, float size) : base(size)
            {
                _theme = theme;
                AddToClassList("streak-flame");
                _outer = Part(this, draw: p =>
                {
                    Flame(p, 1.3f, Color.Lerp(Outer[(int)_state], Color.black, 0.3f));
                    Flame(p, 0f, Outer[(int)_state]);
                });
                _inner = Part(this, draw: p => InnerFlame(p, Inner[(int)_state]));
                _outer.style.transformOrigin = _inner.style.transformOrigin = new TransformOrigin(24f * K, 46f * K);
                _robot = Robot(this, 24f, 35f, 8.3f, Asleep);
                _eyes = _robot.Query(className: "pawn-eye").ToList();
                _lids = Part(this, draw: p =>
                {
                    p.fillColor = Color.Lerp(Asleep, Color.black, 0.2f);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        p.BeginPath();
                        p.Arc(At(24f + side * 2.13f, 34.6f), 2.3f * K, 180f, 360f);
                        p.ClosePath();
                        p.Fill();
                    }
                });
            }

            /// <summary>Lighting up plays the flare, <paramref name="delayMs"/> from now; a flame first seen lit only flickers.</summary>
            public void Show(FlameState state, bool still, long delayMs = 0)
            {
                if (_wanted == state)
                    return;
                bool first = _wanted == null, flares = !first && state == FlameState.Lit && !still;
                _wanted = state;
                if (flares)
                    schedule.Execute(() =>
                    {
                        if (_wanted != state)
                            return;
                        Set(state);
                        Play(Flare, 0.8f);
                    }).ExecuteLater(delayMs);
                else
                {
                    Set(state);
                    if (first && !still)
                        Flicker();
                }
            }

            /// <summary>A lit flame sways once, as its screen opens.</summary>
            public void Flicker() => schedule.Execute(() =>
            {
                if (_wanted == FlameState.Lit && _state == FlameState.Lit && !Playing)
                    Play(Swaying, FlickerLength);
            }).ExecuteLater(250);

            private void Swaying(float t)
            {
                Size(_outer, 1f, Key(t, Lick));
                Size(_inner, 1f, Key(t - 0.06f, Lick));
                _outer.style.rotate = new Rotate(Angle.Degrees(Key(t, Sway)));
                _inner.style.rotate = new Rotate(Angle.Degrees(Key(t - 0.06f, Sway)));
                foreach (VisualElement eye in _eyes)
                    Size(eye, 1f, Key(t, Wink));
            }

            private void Set(FlameState state)
            {
                Stop();
                Swaying(FlickerLength);
                Flare(0.8f);
                _state = state;
                PaintPawn(_robot, state == FlameState.Waiting ? Asleep : _theme.RobotColor(state == FlameState.Lit ? RobotColor.Yellow : RobotColor.Blue));
                Display(_lids, state == FlameState.Waiting);
                _outer.MarkDirtyRepaint();
                _inner.MarkDirtyRepaint();
            }

            private void Flare(float t)
            {
                Size(_outer, Key(t, Wide), Key(t, Tall));
                Size(_inner, Key(t - 0.06f, Wide), Key(t - 0.06f, Tall));
                Move(_robot, 0f, Key(t, Hop));
            }
        }

        private readonly List<(Button Tab, NavIcon Icon)> _navIcons = new List<(Button, NavIcon)>();
        private StreakFlame _homeFlame, _dailyFlame;

        private void BindIcons()
        {
            AddIcon(_navHome, NavIconKind.Home);
            AddIcon(_navDaily, NavIconKind.Daily);
            AddIcon(_navMini, NavIconKind.Mini);
            AddIcon(_navPuzzles, NavIconKind.Puzzles);
            AddIcon(_navPlay, NavIconKind.Friends);
            AddIcon(_navPractice, NavIconKind.Practice);
            AddIcon(_navSettings, NavIconKind.Settings);

            _homeFlame = new StreakFlame(Theme, 26f);
            _homeDailyStreak.parent.Insert(0, _homeFlame);
            _dailyFlame = FlameBeside(_dailyStreak);

            void AddIcon(Button tab, NavIconKind kind)
            {
                var icon = new NavIcon(kind, Theme);
                tab.Add(icon);
                _navIcons.Add((tab, icon));
            }
        }

        private StreakFlame FlameBeside(Label number)
        {
            var flame = new StreakFlame(Theme, 26f);
            var row = new VisualElement();
            row.AddToClassList("streak-row");
            VisualElement tile = number.parent;
            tile.Insert(tile.IndexOf(number), row);
            row.Add(flame);
            row.Add(number);
            return flame;
        }

        private void ShowIcons()
        {
            foreach ((Button tab, NavIcon icon) in _navIcons)
                icon.Show(tab.ClassListContains("is-active"), _still);
        }
    }
}

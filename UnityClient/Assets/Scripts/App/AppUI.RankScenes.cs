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
    // What happens on the board at a new rank or division: a scene for each rank, and a short one in the same style for its
    // divisions. Places are in tiles from the board's top left, times are by the scene's own clock (RankFanfare.Tune.Drawn).
    public partial class AppUI
    {
        private static float Part(float t, float from, float to) => Mathf.Clamp01((t - from) / (to - from));
        private static float Ease(float v) => v * v * (3f - 2f * v);
        private static float PopIn(float p) => 0.55f + 0.45f * Settle(p / 0.38f);
        private static float Far(int x, int y, float a, float b) => Mathf.Sqrt((x + 0.5f - a) * (x + 0.5f - a) + (y + 0.5f - b) * (y + 0.5f - b));

        /// <summary>How the badge stands at a moment.</summary>
        private sealed class BadgePose
        {
            public float X, Y, Turn, Squash, Wide = 1f, Tall = 1f, Size = 1f, Alpha = 1f;
            public bool Happy, Blink;
            /// <summary>As <see cref="RankBadge.Crown"/>.</summary>
            public float? Crown = 0f;
            /// <summary>Stars that aren't on it (any more), a bit each.</summary>
            public int Gone;
        }

        /// <summary>Draws in tiles.</summary>
        private sealed class Pen
        {
            // A badge unit (40 across) in tiles.
            public const float Unit = 0.165f;
            private static readonly Color Ink = new Color32(0x2b, 0x1a, 0x0e, 255);
            private readonly (float Angle, float Speed, float Size, float Life)[] _sparks = new (float, float, float, float)[46];
            private Painter2D _painter;
            private float _tile;

            public Pen()
            {
                var random = new System.Random(7);
                for (int i = 0; i < _sparks.Length; i++)
                    _sparks[i] = ((float)random.NextDouble() * 2f * Mathf.PI, 1.4f + (float)random.NextDouble() * 3.4f, 2.84f + (float)random.NextDouble() * 1.4f, 0.7f + (float)random.NextDouble() * 0.7f);
            }

            public void Begin(Painter2D painter, float tile) => (_painter, _tile) = (painter, tile);

            private static Color Faded(Color color, float alpha)
            {
                color.a *= Mathf.Clamp01(alpha);
                return color;
            }

            public void Disc(float x, float y, float radius, Color color, float alpha = 1f)
            {
                if (alpha <= 0f || radius <= 0f)
                    return;
                _painter.fillColor = Faded(color, alpha);
                _painter.BeginPath();
                _painter.Arc(new Vector2(x, y) * _tile, radius * _tile, 0f, 360f);
                _painter.ClosePath();
                _painter.Fill();
            }

            public void Ring(float x, float y, float radius, float width, Color color, float alpha = 1f)
            {
                if (alpha <= 0f || radius <= 0f)
                    return;
                _painter.strokeColor = Faded(color, alpha);
                _painter.lineWidth = width * _tile;
                _painter.BeginPath();
                _painter.Arc(new Vector2(x, y) * _tile, radius * _tile, 0f, 360f);
                _painter.ClosePath();
                _painter.Stroke();
            }

            public void Shape(Color color, float alpha, params Vector2[] points)
            {
                if (alpha <= 0f)
                    return;
                _painter.fillColor = Faded(color, alpha);
                _painter.BeginPath();
                for (int i = 0; i < points.Length; i++)
                {
                    if (i == 0) _painter.MoveTo(points[i] * _tile);
                    else _painter.LineTo(points[i] * _tile);
                }
                _painter.ClosePath();
                _painter.Fill();
            }

            public void Star(float x, float y, float radius, float turn, Color color, float alpha, bool rim = false)
            {
                if (alpha <= 0f || radius <= 0f)
                    return;
                _painter.BeginPath();
                for (int i = 0; i < 10; i++)
                {
                    float reach = i % 2 == 0 ? radius : radius * 0.47f, angle = -Mathf.PI / 2f + i * Mathf.PI / 5f + turn;
                    Vector2 point = new Vector2(x + reach * Mathf.Cos(angle), y + reach * Mathf.Sin(angle)) * _tile;
                    if (i == 0) _painter.MoveTo(point);
                    else _painter.LineTo(point);
                }
                _painter.ClosePath();
                if (rim)
                {
                    _painter.lineJoin = LineJoin.Round;
                    _painter.strokeColor = Faded(Ink, alpha);
                    _painter.lineWidth = 2f * Unit * _tile;
                    _painter.Stroke();
                }
                _painter.fillColor = Faded(color, alpha);
                _painter.Fill();
            }

            /// <summary>One of the badge's stars, off the badge.</summary>
            public void BadgeStar(float x, float y, float size, float turn, float alpha = 1f) => Star(x, y, 4.8f * size * Unit, turn, RankBadge.Gold, alpha, rim: true);

            public void Sparks(float p, Color color, float reach, float x, float y)
            {
                if (p < 0f || p > 1.4f)
                    return;
                for (int i = 0; i < _sparks.Length; i++)
                {
                    float q = p / _sparks[i].Life;
                    if (q >= 1f)
                        continue;
                    float far = 8f + EaseOut(q) * _sparks[i].Speed * reach;
                    Color own = i % 4 == 0 ? color : i % 4 == 1 ? Color.Lerp(color, Color.white, 0.45f) : i % 4 == 2 ? RankBadge.Gold : Color.white;
                    Star(x + Mathf.Cos(_sparks[i].Angle) * far * Unit, y + (Mathf.Sin(_sparks[i].Angle) * far + q * q * reach * 0.5f) * Unit,
                        _sparks[i].Size * Unit, q * 4f, own, 1f - q * q);
                }
            }

            /// <summary>A flash and sparks, where the badge is.</summary>
            public void Burst(float p, Color color, float reach)
            {
                if (p > 0f && p < 0.25f)
                    Disc(RankScene.MiddleX, RankScene.MiddleY, 28f * Unit, Color.white, 0.9f * (1f - p / 0.25f));
                Sparks(p, color, reach, RankScene.MiddleX, RankScene.MiddleY);
            }
        }

        /// <summary>One animation. Prepare, Tiles and Pose come first each frame, then the drawing behind and in front of the badge.</summary>
        private abstract class RankScene
        {
            public const float MiddleX = 8f, MiddleY = 7f;
            protected static readonly Color Light = new Color32(0x8d, 0xb9, 0xff, 255), Splash = new Color32(0xcf, 0xe3, 0xff, 255), SilverTile = new Color32(0xdf, 0xe5, 0xec, 255);

            public RankFanfare.Tune Tune;
            /// <summary>The rank, and the division's stars (0 for a new rank).</summary>
            public int To, Stars;
            public GameTheme Theme;

            protected float Pop => Tune.Drawn(Tune.Pop);
            protected float Finish => Tune.Drawn(Tune.Finish);
            protected float Leaves => Tune.Drawn(Tune.Leaves);
            protected Color Red => Theme.RobotColor(RobotColor.Red);
            protected Color Blue => Theme.RobotColor(RobotColor.Blue);
            protected Color Green => Theme.RobotColor(RobotColor.Green);
            protected Color Yellow => Theme.RobotColor(RobotColor.Yellow);
            protected Color Own => RankBadge.RobotColorOf(Theme, To);
            protected Color Purple => RankBadge.RobotColorOf(Theme, 3);

            /// <summary>The robots that play a part: the board's own step aside for them.</summary>
            public virtual RobotColor[] Cast => Array.Empty<RobotColor>();
            protected virtual float Darkness => 0.58f;
            // Dark for the old badge, then light enough to see the tiles.
            public virtual float Dim(float t) => Darkness * (1f - 0.72f * Part(t, Pop, Pop + 0.25f));
            public virtual float Shake(float t) => 0f;
            public virtual void Prepare(float t) { }
            public abstract void Tiles(RankStage stage, int x, int y, float t);
            public abstract void Pose(RankStage stage, float t);
            public virtual void Behind(Pen pen, float t) { }
            public virtual void Front(Pen pen, float t) { }

            protected static Vector2 StarAt(int star, int of) => new Vector2(MiddleX + (star - (of - 1) / 2f) * 10.5f * Pen.Unit, MiddleY + 12.5f * Pen.Unit);
            protected static float Kick(float p, float size, float speed) => p > 0f ? size * Mathf.Exp(-p * 7f) * Mathf.Cos(p * speed) : 0f;
            protected static float Shaken(float t, IEnumerable<float> hits, float size, float seconds)
            {
                float shake = 0f;
                foreach (float hit in hits)
                    if (t > hit && t < hit + seconds)
                        shake += size * Mathf.Sin((t - hit) * 55f) * (1f - (t - hit) / seconds);
                return shake;
            }
            protected static float Pressed(float t, float hit, float seconds) => t > hit && t < hit + seconds ? 1f - (t - hit) / seconds : 0f;

            /// <summary>The crown on its way down, and the little bounce when it's there.</summary>
            protected static float CrownBounce(float hit, float height) => hit < 0.36f ? -height * Mathf.Sin(hit / 0.36f * Mathf.PI) : 0f;
            protected static float CrownSquash(float hit) => hit > 0f ? Mathf.Max(0f, 1f - hit / 0.35f) * Mathf.Cos(hit * 18f) : 0f;

            // Every star of the division lights up in turn, the last one with the chord.
            protected void LightStars(Pen pen, float t)
            {
                for (int i = 0; i < Stars; i++)
                {
                    float q = (t - RankFanfare.Lights(Tune, i)) / 0.4f;
                    if (q <= 0f || q >= 1f)
                        continue;
                    Vector2 at = StarAt(i, Stars);
                    bool last = i == Stars - 1;
                    pen.Ring(at.x, at.y, 0.5f + EaseOut(q) * (last ? 2.2f : 1.2f), 0.22f * (1f - q) + 0.03f, new Color32(0xff, 0xe0, 0x8a, 255), 0.8f * (1f - q));
                    pen.BadgeStar(at.x, at.y, 1f + (last ? 0.95f : 0.6f) * Mathf.Sin(q * Mathf.PI), q * 0.4f * Mathf.PI);
                }
            }

            public static RankScene For(GameTheme theme, int level, int stars)
            {
                RankScene scene = stars == 0
                    ? level switch { 1 => new ApprenticeRank(), 2 => new SkilledRank(), 3 => new ExpertRank(), 4 => new MasterRank(), _ => (RankScene)new GrandmasterRank() }
                    : level switch { 1 => new ApprenticeStar(), 2 => new SkilledStar(), 3 => new ExpertStar(), _ => (RankScene)new MasterStar() };
                (scene.Theme, scene.To, scene.Stars) = (theme, level, stars);
                scene.Tune = stars == 0 ? RankFanfare.Rank(level) : RankFanfare.Division(level, stars);
                return scene;
            }
        }

        // ---- New ranks ----

        /// <summary>The green robot knocks the old stars off, then jumps into the badge itself.</summary>
        private sealed class ApprenticeRank : RankScene
        {
            // Where it comes from, and the star that goes.
            private static readonly (int X, int Y, int Star)[] From = { (-1, 0, 0), (1, 0, 2), (0, -1, 1) };
            private static readonly float[] Flies = { -2.6f, 2.6f, -0.8f };
            private static float Hit(int i) => RankFanfare.Knocks[i];
            public override RobotColor[] Cast => new[] { RobotColor.Green };

            public override void Tiles(RankStage stage, int x, int y, float t)
            {
                for (int i = 0; i < From.Length; i++)
                {
                    bool down = From[i].Y != 0;
                    if (down ? (x == 7 || x == 8) && y < 4 : (y == 6 || y == 7) && (From[i].X < 0 ? x < 5 : x > 10))
                        stage.Tile(Green, (t - (Hit(i) - 0.3f) - (down ? y : From[i].X < 0 ? x : 15 - x) * 0.055f) / 0.6f, 0.9f);
                }
                stage.Tile(Green, (t - Pop - x * 0.05f) / 0.6f, 0.9f);
                if ((x + y) % 2 != 0)
                    stage.Tile(Green, (t - Finish) / 0.8f, 0.9f);
                else
                    stage.Tile(new Color32(0x9e, 0xde, 0x8a, 255), (t - Finish - 0.14f) / 0.8f, 0.9f);
            }

            public override void Pose(RankStage stage, float t)
            {
                float p = t - Pop;
                var pose = new BadgePose();
                for (int i = 0; i < From.Length; i++)
                {
                    float q = (t - Hit(i)) / 0.35f;
                    if (q > 0f && q < 1f)
                    {
                        float give = Mathf.Sin(q * Mathf.PI) * (1f - q);
                        pose.X -= From[i].X * give * 1.5f;
                        pose.Y -= From[i].Y * give * 1.5f;
                        pose.Turn += (From[i].X == 0 ? 0.6f : From[i].X) * -0.16f * Mathf.Sin(q * 9f) * (1f - q);
                    }
                    pose.Blink |= t > Hit(i) && t < Hit(i) + 0.22f;
                    if (t >= Hit(i))
                        pose.Gone |= 1 << From[i].Star;
                }
                if (p < 0f)
                {
                    pose.Size = 1f - 0.12f * Part(t, Pop - 0.2f, Pop);
                    stage.Badge(0, 3, pose);
                }
                else
                {
                    float wobble = 0.12f * Mathf.Exp(-p * 5f) * Mathf.Cos(p * 16f);
                    stage.Badge(1, 1, new BadgePose { Happy = true, Size = PopIn(p), Wide = 1f + wobble, Tall = 1f - wobble });
                }

                for (int i = 0; i < From.Length; i++)
                {
                    float hit = Hit(i), from = hit - 0.3f, to = hit + (i < 2 ? 0.3f : 0.25f), near = From[i].Y != 0 ? 4.1f : 3.85f;
                    if (t < from || t > to)
                        continue;
                    float far = t < hit ? 9.5f + (near - 9.5f) * Mathf.Pow(Part(t, from, hit), 1.6f) : near + (i < 2 ? 6f : 1f) * Mathf.Pow(Part(t, hit, to), 1.4f);
                    stage.Robot(MiddleX + From[i].X * far, MiddleY + From[i].Y * far, Green, 1.5f, blink: t > hit - 0.02f && t < hit + 0.16f);
                }
                if (t > 2.07f && p < 0f)
                {
                    float q = (t - 2.07f) / (Pop - 2.07f);
                    stage.Robot(MiddleX, MiddleY - 5.1f + 5f * q * q, Green, 1.5f + 0.9f * Mathf.Sin(q * Mathf.PI * 0.8f), 1.7f * Mathf.Sin(q * Mathf.PI), happy: true);
                }
            }

            public override void Front(Pen pen, float t)
            {
                for (int i = 0; i < From.Length; i++)
                {
                    float q = (t - Hit(i)) / 0.75f;
                    if (q <= 0f || q >= 1f)
                        continue;
                    Vector2 at = StarAt(From[i].Star, 3);
                    pen.BadgeStar(at.x + Flies[i] * q * 1.8f, at.y - 4.5f * q + 9f * q * q, 1.1f, q * 9f, 1f - q * q * q);
                }
                pen.Burst(t - Pop, Green, 9f);
            }
        }

        /// <summary>The stars fall like drops; the badge sinks into the board and comes back up blue.</summary>
        private sealed class SkilledRank : RankScene
        {
            private static readonly Vector2[] Lands = { new Vector2(3f, 11f), new Vector2(13f, 10f), new Vector2(8f, 7f) };
            protected override float Darkness => 0.66f;

            public override void Tiles(RankStage stage, int x, int y, float t)
            {
                for (int i = 0; i < Lands.Length; i++)
                {
                    float d = Far(x, y, Lands[i].x, Lands[i].y), fades = 1f - d / (i < 2 ? 11f : 14f);
                    stage.Tile(Blue, (t - RankFanfare.Drops[i] - d * 0.11f) / 0.42f, 0.85f * fades);
                    stage.Tile(Light, (t - RankFanfare.Drops[i] - 0.36f - d * 0.11f) / 0.42f, 0.5f * fades);
                }
                float far = Far(x, y, MiddleX, MiddleY);
                for (int wave = 0; wave < 3; wave++)
                    stage.Tile(wave == 1 ? Light : Blue, (t - Pop - wave * 0.45f - far * 0.1f) / 0.5f, 0.85f);
                stage.Tile(Mathf.RoundToInt(far) % 2 != 0 ? Blue : Light, (t - Finish - far * 0.03f) / 1.1f, 0.9f);
            }

            public override void Pose(RankStage stage, float t)
            {
                float p = t - Pop, sink = Ease(Part(t, 2.1f, 2.8f)), bob = Mathf.Sin(t * 3f) * 0.12f;
                if (p >= 0f)
                {
                    float q = EaseOut(p / 0.9f);
                    stage.Badge(2, 1, new BadgePose { Happy = true, Y = (1f - q) * 3.2f + bob, Size = 0.5f + 0.5f * q, Alpha = Mathf.Clamp01(p / 0.3f) });
                    return;
                }
                var pose = new BadgePose { Y = bob + sink * 0.9f, Size = 1f - 0.75f * sink, Alpha = 1f - sink * sink, Blink = sink > 0f };
                for (int i = 0; i < Lands.Length; i++)
                    if (t >= RankFanfare.Drops[i] - 0.6f)
                        pose.Gone |= 1 << i;
                stage.Badge(1, 3, pose);
            }

            public override void Front(Pen pen, float t)
            {
                for (int i = 0; i < Lands.Length; i++)
                {
                    float q = (t - RankFanfare.Drops[i] + 0.6f) / 0.6f, s = (t - RankFanfare.Drops[i]) / 0.5f;
                    if (q > 0f && q < 1f)
                    {
                        Vector2 at = StarAt(i, 3);
                        pen.BadgeStar(at.x + (Lands[i].x - at.x) * q, at.y + (Lands[i].y - at.y) * q - 5f * Mathf.Sin(q * Mathf.PI) * (1f - q * 0.4f), 1.2f - 0.5f * q, q * 4f);
                    }
                    for (int j = 0; s > 0f && s < 1f && j < 7; j++)
                    {
                        float angle = j * 0.9f + i;
                        pen.Disc(Lands[i].x + Mathf.Cos(angle) * EaseOut(s) * 1.5f, Lands[i].y + Mathf.Sin(angle) * EaseOut(s) * 0.9f - Mathf.Sin(s * Mathf.PI) * 1.3f, 0.13f, Splash, 1f - s);
                    }
                }
                for (int j = 0; t > Pop && j < 16; j++)
                {
                    float q = (t - Pop - j * 0.05f) / 1.3f;
                    if (q > 0f && q < 1f)
                        pen.Disc(8f + Mathf.Sin(j * 2.4f) * 4.6f, 11f - q * (6f + j % 4 * 1.6f), 0.12f + 0.1f * (j % 3), Splash, 0.8f * (1f - q));
                }
            }
        }

        /// <summary>Red and blue race round the badge and crash: mixed together, they make purple.</summary>
        private sealed class ExpertRank : RankScene
        {
            private const float Crash = 2.45f;
            private readonly Vector2[,] _trail = new Vector2[2, 9];
            public override RobotColor[] Cast => new[] { RobotColor.Red, RobotColor.Blue };

            private static Vector2 Racer(float t, int who)
            {
                float q = Part(t, 0.1f, Crash), rush = Part(t, 2.25f, Crash);
                float angle = who * Mathf.PI + 2.4f * q + 13.5f * Mathf.Pow(q, 2.6f), far = 6.6f - 1.6f * Ease(Part(t, 0.1f, 1.6f)) - 5f * rush * rush;
                return new Vector2(MiddleX + Mathf.Cos(angle) * far, MiddleY + Mathf.Sin(angle) * far * 0.86f);
            }

            public override void Prepare(float t)
            {
                for (int who = 0; who < 2; who++)
                    for (int j = 0; j < 9; j++)
                        _trail[who, j] = Racer(t - j * 0.035f, who);
            }

            public override void Tiles(RankStage stage, int x, int y, float t)
            {
                for (int who = 0; t < 2.6f && who < 2; who++)
                    for (int j = 0; j < 9 && t - j * 0.035f > 0.1f; j++)
                        if (Far(x, y, _trail[who, j].x, _trail[who, j].y) < 0.85f)
                        {
                            stage.Tile(who == 0 ? Red : Blue, 0.2f + j / 9f * 0.6f, 0.95f);
                            break;
                        }
                stage.Tile(Purple, (t - Pop - (Mathf.Abs(x - 7.5f) + Mathf.Abs(y - 6.5f)) * 0.055f) / 0.6f, 0.95f);
                stage.Tile(x < 8 ? Red : Blue, (t - (Finish - 0.55f) - (x < 8 ? x : 15 - x) * 0.07f) / 0.38f, 0.95f);
                stage.Tile(Purple, (t - Finish - Mathf.Abs(x - 7.5f) * 0.04f) / 1f, 0.95f);
            }

            public override void Pose(RankStage stage, float t)
            {
                float p = t - Pop, f = t - Finish;
                if (p < 0f)
                {
                    float q = Part(t, 0.2f, Crash);
                    stage.Badge(2, 3, new BadgePose { Turn = Mathf.Sin(t * (18f + q * 34f)) * 0.1f * q, Size = 1f - 0.15f * q, X = Mathf.Sin(t * 61f) * 0.1f * q });
                    for (int who = 0; who < 2; who++)
                        stage.Robot(_trail[who, 0].x, _trail[who, 0].y, who == 0 ? Red : Blue, 1.45f, alpha: Mathf.Clamp01((t + 0.2f) / 0.3f));
                    return;
                }
                stage.Badge(3, 1, new BadgePose
                {
                    Happy = true, Size = PopIn(p) + (f > 0f ? 0.16f * Mathf.Exp(-f * 6f) : 0f), Turn = p < 0.5f ? (1f - EaseOut(p / 0.5f)) * -2f * Mathf.PI : 0f,
                });
            }

            public override void Front(Pen pen, float t)
            {
                float p = t - Pop;
                for (int i = 0; i < 2; i++)
                {
                    float q = (p - i * 0.07f) / 0.6f;
                    if (q > 0f && q < 1f)
                        pen.Ring(MiddleX, MiddleY, 1.5f + EaseOut(q) * (i == 0 ? 7f : 5f), 0.5f * (1f - q) + 0.05f, i == 0 ? Red : Blue, 1f - q);
                }
                pen.Burst(p, Red, 12f);
                pen.Sparks(p - 0.05f, Blue, 9f, MiddleX, MiddleY);
            }
        }

        // The four corners the robots stamp on.
        private static readonly (float X, float Y, RobotColor Robot)[] Corners =
            { (2.6f, 2.6f, RobotColor.Yellow), (13.4f, 2.6f, RobotColor.Blue), (13.4f, 11.4f, RobotColor.Green), (2.6f, 11.4f, RobotColor.Red) };

        /// <summary>Four heavy stamps, then the crown comes down slowly and lands.</summary>
        private sealed class MasterRank : RankScene
        {
            protected override float Darkness => 0.72f;
            public override RobotColor[] Cast => new[] { RobotColor.Red, RobotColor.Blue, RobotColor.Green, RobotColor.Yellow };
            public override float Shake(float t) => Shaken(t, RankFanfare.Stamps, 0.16f, 0.3f) + Shaken(t, RankFanfare.StampsTogether, 0.16f, 0.3f) + Shaken(t, new[] { Finish }, 0.3f, 0.3f);

            public override void Tiles(RankStage stage, int x, int y, float t)
            {
                for (int i = 0; i < Corners.Length; i++)
                {
                    Color color = Theme.RobotColor(Corners[i].Robot);
                    float d = Mathf.Max(Mathf.Abs(x + 0.5f - Corners[i].X), Mathf.Abs(y + 0.5f - Corners[i].Y));
                    stage.Tile(color, (t - RankFanfare.Stamps[i] - d * 0.05f) / 0.5f, 0.95f * Mathf.Clamp01(1.3f - d / 4.2f));
                    if (x < 8 == Corners[i].X < 8f && y < 7 == Corners[i].Y < 7f)
                        foreach (float hit in RankFanfare.StampsTogether)
                            stage.Tile(color, (t - hit) / 0.36f, 0.6f);
                }
                float dx = Mathf.Abs(x - 7.5f), dy = Mathf.Abs(y - 6.5f), square = Mathf.Max(dx, dy);
                stage.Tile(Red, (t - Pop - square * 0.06f) / 0.6f, 0.95f);
                stage.Tile(Mathf.Abs(dx - dy) < 1.6f ? SilverTile : Red, (t - Finish - square * 0.05f) / 1.15f, 0.95f);
            }

            public override void Behind(Pen pen, float t)
            {
                if (t - Pop > 0.2f)
                    pen.Shape(new Color32(0xff, 0xf3, 0xd0, 255), 0.26f * Part(t, Pop + 0.2f, Pop + 0.6f) * (1f - Part(t, Finish + 0.5f, Leaves)),
                        new Vector2(6.6f, -0.4f), new Vector2(9.4f, -0.4f), new Vector2(11.6f, 10f), new Vector2(4.4f, 10f));
            }

            public override void Pose(RankStage stage, float t)
            {
                float p = t - Pop, f = t - Finish, flip = Part(t, Pop - 0.18f, Pop + 0.18f), kick = 0f;
                foreach (float hit in RankFanfare.Stamps)
                    kick += Pressed(t, hit, 0.2f);
                foreach (float hit in RankFanfare.StampsTogether)
                    kick += Pressed(t, hit, 0.2f);
                float drop = Part(t, Pop + 0.35f, Finish), last = (drop - 0.86f) / 0.14f;
                float crown = -46f * (1f - (drop < 0.86f ? drop * 0.9f : 0.774f + 0.226f * last * last));
                stage.Badge(p < 0f ? 3 : 4, p < 0f ? 3 : 1, new BadgePose
                {
                    Wide = Mathf.Max(0.05f, Mathf.Abs(1f - 2f * flip)), Size = 1f + 0.06f * kick + (f > 0f ? 0.14f * Mathf.Exp(-f * 6f) : 0f),
                    Happy = f >= 0f, Blink = p >= 0f && f < 0f, Crown = p < 0f ? 0f : p < 0.3f ? (float?)null : f < 0f ? crown : CrownBounce(f, 4f), Squash = CrownSquash(f),
                });

                float away = Part(t, Leaves, Leaves + 0.4f);
                for (int i = 0; i < Corners.Length; i++)
                {
                    float q = (t - RankFanfare.Stamps[i] + 0.25f) / 0.25f;
                    if (q <= 0f)
                        continue;
                    float up = q < 1f ? 7f * (1f - q * q) : 0f, pressed = Pressed(t, RankFanfare.Stamps[i], 0.18f);
                    foreach (float hit in new[] { RankFanfare.StampsTogether[0], RankFanfare.StampsTogether[1], Finish + 0.5f })
                        if (t > hit - 0.24f && t < hit)
                            up = 1.3f * Mathf.Sin((t - hit + 0.24f) / 0.24f * Mathf.PI);
                    foreach (float hit in RankFanfare.StampsTogether)
                        pressed = Mathf.Max(pressed, Pressed(t, hit, 0.18f));
                    stage.Robot(Corners[i].X, Corners[i].Y, Theme.RobotColor(Corners[i].Robot), 1.75f, up, f > 0.1f, alpha: 1f - away, wide: 1f + 0.25f * pressed, tall: 1f - 0.25f * pressed);
                }
            }

            public override void Front(Pen pen, float t)
            {
                pen.Burst(t - Pop, Red, 8f);
                pen.Sparks(t - Finish, SilverTile, 14f, MiddleX, MiddleY - 2f);
            }
        }

        /// <summary>Back through every rank, lights out, then gold and fireworks.</summary>
        private sealed class GrandmasterRank : RankScene
        {
            private static readonly float[] Steps = { 0.4f, 0.86f, 1.3f, 1.72f, 2.1f };
            private static readonly Vector2[] Works = { new Vector2(3.4f, 3.6f), new Vector2(12.8f, 4.2f), new Vector2(3.8f, 11.6f), new Vector2(12.4f, 11f) };
            private static readonly Color Pale = new Color32(0xff, 0xd9, 0x68, 255);
            private Color WorkColor(int i) => i == 0 ? Green : i == 1 ? Blue : i == 2 ? Purple : Red;

            public override float Dim(float t) => 0.58f + 0.4f * Part(t, 2.45f, 2.7f) - (t > Pop ? 0.78f * Part(t, Pop, Pop + 0.15f) : 0f);

            public override void Tiles(RankStage stage, int x, int y, float t)
            {
                float far = Far(x, y, MiddleX, MiddleY), p = t - Pop;
                for (int i = 0; i < Steps.Length; i++)
                    stage.Tile(RankBadge.RobotColorOf(Theme, i), (t - Steps[i] - far * 0.035f) / 0.42f, 0.95f);
                stage.Tile(Yellow, (p - far * 0.06f) / 0.6f, 1f);
                if (p > 0.5f)
                {
                    float around = Mathf.Repeat(Mathf.Atan2(y - 6.5f, x - 7.5f) / (2f * Mathf.PI) + 1f, 1f);
                    stage.Tile(RankBadge.RobotColorOf(Theme, 1 + (int)(Mathf.Repeat(around * 4f + far * 0.16f, 1f) * 5f) % 5), (p - 0.55f - Mathf.Repeat(around + far * 0.05f, 1f) * 0.55f) / 0.5f, 0.9f);
                }
                for (int i = 0; i < Works.Length; i++)
                {
                    float d = Far(x, y, Works[i].x, Works[i].y);
                    stage.Tile(WorkColor(i), (t - RankFanfare.Fireworks[i] - d * 0.07f) / 0.5f, 0.95f * Mathf.Clamp01(1.25f - d / 5.5f));
                }
                stage.Tile((x + y) % 2 != 0 ? Yellow : Pale, (t - Finish - far * 0.035f) / 1.5f, 1f);
            }

            public override void Behind(Pen pen, float t)
            {
                float p = t - Pop, q = EaseOut(p / 0.6f), away = Part(t, Leaves, Leaves + 0.5f);
                if (p <= 0f)
                    return;
                Color ray = Color.Lerp(Yellow, Color.white, 0.35f);
                for (int i = 0; i < 12; i++)
                {
                    float angle = p * 0.22f + i * Mathf.PI / 6f;
                    var along = new Vector2(Mathf.Sin(angle), -Mathf.Cos(angle)) * 7.4f * q;
                    var across = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * 0.85f * q;
                    var middle = new Vector2(MiddleX, MiddleY);
                    pen.Shape(ray, 0.3f * q * (1f - away), middle, middle + along - across, middle + along + across);
                }
            }

            public override void Pose(RankStage stage, float t)
            {
                float p = t - Pop, f = t - Finish;
                if (p < 0f)
                {
                    // From the very first rank, which is there from the start: it only hops.
                    int level = 0, stars = 1;
                    float at = -9f;
                    for (int i = 0; i < Steps.Length; i++)
                        if (t >= Steps[i])
                            (level, stars, at) = (i, i == 4 ? 3 : 1, Steps[i]);
                    float q = t - at, hush = Part(t, 2.5f, 3.05f);
                    stage.Badge(level, stars, new BadgePose
                    {
                        Size = (q < 0.3f ? 1f + 0.2f * (1f - q / 0.3f) : 1f) * (1f - 0.35f * Ease(hush)), Wide = q < 0.16f && level > 0 ? 0.15f + 0.85f * q / 0.16f : 1f,
                        Blink = hush > 0f, Alpha = 1f - 0.55f * hush, Happy = at > 0f,
                    });
                    return;
                }
                float falling = p - (RankFanfare.CrownLands - 0.4f), fall = Mathf.Clamp01(falling / 0.4f), hit = falling - 0.4f;
                stage.Badge(5, 0, new BadgePose
                {
                    Happy = true, Size = PopIn(p) * (1f + 0.05f * Mathf.Sin(t * 4f)) + (f > 0f ? 0.22f * Mathf.Exp(-f * 5f) : 0f),
                    Crown = falling < 0f ? (float?)null : fall < 1f ? -46f * (1f - fall * fall) : CrownBounce(hit, 5f), Squash = CrownSquash(hit),
                });
            }

            public override void Front(Pen pen, float t)
            {
                float f = t - Finish;
                pen.Burst(t - Pop, Yellow, 14f);
                pen.Sparks(t - Pop - RankFanfare.CrownLands, RankBadge.Gold, 15f, MiddleX, MiddleY - 2f);
                for (int i = 0; i < Works.Length; i++)
                {
                    float since = t - RankFanfare.Fireworks[i], q = (since + 0.35f) / 0.35f;
                    if (q > 0f && q < 1f)
                        pen.BadgeStar(Works[i].x, 16f - (16f - Works[i].y) * EaseOut(q), 0.6f, q * 5f, 0.9f);
                    pen.Sparks(since, WorkColor(i), 13f, Works[i].x, Works[i].y);
                }
                for (int j = 0; f > 0f && j < 44; j++)
                {
                    float q = (f - Mathf.Repeat(j * 0.618f, 1f) * 0.7f) / 1.6f;
                    if (q <= 0f || q >= 1f)
                        continue;
                    var at = new Vector2(Mathf.Repeat(j * 5.37f, 16.4f) - 0.2f + Mathf.Sin(q * 7f + j) * 0.4f, -0.6f + q * 17f);
                    float turn = q * 9f + j;
                    Vector2 along = new Vector2(Mathf.Cos(turn), Mathf.Sin(turn)) * 0.17f, across = new Vector2(-Mathf.Sin(turn), Mathf.Cos(turn)) * 0.1f;
                    pen.Shape(j % 6 == 4 ? Pale : j % 6 == 5 ? Purple : j % 6 == 0 ? Yellow : j % 6 == 1 ? Red : j % 6 == 2 ? Blue : Green,
                        (1f - q) * 3f, at - along - across, at + along - across, at + along + across, at - along + across);
                }
            }
        }

        // ---- New divisions ----

        /// <summary>The green robot slides in and bumps the new star into place.</summary>
        private sealed class ApprenticeStar : RankScene
        {
            private bool Down => Stars > 2;
            public override RobotColor[] Cast => new[] { RobotColor.Green };

            public override void Tiles(RankStage stage, int x, int y, float t)
            {
                if (Down ? (x == 7 || x == 8) && y < 4 : (y == 6 || y == 7) && x < 5)
                    stage.Tile(Green, (t - 0.4f - (Down ? y : x) * 0.055f) / 0.6f, 0.9f);
                float far = Far(x, y, MiddleX, MiddleY);
                if ((x + y) % 2 == Stars % 2)
                    stage.Tile(Green, (t - Finish - far * 0.02f) / 0.7f, 0.9f * Mathf.Clamp01(1.7f - far / (Stars > 2 ? 8f : 5.5f)));
            }

            // How far the robot is from the middle.
            private static float Slide(float t) => t < RankFanfare.Knock ? 9.5f - 5.4f * Mathf.Pow(Part(t, 0.35f, RankFanfare.Knock), 1.6f)
                : 4.1f + 6f * Mathf.Pow(Part(t, RankFanfare.Knock, 1.15f), 1.4f);

            public override void Pose(RankStage stage, float t)
            {
                const float hit = RankFanfare.Knock;
                float push = Kick(t - hit, 0.9f, 15f);
                stage.Badge(1, t < Pop ? Stars - 1 : Stars, new BadgePose
                {
                    X = Down ? 0f : push, Y = Down ? push : 0f, Turn = Down ? 0f : Kick(t - hit, 0.12f, 15f), Blink = t > hit && t < Pop, Happy = t >= Pop,
                });
                if (t > 0.25f && t < 1.15f)
                    stage.Robot(Down ? MiddleX : MiddleX - Slide(t), Down ? MiddleY - Slide(t) : MiddleY, Green, 1.5f, happy: t > hit);
            }

            public override void Front(Pen pen, float t)
            {
                const float hit = RankFanfare.Knock;
                if (t > 0.25f && t < hit)
                    pen.BadgeStar(Down ? MiddleX : MiddleX - Slide(t) + 1.15f, Down ? MiddleY - Slide(t) + 1.1f : MiddleY, 1.1f, t * 9f);
                else if (t >= hit && t < Pop)
                {
                    float q = (t - hit) / (Pop - hit), x = Down ? MiddleX : MiddleX - 3f, y = Down ? MiddleY - 3f : MiddleY;
                    Vector2 at = StarAt(Stars - 1, Stars);
                    pen.BadgeStar(x + (at.x - x) * q, y + (at.y - y) * q - (Down ? 0f : 2.6f) * Mathf.Sin(q * Mathf.PI), 1.1f + 0.5f * Mathf.Sin(q * Mathf.PI), q * 8f);
                }
                LightStars(pen, t);
            }
        }

        /// <summary>The new star falls in like a drop and rings spread from the badge.</summary>
        private sealed class SkilledStar : RankScene
        {
            protected override float Darkness => 0.62f;

            public override void Tiles(RankStage stage, int x, int y, float t)
            {
                float far = Far(x, y, MiddleX, MiddleY);
                for (int i = 0; i < Stars; i++)
                    stage.Tile(i % 2 != 0 ? Light : Blue, (t - Pop - i * 0.3f - far * 0.1f) / 0.45f, 0.9f * Mathf.Clamp01(1.6f - far / 9f));
                stage.Tile(Mathf.RoundToInt(far) % 2 != 0 ? Blue : Light, (t - Finish - 0.1f - far * 0.03f) / 0.9f, (Stars > 2 ? 0.85f : 0.5f) * Mathf.Clamp01(1.7f - far / 8f));
            }

            public override void Pose(RankStage stage, float t)
            {
                float p = t - Pop;
                stage.Badge(2, p < 0f ? Stars - 1 : Stars, new BadgePose
                {
                    Y = Mathf.Sin(t * 3f) * 0.1f + (p > 0f ? 0.55f * Mathf.Exp(-p * 4f) * Mathf.Sin(p * 11f) : 0f), Happy = p >= 0.12f, Blink = p > -0.12f && p < 0.12f,
                });
            }

            public override void Front(Pen pen, float t)
            {
                float p = t - Pop, q = (t - 0.3f) / (Pop - 0.3f), s = p / 0.55f;
                Vector2 at = StarAt(Stars - 1, Stars);
                if (q > 0f && q < 1f)
                    pen.BadgeStar(at.x, -1.4f + (at.y + 1.4f) * q * q, 1.3f, q * 5f);
                for (int j = 0; s > 0f && s < 1f && j < 9; j++)
                {
                    float angle = Mathf.PI * (1.05f + 0.9f * j / 8f);
                    pen.Disc(at.x + Mathf.Cos(angle) * EaseOut(s) * 2.6f, at.y + Mathf.Sin(angle) * EaseOut(s) * 2.2f + 3f * s * s, 0.16f, Splash, 1f - s);
                }
                LightStars(pen, t);
            }
        }

        /// <summary>Red and blue swing in from both sides and clash on the badge; the star comes out of the hit.</summary>
        private sealed class ExpertStar : RankScene
        {
            private const float Hit = RankFanfare.Clash;
            private readonly Vector2[,] _trail = new Vector2[2, 8];
            public override RobotColor[] Cast => new[] { RobotColor.Red, RobotColor.Blue };

            private Vector2 Racer(float t, int who)
            {
                float q = Part(t, 0.1f, Hit), angle = who * Mathf.PI - (Stars > 2 ? 4.7f : 2.4f) * Mathf.Pow(1f - q, 1.5f);
                float far = t < Hit ? 7.8f - 4.3f * Mathf.Pow(q, 1.7f) : 3.5f + 7f * Part(t, Hit, 1.5f);
                return new Vector2(MiddleX + Mathf.Cos(angle) * far, MiddleY + Mathf.Sin(angle) * far * 0.86f);
            }

            public override void Prepare(float t)
            {
                for (int who = 0; who < 2; who++)
                    for (int j = 0; j < 8; j++)
                        _trail[who, j] = Racer(t - j * 0.035f, who);
            }

            public override void Tiles(RankStage stage, int x, int y, float t)
            {
                for (int who = 0; t < 1.5f && who < 2; who++)
                    for (int j = 0; j < 8 && t - j * 0.035f > 0.1f; j++)
                        if (Far(x, y, _trail[who, j].x, _trail[who, j].y) < 0.85f)
                        {
                            stage.Tile(who == 0 ? Red : Blue, 0.2f + j / 8f * 0.6f, 0.95f);
                            break;
                        }
                float away = Mathf.Abs(x - 7.5f) + Mathf.Abs(y - 6.5f);
                stage.Tile(Purple, (t - Hit - away * 0.05f) / 0.45f, 0.95f * Mathf.Clamp01(1.6f - away / 9f));
                if (Stars > 2)
                    stage.Tile(Purple, (t - Finish - away * 0.03f) / 0.8f, 0.8f);
                if (t > Finish && Mathf.Abs(away - (t - Finish) * 26f) < 2f)
                    stage.Tile(x < 8 ? Blue : Red, 0.3f, 0.9f);
            }

            public override void Behind(Pen pen, float t)
            {
                pen.Sparks(t - Hit, Red, 7f, MiddleX - 4f, MiddleY);
                pen.Sparks(t - Hit, Blue, 7f, MiddleX + 4f, MiddleY);
            }

            public override void Pose(RankStage stage, float t)
            {
                float p = t - Hit;
                stage.Badge(3, t < Pop ? Stars - 1 : Stars, new BadgePose
                {
                    Wide = 1f - Kick(p, 0.3f, 20f), Tall = 1f + Kick(p, 0.24f, 20f), Turn = p < 0f ? Mathf.Sin(t * 44f) * 0.05f * Part(t, 0.3f, Hit) : 0f,
                    Happy = t >= Pop, Blink = p > -0.05f && t < Pop,
                });
                for (int who = 0; t < 1.5f && who < 2; who++)
                    stage.Robot(_trail[who, 0].x, _trail[who, 0].y, who == 0 ? Red : Blue, 1.45f, blink: p > 0f && p < 0.15f, alpha: Mathf.Clamp01((t + 0.1f) / 0.25f));
            }

            public override void Front(Pen pen, float t) => LightStars(pen, t);
        }

        /// <summary>A stamp for each star there was and is, then the new one is hammered in.</summary>
        private sealed class MasterStar : RankScene
        {
            private static readonly int[] TwoCorners = { 0, 2 }, ThreeCorners = { 3, 1, 2 };
            private int[] Standing => Stars > 2 ? ThreeCorners : TwoCorners;
            private float[] Hits => RankFanfare.StarStamps(Stars);
            protected override float Darkness => 0.7f;
            public override RobotColor[] Cast => new[] { RobotColor.Red, RobotColor.Blue, RobotColor.Green, RobotColor.Yellow };
            public override float Shake(float t) => Shaken(t, Hits, 0.15f, 0.25f) + Shaken(t, new[] { Pop, Finish }, 0.15f, 0.25f);

            public override void Tiles(RankStage stage, int x, int y, float t)
            {
                for (int i = 0; i < Hits.Length; i++)
                {
                    (float X, float Y, RobotColor Robot) corner = Corners[Standing[i]];
                    if (x < 8 == corner.X < 8f && y < 7 == corner.Y < 7f)
                        stage.Tile(Theme.RobotColor(corner.Robot), (t - Hits[i] - Mathf.Max(Mathf.Abs(x + 0.5f - corner.X), Mathf.Abs(y + 0.5f - corner.Y)) * 0.03f) / 0.45f, 0.85f);
                }
                float dx = Mathf.Abs(x - 7.5f), dy = Mathf.Abs(y - 6.5f), square = Mathf.Max(dx, dy);
                bool cross = Mathf.Abs(dx - dy) < 1.6f;
                stage.Tile(Red, (t - Pop - square * 0.045f) / 0.5f, 0.95f * Mathf.Clamp01(1.7f - square / 5f));
                if (cross || (Stars > 2 && square > 6.4f))
                    stage.Tile(cross ? SilverTile : Red, (t - Finish - square * 0.03f) / 0.8f, 0.9f);
            }

            public override void Pose(RankStage stage, float t)
            {
                float p = t - Pop, f = t - Finish, kick = 0f, away = Part(t, Leaves, Leaves + 0.4f);
                foreach (float hit in Hits)
                    kick += Pressed(t, hit, 0.2f);
                stage.Badge(4, p < 0f ? Stars - 1 : Stars, new BadgePose
                {
                    Size = 1f + 0.05f * kick, Tall = 1f - Kick(p, 0.2f, 17f), Wide = 1f + Kick(p, 0.16f, 17f), Happy = p >= 0.1f, Blink = p > -0.1f && p < 0.1f,
                    Crown = p > 0f && p < 0.4f ? -6f * Mathf.Sin(p / 0.4f * Mathf.PI) : 0f,
                });
                for (int i = 0; i < Hits.Length; i++)
                {
                    float q = (t - Hits[i] + 0.25f) / 0.25f, pressed = Pressed(t, Hits[i], 0.18f);
                    if (q <= 0f)
                        continue;
                    (float X, float Y, RobotColor Robot) corner = Corners[Standing[i]];
                    float up = q < 1f ? 7f * (1f - q * q) : f > 0f && f < 0.4f ? 1.1f * Mathf.Sin(f / 0.4f * Mathf.PI) : 0f;
                    stage.Robot(corner.X, corner.Y, Theme.RobotColor(corner.Robot), 1.75f, up, p > 0.1f, alpha: 1f - away, wide: 1f + 0.25f * pressed, tall: 1f - 0.25f * pressed);
                }
            }

            public override void Front(Pen pen, float t)
            {
                float q = 1f + (t - Pop) / 0.3f;
                if (q > 0f && q < 1f)
                {
                    Vector2 at = StarAt(Stars - 1, Stars);
                    pen.BadgeStar(at.x, at.y - 3f * (1f - q), 1f + 1.6f * (1f - q * q), (1f - q) * 2f, q * 3f);
                }
                LightStars(pen, t);
            }
        }
    }
}

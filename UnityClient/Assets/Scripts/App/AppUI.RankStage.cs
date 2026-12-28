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
    public partial class AppUI
    {
        /// <summary>
        /// Where a <see cref="RankScene"/> plays: over the real board, or on a board of its own to watch it again. A tap ends it.
        /// </summary>
        private sealed class RankStage : VisualElement
        {
            public const float Enters = 0.35f, Leaving = 0.5f;
            private const float Pad = BoardView.FrameThickness + 0.06f, Across = 16f + 2f * Pad;
            private const int Actors = 4;

            private readonly GameTheme _theme;
            private readonly bool _ownBoard;
            private readonly Pen _pen = new Pen();
            private readonly VisualElement _shaken = Layer(), _dim = Layer(), _inner = Layer();
            private readonly VisualElement _behind = Layer(), _badgeSlot = Layer(), _actorSlot = Layer(), _front = Layer();
            private readonly TileLayer _tiles = new TileLayer();
            private readonly List<Actor> _actors = new List<Actor>(), _resting = new List<Actor>();
            private readonly OutlinedText _name = new OutlinedText("rank-moment-name"), _line = new OutlinedText("rank-moment-line");
            private RankScene _scene;
            private RankBadge _badge;
            private float _side, _tile, _time, _drawn;
            private int _used, _x, _y, _note, _boom;

            public RankStage(GameTheme theme, Action skip, bool ownBoard = false)
            {
                (_theme, _ownBoard) = (theme, ownBoard);
                style.position = Position.Absolute;
                style.display = DisplayStyle.None;
                style.overflow = Overflow.Hidden;
                _behind.generateVisualContent += context => Draw(context, front: false);
                _front.generateVisualContent += context => Draw(context, front: true);
                foreach (VisualElement layer in new[] { _tiles, _behind, _badgeSlot, _actorSlot, _front })
                    _inner.Add(layer);
                _inner.Add(_name);
                _inner.Add(_line);
                Add(_shaken);
                _shaken.Add(_dim);
                _shaken.Add(_inner);
                RegisterCallback<PointerDownEvent>(e =>
                {
                    e.StopPropagation();
                    skip();
                });
            }

            private static VisualElement Layer()
            {
                var layer = new VisualElement { pickingMode = PickingMode.Ignore };
                layer.style.position = Position.Absolute;
                layer.style.left = layer.style.top = layer.style.right = layer.style.bottom = 0f;
                return layer;
            }

            public RankFanfare.Tune Tune => _scene.Tune;
            public RobotColor[] Cast => _scene.Cast;

            /// <summary>What to play: the rank as the rating it starts at, as a new rank or as a new division of one.</summary>
            public void Set(int rankFrom, bool newRank)
            {
                int level = RatingRules.LevelOf(rankFrom).Index;
                _scene = RankScene.For(_theme, level, newRank ? 0 : Mathf.Max(2, RatingRules.DivisionOf(rankFrom)));
                (_note, _boom) = (0, 0);
                _name.Text = newRank ? RatingRules.Level(level).Name : RatingRules.RankName(rankFrom);
                _name.Color = Color.Lerp(RankBadge.RobotColorOf(_theme, level), Color.white, 0.35f);
                _line.Text = level == RatingRules.LevelCount - 1 ? "The hardest boards there are" : newRank ? "Harder boards from here" : "Next up: " + Next(rankFrom);
                _line.Color = new Color32(0xfb, 0xf0, 0xd9, 255);
            }

            private static string Next(int rankFrom)
            {
                RatingLevel level = RatingRules.LevelOf(rankFrom);
                int division = RatingRules.DivisionOf(rankFrom);
                return division < RatingRules.Divisions ? $"{level.Name} {division + 1}" : RatingRules.Level(level.Index + 1).Name;
            }

            /// <summary>Makes one of its long notes, false while there may be more to make: a chord of new ones would stutter.</summary>
            public bool Warm()
            {
                foreach (RankFanfare.Note note in Tune.Notes)
                    if (note.Rings && BoardSounds.WarmRinging(note.Pitch, note.Robot))
                        return false;
                return true;
            }

            /// <summary>By the animation's clock: a tap that ends it ends the music too.</summary>
            public void PlayMusic(BoardView view, float t)
            {
                // After a hidden tab they'd all come at once.
                for (; _note < Tune.Notes.Count && Tune.Notes[_note].At <= t; _note++)
                    if (t - Tune.Notes[_note].At < 0.25f)
                        view.PlayNote(Tune.Notes[_note].Pitch, Tune.Notes[_note].Robot, Tune.Notes[_note].Volume, Tune.Notes[_note].Rings);
                for (; _boom < Tune.Booms.Count && Tune.Booms[_boom].At <= t; _boom++)
                    if (t - Tune.Booms[_boom].At < 0.25f)
                        view.PlayBoom(Tune.Booms[_boom].Volume);
            }

            public void Hide()
            {
                if (style.display != DisplayStyle.None)
                    style.display = DisplayStyle.None;
            }

            public void Show(Rect board, float t)
            {
                if (t < -Enters && !_ownBoard)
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
                else if (_remake && _ownBoard)
                    MakeBoard();

                _time = t;
                bool on = t > -Enters && t < _scene.Tune.Leaves + Leaving + 0.05f;
                float drawn = _drawn = _scene.Tune.Drawn(t), enter = Part(t, -Enters, 0f), leave = Part(t, _scene.Tune.Leaves, _scene.Tune.Leaves + Leaving);
                _dim.style.backgroundColor = new Color(0.12f, 0.08f, 0.04f, on ? _scene.Dim(drawn) * enter * (1f - leave) : 0f);
                float shake = _scene.Shake(drawn) * _tile;
                _shaken.style.translate = new Translate(shake * 0.5f, shake);

                _scene.Prepare(drawn);
                _tiles.Clean();
                for (_x = 0; on && _x < 16; _x++)
                    for (_y = 0; _y < 16; _y++)
                        _scene.Tiles(this, _x, _y, drawn);
                _tiles.MarkDirtyRepaint();
                _used = 0;
                _badgeSlot.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
                if (on)
                    _scene.Pose(this, drawn);
                for (int i = _used; i < _actors.Count; i++)
                    _actors[i].Hide();
                ShowResting(on ? t : -1f);
                _behind.MarkDirtyRepaint();
                _front.MarkDirtyRepaint();

                float named = Part(t, _scene.Tune.Pop + 0.1f, _scene.Tune.Pop + 0.4f);
                _name.Show(on ? named * (1f - leave) : 0f, 1.7f - 0.7f * Settle(named));
                _line.Show(on ? Part(t, _scene.Tune.Finish, _scene.Tune.Finish + 0.25f) * (1f - leave) : 0f, 1f);
            }

            private void Draw(MeshGenerationContext context, bool front)
            {
                if (_scene == null || _time < 0f || _time > _scene.Tune.Leaves + Leaving)
                    return;
                _pen.Begin(context.painter2D, _tile);
                if (front) _scene.Front(_pen, _drawn);
                else _scene.Behind(_pen, _drawn);
            }

            // ---- What a scene puts on it ----

            /// <summary>Lights the current tile: <paramref name="v"/> is how far through it is, 0 to 1.</summary>
            public void Tile(Color color, float v, float strength)
            {
                if (v <= 0f || v >= 1f || strength <= 0f)
                    return;
                float on = Mathf.Clamp01(v / 0.2f), size = 0.96f * (0.55f + 0.45f * on * (2f - on));
                if (color == _theme.RobotColor(RobotColor.Yellow))
                    color = BoardView.WaveGold;
                color.a = Mathf.Min(1f, strength) * 0.92f * on * Mathf.Clamp01((1f - v) / 0.65f);
                _tiles.Add((_x + 0.5f - size / 2f) * _tile, (_y + 0.5f - size / 2f) * _tile, size * _tile, color);
            }

            public void Badge(int level, int stars, BadgePose pose)
            {
                float leave = Part(_time, _scene.Tune.Leaves, _scene.Tune.Leaves + Leaving), size = EaseOut(Part(_time, -Enters, 0f)) * (1f - 0.6f * leave) * pose.Size;
                _badge.Set(level, stars);
                _badge.Gone = pose.Gone;
                _badge.Crown(pose.Crown);
                // Eyes open again just before it leaves, to look like the badge it becomes.
                bool closed = (pose.Happy || pose.Blink) && _time < _scene.Tune.Leaves - 0.25f;
                _badge.Face(closed, pose.Squash, blink: pose.Blink);
                _badge.style.scale = new Scale(new Vector3(size * pose.Wide, size * pose.Tall, 1f));
                _badge.style.rotate = new Rotate(pose.Turn * Mathf.Rad2Deg);
                _badge.style.translate = new Translate(pose.X * _tile, (pose.Y + leave * leave * 9f) * _tile);
                _badge.style.opacity = (1f - leave * leave) * Mathf.Clamp01(pose.Alpha);
            }

            public void Robot(float x, float y, Color color, float size, float up = 0f, bool happy = false, bool blink = false, float alpha = 1f, float wide = 1f, float tall = 1f)
            {
                if (_used < _actors.Count)
                    _actors[_used++].Show(x, y, color, size, up, happy, blink, alpha, wide, tall);
            }

            // ---- A board of its own ----

            // For a rank whose own board isn't known: robots, and corners of walls (the tile, and its sides).
            private static readonly (RobotColor Robot, int X, int Y)[] PlainRobots =
                { (RobotColor.Blue, 9, 5), (RobotColor.Green, 12, 12), (RobotColor.Red, 2, 10), (RobotColor.Yellow, 4, 4) };
            private static readonly (int X, int Y, bool West, bool North)[] PlainWalls =
            {
                (4, 4, true, true), (11, 2, false, true), (2, 9, true, false), (13, 6, false, false), (6, 12, false, true), (10, 10, true, true),
                (12, 13, true, false), (9, 4, false, false), (1, 1, false, false), (14, 11, true, true), (6, 1, true, false), (3, 14, false, true),
            };
            private readonly List<(RobotColor Robot, int X, int Y)> _robots = new List<(RobotColor Robot, int X, int Y)>();
            private RoundSetup _round;
            private RobotPositions _ends;
            private bool _remake;

            /// <summary>The board to play on, with its robots where <paramref name="moves"/> left them; null = a plain one.</summary>
            public void SetBoard(RoundSetup round, Move[] moves)
            {
                _round = round;
                _remake = true;
                if (round == null)
                    return;
                _ends = round.Robots;
                foreach (Move move in moves)
                    if (GameRules.TryMove(round.Grid, _ends, move, out RobotPositions next))
                        _ends = next;
            }

            private VisualElement _board;

            private void ShowResting(float t)
            {
                for (int i = 0; i < _resting.Count; i++)
                {
                    (RobotColor robot, int x, int y) = _robots[i];
                    if (t >= 0f && Array.IndexOf(_scene.Cast, robot) >= 0)
                    {
                        _resting[i].Hide();
                        continue;
                    }
                    float hop = t - _scene.Tune.Finish - 0.05f * Far(x, y, 8f, 7f);
                    float up = hop > 0f && hop < 0.84f ? Mathf.Abs(Mathf.Sin(hop / 0.42f * Mathf.PI)) * (hop < 0.42f ? 0.6f : 0.35f) : 0f;
                    _resting[i].Show(x + 0.5f, y + 0.5f, _theme.RobotColor(robot), 1f, up, hop > 0f, false, 1f, 1f, 1f);
                }
            }

            private void MakeBoard()
            {
                _remake = false;
                _board?.RemoveFromHierarchy();
                _board = Layer();
                _shaken.Insert(0, _board);
                Block(-Pad, -Pad, Across, Across, 0.45f, _theme.FrameColor(BoardMode.Practice));
                Block(-0.1f, -0.1f, 16.2f, 16.2f, 0.12f, BoardView.Grout);
                var tiles = new TileLayer();
                tiles.style.left = tiles.style.top = Pad * _tile;
                for (int x = 0; x < 16; x++)
                    for (int y = 0; y < 16; y++)
                        tiles.Add((x + 0.02f) * _tile, (y + 0.02f) * _tile, 0.96f * _tile, BoardView.Tile);
                _board.Add(tiles);
                Raised(7.07f, 7.07f, 1.86f, 1.86f, 0.25f);
                _robots.Clear();
                if (_round == null)
                {
                    foreach ((int x, int y, bool west, bool north) in PlainWalls)
                    {
                        Wall(x, north ? y : y + 1, upright: false);
                        Wall(west ? x : x + 1, y, upright: true);
                    }
                    _robots.AddRange(PlainRobots);
                }
                else
                    MakeRound();
                _resting.Clear();
                var slot = Layer();
                slot.style.left = slot.style.top = Pad * _tile;
                _board.Add(slot);
                for (int i = 0; i < _robots.Count; i++)
                    _resting.Add(new Actor(slot, _tile));

                // Its rows go up, the panel's down. The centre block and the frame have no walls of their own.
                void MakeRound()
                {
                    GridState grid = _round.Grid;
                    for (int x = 0; x < 16; x++)
                        for (int y = 0; y < 16; y++)
                        {
                            Walls walls = grid.GetWalls(new GridPos(x, y));
                            if ((walls & Walls.North) != 0 && y < 15 && !InBlock(x, y) && !InBlock(x, y + 1))
                                Wall(x, 15 - y, upright: false);
                            if ((walls & Walls.East) != 0 && x < 15 && !InBlock(x, y) && !InBlock(x + 1, y))
                                Wall(x + 1, 15 - y, upright: true);
                        }
                    Target target = _round.Target;
                    var symbol = new VisualElement { pickingMode = PickingMode.Ignore };
                    symbol.style.position = Position.Absolute;
                    symbol.style.left = (Pad + target.Position.X + 0.14f) * _tile;
                    symbol.style.top = (Pad + 15 - target.Position.Y + 0.14f) * _tile;
                    symbol.style.width = symbol.style.height = 0.72f * _tile;
                    symbol.style.opacity = 0.5f; // reached
                    symbol.style.backgroundImage = new StyleBackground(target.Robot.HasValue
                        ? ShapeSprites.TargetSymbol(target.Robot) : ShapeSprites.AnyTargetSymbol(_theme.RobotColors));
                    symbol.style.unityBackgroundImageTintColor = target.Robot.HasValue ? _theme.TargetColor(target) : Color.white;
                    _board.Add(symbol);
                    foreach (RobotColor robot in new[] { RobotColor.Red, RobotColor.Blue, RobotColor.Green, RobotColor.Yellow })
                        if (grid.IsInBounds(_ends[robot]))
                            _robots.Add((robot, _ends[robot].X, 15 - _ends[robot].Y));
                }

                bool InBlock(int x, int y) => x >= 7 && x <= 8 && y >= 7 && y <= 8;

                void Wall(int x, int y, bool upright) => Raised(x - 0.1f, y - 0.1f, upright ? 0.2f : 1.2f, upright ? 1.2f : 0.2f, 0.06f);

                void Raised(float x, float y, float width, float height, float radius)
                {
                    Block(x, y, width, height, radius, BoardView.Walnut);
                    Block(x + 0.04f, y + 0.02f, width - 0.08f, height - 0.08f, radius, BoardView.WalnutTop);
                }

                void Block(float x, float y, float width, float height, float radius, Color color)
                {
                    var block = new VisualElement { pickingMode = PickingMode.Ignore };
                    block.style.position = Position.Absolute;
                    block.style.left = (Pad + x) * _tile;
                    block.style.top = (Pad + y) * _tile;
                    block.style.width = width * _tile;
                    block.style.height = height * _tile;
                    block.style.backgroundColor = color;
                    Round(block, radius * _tile);
                    _board.Add(block);
                }
            }

            private static void Round(VisualElement element, float radius) => element.style.borderTopLeftRadius = element.style.borderTopRightRadius
                = element.style.borderBottomLeftRadius = element.style.borderBottomRightRadius = radius;

            private void Size(float side)
            {
                _side = side;
                _tile = side / Across;
                _inner.style.left = _inner.style.top = Pad * _tile;
                _inner.style.right = _inner.style.bottom = StyleKeyword.Auto;
                _inner.style.width = _inner.style.height = 16f * _tile;
                float size = 40f * Pen.Unit * _tile;
                _badgeSlot.Clear();
                _badge = new RankBadge(_theme, size);
                _badge.style.position = Position.Absolute;
                _badge.style.left = RankScene.MiddleX * _tile - size / 2f;
                _badge.style.top = RankScene.MiddleY * _tile - size / 2f;
                _badgeSlot.Add(_badge);
                _actorSlot.Clear();
                _actors.Clear();
                for (int i = 0; i < Actors; i++)
                    _actors.Add(new Actor(_actorSlot, _tile));
                _name.Place(11.6f * _tile, 1.55f * _tile, 16f * _tile);
                _line.Place(13.3f * _tile, Mathf.Max(15f, 0.76f * _tile), 16f * _tile);
                if (_ownBoard)
                    MakeBoard();
            }

            /// <summary>One of the board's robots, with its shadow while it's up in the air.</summary>
            private sealed class Actor
            {
                private const float Largest = 1.75f;
                private readonly VisualElement _pawn, _shadow = new VisualElement { pickingMode = PickingMode.Ignore };
                private readonly Lids _lids;
                private readonly float _tile;
                private Color _color;

                public Actor(VisualElement parent, float tile)
                {
                    _tile = tile;
                    float across = 0.9f * Largest * tile;
                    _shadow.style.position = Position.Absolute;
                    _shadow.style.width = 0.8f * tile;
                    _shadow.style.height = 0.28f * tile;
                    _shadow.style.backgroundColor = new Color(0.24f, 0.12f, 0.04f, 0.25f);
                    Round(_shadow, 0.14f * tile);
                    _pawn = Pawn("rank-pawn", across);
                    _pawn.style.position = Position.Absolute;
                    _pawn.style.transformOrigin = new TransformOrigin(across / 2f, across / 2f);
                    _pawn.style.left = _pawn.style.top = -across / 2f;
                    _lids = new Lids(_pawn, across);
                    parent.Add(_shadow);
                    parent.Add(_pawn);
                    Hide();
                }

                public void Hide() => _pawn.style.display = _shadow.style.display = DisplayStyle.None;

                public void Show(float x, float y, Color color, float size, float up, bool happy, bool blink, float alpha, float wide, float tall)
                {
                    _pawn.style.display = DisplayStyle.Flex;
                    _shadow.style.display = up > 0f ? DisplayStyle.Flex : DisplayStyle.None;
                    _shadow.style.left = (x - 0.4f) * _tile;
                    _shadow.style.top = (y + 0.26f) * _tile;
                    if (_color != color)
                        PaintPawn(_pawn, _color = color);
                    _lids.Show(happy || blink, blink);
                    _pawn.style.translate = new Translate(x * _tile, (y - up) * _tile);
                    _pawn.style.scale = new Scale(new Vector3(size / Largest * wide, size / Largest * tall, 1f));
                    _pawn.style.opacity = alpha;
                }
            }
        }

        /// <summary>Squares of colour, many of them.</summary>
        private sealed class TileLayer : VisualElement
        {
            private readonly List<(float X, float Y, float Size, Color32 Color)> _tiles = new List<(float X, float Y, float Size, Color32 Color)>();

            public TileLayer()
            {
                pickingMode = PickingMode.Ignore;
                style.position = Position.Absolute;
                style.left = style.top = 0f;
                style.width = style.height = 1f; // drawn past its own size
                generateVisualContent += Draw;
            }

            public void Clean() => _tiles.Clear();
            public void Add(float x, float y, float size, Color color) => _tiles.Add((x, y, size, color));

            private void Draw(MeshGenerationContext context)
            {
                if (_tiles.Count == 0)
                    return;
                MeshWriteData mesh = context.Allocate(_tiles.Count * 4, _tiles.Count * 6);
                foreach ((float x, float y, float size, Color32 color) in _tiles)
                {
                    mesh.SetNextVertex(new Vertex { position = new Vector3(x, y, Vertex.nearZ), tint = color });
                    mesh.SetNextVertex(new Vertex { position = new Vector3(x + size, y, Vertex.nearZ), tint = color });
                    mesh.SetNextVertex(new Vertex { position = new Vector3(x + size, y + size, Vertex.nearZ), tint = color });
                    mesh.SetNextVertex(new Vertex { position = new Vector3(x, y + size, Vertex.nearZ), tint = color });
                }
                for (int i = 0; i < _tiles.Count; i++)
                    foreach (int corner in Corner)
                        mesh.SetNextIndex((ushort)(i * 4 + corner));
            }

            private static readonly int[] Corner = { 0, 1, 2, 2, 3, 0 };
        }

        /// <summary>Text with a dark rim, readable over anything.</summary>
        private sealed class OutlinedText : VisualElement
        {
            private readonly Label[] _labels = new Label[9];

            public OutlinedText(string className)
            {
                pickingMode = PickingMode.Ignore;
                style.position = Position.Absolute;
                for (int i = 0; i < _labels.Length; i++)
                {
                    _labels[i] = new Label { pickingMode = PickingMode.Ignore };
                    _labels[i].AddToClassList(className);
                    _labels[i].style.position = Position.Absolute;
                    _labels[i].style.left = _labels[i].style.top = _labels[i].style.right = _labels[i].style.bottom = 0f;
                    if (i < _labels.Length - 1)
                        _labels[i].style.color = new Color(0.12f, 0.08f, 0.04f);
                    Add(_labels[i]);
                }
            }

            public string Text
            {
                set
                {
                    foreach (Label label in _labels)
                        label.text = value;
                }
            }

            public Color Color
            {
                set => _labels[_labels.Length - 1].style.color = value;
            }

            public void Place(float y, float size, float width)
            {
                style.left = 0f;
                style.width = width;
                style.height = size * 1.5f;
                style.top = y - size * 0.75f;
                for (int i = 0; i < _labels.Length; i++)
                {
                    _labels[i].style.fontSize = size;
                    if (i < _labels.Length - 1)
                        _labels[i].style.translate = new Translate(Mathf.Cos(i * Mathf.PI / 4f) * size * 0.09f, Mathf.Sin(i * Mathf.PI / 4f) * size * 0.09f);
                }
            }

            public void Show(float opacity, float scale)
            {
                style.display = opacity > 0f ? DisplayStyle.Flex : DisplayStyle.None;
                style.opacity = opacity;
                style.scale = new Scale(new Vector3(scale, scale, 1f));
            }
        }

        // ---- Watching one again (the Puzzles tab) ----

        private VisualElement _replayShade;
        private RankStage _replayStage;
        private Label _replayNote; // only under the player's own board
        private bool _replaying;
        private int _replayAsked; // a rank whose board is on its way
        private float _replayAskedAt;
        private const float ReplayBoardWait = 1f;
        private float _replayAt, _replayShown; // when it began; how far the board has faded in
        private const float ReplayFadeIn = 0.4f, ReplayFadeOut = 0.35f;

        private void SetUpRankReplay()
        {
            _replayShade = new VisualElement();
            _replayShade.AddToClassList("rank-replay");
            _replayShade.style.opacity = 0f; // the first frame has no layout yet to fade from
            _replayStage = new RankStage(Theme, StopRankReplay, ownBoard: true);
            _replayShade.Add(_replayStage);
            _replayNote = new Label("The puzzle that got you here") { pickingMode = PickingMode.Ignore };
            _replayNote.AddToClassList("rank-replay-note");
            _replayShade.Add(_replayNote);
            _replayShade.RegisterCallback<PointerDownEvent>(e =>
            {
                e.StopPropagation();
                StopRankReplay();
            });
            _root.Q("app").Add(_replayShade);
        }

        private void ReplayRank(int rankFrom)
        {
            if (RatingRules.LevelOf(rankFrom).Index == 0 || _still || _replaying)
                return;
            _rated.LoadRankBoard(rankFrom);
            (_replayAsked, _replayAskedAt) = (rankFrom, Time.time);
        }

        private void StartRankReplay(int rankFrom)
        {
            RoundSetup round = null;
            Move[] moves = null;
            RankBoard board = _rated.RankBoardOf(rankFrom);
            try
            {
                if (board != null)
                    (round, moves) = (BoardCodec.Decode(board.Board), MoveCodec.Decode(board.Solution));
            }
            catch (FormatException)
            {
                round = null;
            }
            if (round != null && (round.Grid.Width != 16 || round.Grid.Height != 16))
                round = null;
            _replayStage.SetBoard(round, moves);
            _replayStage.Set(rankFrom, RatingRules.DivisionOf(rankFrom) < 2);
            Display(_replayNote, round != null);
            _replaying = true;
            _replayAt = float.PositiveInfinity;
        }

        private void StopRankReplay() => _replaying = false;

        private void ShowRankReplay(Screen screen)
        {
            if (screen != Screen.Puzzles)
            {
                _replaying = false;
                _replayShown = 0f;
                _replayAsked = 0;
            }
            // The board it was earned on, unless the server takes too long.
            if (_replayAsked != 0 && _replayShown <= 0f && (!_rated.IsLoadingRankBoard(_replayAsked) || Time.time - _replayAskedAt > ReplayBoardWait))
            {
                StartRankReplay(_replayAsked);
                _replayAsked = 0;
            }
            float t = float.IsInfinity(_replayAt) ? -1f : Time.time - _replayAt;
            if (_replaying)
            {
                var keyboard = UnityEngine.InputSystem.Keyboard.current;
                _replaying = !(keyboard != null && keyboard.escapeKey.wasPressedThisFrame) && t < _replayStage.Tune.Leaves + RankStage.Leaving;
            }
            bool open = _replaying || _replayShown > 0f;
            _replayShade.EnableInClassList("is-open", open);
            _replayShade.pickingMode = _replayStage.pickingMode = _replaying ? PickingMode.Position : PickingMode.Ignore;
            if (!open)
            {
                _replayStage.Hide();
                return;
            }
            Rect area = _replayShade.layout;
            if (float.IsNaN(area.width) || area.width < 1f)
                return;
            float side = Mathf.Min(area.width * 0.94f, area.height * 0.8f, 720f);
            _replayStage.Show(new Rect((area.width - side) / 2f, (area.height - side) / 2f, side, side), t);
            _replayNote.style.top = (area.height + side) / 2f + 10f;
            float shown = Mathf.SmoothStep(0f, 1f, _replayShown);
            _replayShade.style.opacity = shown;
            _replayStage.style.scale = new Scale(new Vector3(0.92f + 0.08f * shown, 0.92f + 0.08f * shown, 1f));
            // A slow frame (the board being made) mustn't skip part of the fade.
            float step = Mathf.Min(Time.deltaTime, 1f / 30f);
            _replayShown = Mathf.Clamp01(_replayShown + (_replaying ? step / ReplayFadeIn : -step / ReplayFadeOut));
            if (!_replaying)
                return;
            // Making the notes takes a moment too: only once the board stands still.
            if (float.IsInfinity(_replayAt) && _replayShown >= 1f && _replayStage.Warm())
                _replayAt = Time.time + RankStage.Enters + 0.1f;
            _replayStage.PlayMusic(Scratchpad.View, t);
        }
    }
}

using System.Collections.Generic;
using Ricochet.Client.App;
using Ricochet.Client.Game;
using Ricochet.Client.Theme;
using SharedLogic;
using UnityEngine;

namespace Ricochet.Client.Board
{
    /// <summary>
    /// Draws a <see cref="RoundSetup"/> with code-drawn shapes (<see cref="ShapeSprites"/>) and animates it:
    /// robots slide, squash against walls with a puff of dust, and the target robot reaching the target
    /// bursts and chimes. Cell (x, y) covers world space [x, x+1] x [y, y+1], so the board's bottom-left
    /// corner is the world origin. Only displays state; the rules live in <see cref="GameRules"/>. The player's
    /// <see cref="BoardStyle"/> decides how the board and its pieces are drawn (wood, ink or paper).
    /// </summary>
    public class BoardView : MonoBehaviour
    {
        /// <summary>Width of the coloured frame around the board, in cells.</summary>
        public const float FrameThickness = 0.3f;

        // Back to front.
        private const int PlateShadowOrder = -9;
        private const int FrameOrder = -8;
        private const int GroutOrder = -6;
        private const int TileOrder = -5;
        private const int GrainOrder = -4;
        private const int TargetTintOrder = -3;
        private const int BlockShadowOrder = -2;
        private const int BlockOrder = -1;
        private const int BlockTopOrder = 0;
        private const int TargetGlowOrder = 1;
        private const int TargetOutlineOrder = 2;
        private const int TargetOrder = 3;
        private const int WallShadowOrder = 4;
        private const int WallOrder = 5;
        private const int WallTopOrder = 6;
        private const int GhostOrder = 7;
        private const int RobotShadowOrder = 8;
        private const int HaloOrder = 9;
        private const int SelectionOrder = 10;
        private const int SelectionHeadOrder = 11;
        private const int RimOrder = 12;
        private const int BodyOrder = 13;
        private const int BodyTopOrder = 14;
        private const int BandOrder = 15;
        private const int HeadOrder = 16;
        private const int EyeRimOrder = 17;
        private const int EyeOrder = 18;
        private const int PupilOrder = 19;
        private const int EffectOrder = 20;

        // Target symbols' outlines grow them by this much of their half-size.
        private const float OutlineGrow = 0.22f;
        // The selection ring's turning speed, in degrees per second (a turn every 6 s).
        private const float SelectionTurnSpeed = 300f; // degrees a second: the comet's head goes round in 1.2 s
        // The selection ring's band, of its radius.
        private const float SelectionWidth = 0.14f;
        // The dashed ring's turn (degrees a second), when chosen in Settings.
        private const float DashedTurnSpeed = 60f;
        // Degrees a second the any-robot target's colours turn when it's the round's target (a turn in 6 s).
        private const float AnyTargetTurnSpeed = 60f;
        // How much bigger an Ink eye's outline is than the eye.
        private const float EyeRimGrow = 0.06f;

        private const float ShakeSeconds = 0.3f;

        private static readonly RobotColor[] AllRobots = { RobotColor.Red, RobotColor.Blue, RobotColor.Green, RobotColor.Yellow };

        [Tooltip("Cells per second. 50 crosses the whole board in about 0.3 s.")]
        [SerializeField] private float _slideSpeed = 50f;
        [SerializeField] private GameTheme _theme;
        [Tooltip("Sound effects volume (0 = silent).")]
        [Range(0f, 1f)]
        [SerializeField] private float _volume = 0.175f;

        private readonly Dictionary<RobotColor, RobotVisual> _robots = new Dictionary<RobotColor, RobotVisual>();
        private readonly List<Particle> _particles = new List<Particle>();
        private BoardMode _mode;
        private SpriteRenderer _frame, _plateShadow;
        private Transform _content;
        private SpriteRenderer _selectionRing, _selectionHead;
        // The active target's symbol when it's the any-robot target: its four colours turn slowly.
        private SpriteRenderer _anySpin;
        // Light and dark shading turning round the frame while it shows a replay (masked to the frame's shape).
        // The selection ring's two looks (Settings: dashed by default, or the chasing head).
        private Sprite _cometRing, _dashedRing;
        private SpriteRenderer _targetGlow;
        private float _targetGlowFrom;
        private const float TargetSize = 0.66f;
        private SpriteRenderer _targetTile, _targetSymbol, _targetOutline;
        private Color _targetTint, _targetLine;
        // Reached: the symbol pops, the glow goes, the winner's colour washes over the tiles around, and the target is left
        // faded. When that began, and when it began to go back (infinity = it hasn't).
        private float _reachedAt = float.PositiveInfinity, _leftAt = float.PositiveInfinity;
        private const float ReachSeconds = 1.3f;
        private const float WaveStagger = 0.17f, WaveTileSeconds = 0.55f; // tile by tile
        private const float WaveReach = 4.3f; // tiles
        private const float FrameFrom = 0.35f, FrameFull = 0.75f; // when the wave paints the frame, of its whole time
        // The shortest possible solve: the wave crosses the whole board, and each robot smiles and hops as it passes.
        private const float GrandStagger = 0.095f, GrandTileSeconds = 0.6f, GrandHopSeconds = 0.84f, SmileSeconds = 1.5f;
        private bool _shortest, _grand, _perfectReplay;
        private float _reachSeconds = ReachSeconds; // how long the wave being shown takes
        private float _lookAhead; // the target is this much further than a wave that grew into the big one
        private readonly List<(SpriteRenderer Tile, float Distance, int Mix)> _wave = new List<(SpriteRenderer, float, int)>();
        private static readonly Color WaveGold = new Color(0.85f, 0.64f, 0f); // the robot's yellow gets lost on the wood
        private bool _waveShown;
        // A new rank: waves in its colours from the middle of the board, the later ones RankWaveGap after each other.
        private const float RankWaveStagger = 0.085f, RankTileSeconds = 0.7f, RankWaveGap = 0.85f, RankBand = 1.9f;
        private Color[][] _rankWaves;
        private float _rankWaveAt;
        private Color _waveColor;
        // The number on the centre block (null = the board has none).
        private TextMesh _counter, _counterShadow;
        private float _countedAt = -10f;
        // A new board: rings close in on the target, one after another.
        private readonly SpriteRenderer[] _targetRings = new SpriteRenderer[3];
        private const float RingSeconds = 1f, RingStagger = 0.55f, RingDelay = 0.15f;
        // A new board's target glows brighter and wider for a few seconds (a few slow beats, fading back to the usual glow),
        // so the eye finds it before the player starts thinking.
        private const float IntroGlowSeconds = 3f;
        private const int IntroGlowBeats = 3;
        private Target _target;
        private RobotColor _selected;
        private bool _hasSelection;
        private AudioSource _audio;
        private bool _notShorter;
        private float _shakeUntil = -1f;
        private readonly SpriteRenderer[] _moveDots = new SpriteRenderer[4];
        // The tutorial's suggested move: its stop dot pulses in the robot's colour and a dotted trail marches to it.
        private const float HintTrailDot = 0.12f;
        private const float HintTrailGap = 0.34f;
        private readonly SpriteRenderer[] _hintTrail = new SpriteRenderer[24];
        private RobotColor _hintRobot;
        private GridPos? _hintStop;
        private SpriteRenderer _pickRing;
        private RobotColor? _pick;
        private int _hotDot = -1;

        public static Vector3 CellCenter(GridPos pos) => new Vector3(pos.X + 0.5f, pos.Y + 0.5f, 0f);

        public static GridPos WorldToCell(Vector3 world) => new GridPos(Mathf.FloorToInt(world.x), Mathf.FloorToInt(world.y));

        private GameTheme Colors => GameTheme.OrDefault(_theme);
        private static BoardStyle Style => BoardStyle.Current;
        private static float WallThickness => Style.Kind == BoardKind.Paper ? 0.15f : 0.2f;
        // The board shown and where its robots stand, to redraw it in another style (Restyle).
        private RoundSetup _round;
        private RobotPositions _shownRobots;
        /// <summary>The board's colours (for UI that matches it, e.g. the frame colour of a mode).</summary>
        public GameTheme Theme => Colors;

        private void Awake()
        {
            // Nothing is audible without a listener; the scene's camera doesn't have one.
            if (FindAnyObjectByType<AudioListener>() == null)
            {
                Camera camera = Camera.main;
                (camera != null ? camera.gameObject : gameObject).AddComponent<AudioListener>();
            }
            _audio = gameObject.AddComponent<AudioSource>();
            _audio.playOnAwake = false;
            _audio.spatialBlend = 0f;
        }

        public void Build(RoundSetup round, RobotPositions robots)
        {
            _notShorter = _shortest = false;
            if (_content != null)
                Destroy(_content.gameObject);
            _content = new GameObject("Board").transform;
            _content.SetParent(transform, false);
            _robots.Clear();
            _particles.Clear();
            _pendingSounds.Clear();
            _tune.Clear();
            _lit.Clear();
            _hasSelection = false;
            _anySpin = null;
            _counter = _counterShadow = null;
            _reachedAt = _leftAt = float.PositiveInfinity;
            _wave.Clear();
            _waveShown = false;
            _rankWaves = null;
            _round = round;

            if (Camera.main != null)
                Camera.main.backgroundColor = Palette.Current.Ground;

            GridState grid = round.Grid;
            _target = round.Target;
            int width = grid.Width, height = grid.Height;
            var centre = new Vector3(width / 2f, height / 2f);
            BoardStyle style = Style;

            // The board: its shadow, the coloured frame (what the board shows), then the grout the tiles sit in.
            float frameSize = 2f * (FrameThickness + WallThickness / 2f);
            var plate = new Vector2(width + frameSize, height + frameSize);
            _plateShadow = style.Kind == BoardKind.Ink
                // Ink: a hard press-down shadow straight below, like the Toybox buttons'.
                ? CreateRounded("Plate Shadow", 0.45f, PlateShadowColor, centre + new Vector3(0f, -0.35f), plate, PlateShadowOrder)
                : CreateRounded("Plate Shadow", 0.6f, PlateShadowColor, centre + new Vector3(0.15f, -0.3f), plate + new Vector2(0.3f, 0.3f), PlateShadowOrder);
            _frame = CreateRounded("Frame", 0.45f, Colors.FrameColor(_mode, _target), centre, plate, FrameOrder);
            CreateRounded("Grout", 0.12f, style.Grout, centre, new Vector2(width + WallThickness, height + WallThickness), GroutOrder);

            GridPos blockMin = new GridPos(width, height), blockMax = new GridPos(-1, -1);
            for (int x = 0; x < width; x++)
            {
                for (int y = 0; y < height; y++)
                {
                    var pos = new GridPos(x, y);
                    if (grid.IsEnclosed(pos))
                    {
                        blockMin = new GridPos(Mathf.Min(blockMin.X, x), Mathf.Min(blockMin.Y, y));
                        blockMax = new GridPos(Mathf.Max(blockMax.X, x), Mathf.Max(blockMax.Y, y));
                    }
                    else
                    {
                        // Tiles fill their cell but for a hairline, so the grout shows as thin lines (wood: grooves).
                        Color tile = (x + y) % 2 == 0 ? style.TileA : style.TileB;
                        CreateRounded("Tile", 0.03f, tile, CellCenter(pos), new Vector2(0.96f, 0.96f), TileOrder);
                        if (style.Kind == BoardKind.Wood)
                        {
                            // Grain; one-tone wood turns it every other tile like parquet, so the board isn't one flat sheet.
                            SpriteRenderer grain = CreateSprite("Grain", ShapeSprites.Grain, new Color(0.43f, 0.24f, 0.08f, 0.1f),
                                CellCenter(pos), new Vector2(0.96f, 0.96f), GrainOrder);
                            if (style.TileA == style.TileB && (x + y) % 2 == 1)
                                grain.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                        }
                        float distance = Vector2.Distance(new Vector2(x, y), new Vector2(_target.Position.X, _target.Position.Y));
                        SpriteRenderer wave = CreateRounded("Wave", 0.03f, Color.clear, CellCenter(pos), new Vector2(0.96f, 0.96f), TargetTintOrder);
                        wave.enabled = false;
                        _wave.Add((wave, distance, (x + 2 * y) % 4)); // neighbours never share a colour of the mix
                    }

                    Walls walls = grid.GetWalls(pos);
                    // South and West walls are drawn by the neighbouring cell's North and East.
                    // Walls inside the centre block (between two enclosed cells) are skipped.
                    if ((walls & Walls.North) != 0 && !IsInsideBlock(grid, pos, Direction.Up))
                        CreateWall(new Vector3(x + 0.5f, y + 1f), new Vector2(1f + WallThickness, WallThickness));
                    if ((walls & Walls.East) != 0 && !IsInsideBlock(grid, pos, Direction.Right))
                        CreateWall(new Vector3(x + 1f, y + 0.5f), new Vector2(WallThickness, 1f + WallThickness));
                }
            }
            CreateWall(new Vector3(width / 2f, 0f), new Vector2(width + WallThickness, WallThickness));
            CreateWall(new Vector3(width / 2f, height), new Vector2(width + WallThickness, WallThickness));
            CreateWall(new Vector3(0f, height / 2f), new Vector2(WallThickness, height + WallThickness));
            CreateWall(new Vector3(width, height / 2f), new Vector2(WallThickness, height + WallThickness));

            if (blockMax.X >= 0)
                CreateCentreBlock(blockMin, blockMax);

            // Only the round's target: every round deals a new board, so the others never come into play.
            Target target = round.Target;
            Color targetColor = Colors.TargetColor(target);
            Vector3 at = CellCenter(target.Position);
            // The any-robot target glows in its four colours (the renderer colour only sets how strong).
            Color glow = target.Robot.HasValue ? targetColor : Color.white;
            glow.a = 0.55f;
            Sprite glowSprite = target.Robot.HasValue ? ShapeSprites.SoftCircle : ShapeSprites.AnyTargetGlow(Colors.RobotColors);
            _targetGlow = CreateSprite("Target Glow", glowSprite, glow, at, new Vector2(1.5f, 1.5f), TargetGlowOrder);
            _targetGlowFrom = Time.time;
            // Its tile takes on the target's colour.
            Color tint = targetColor;
            tint.a = style.Kind == BoardKind.Wood ? 0.28f : style.Kind == BoardKind.Ink ? 0.22f : 0.16f;
            _targetTile = CreateRounded("Target Tile", 0.08f, tint, at, new Vector2(0.96f, 0.96f), TargetTintOrder);
            Color outline = style.Kind == BoardKind.Wood ? new Color(0.25f, 0.13f, 0.05f)
                : style.Kind == BoardKind.Ink ? BoardStyle.Ink : Color.white;
            _targetTint = tint;
            _targetLine = outline;
            _targetOutline = CreateSprite("Target Outline", ShapeSprites.TargetOutline(target.Robot, OutlineGrow), outline, at,
                Vector2.one * TargetSize * (1f + OutlineGrow), TargetOutlineOrder);
            // The any-robot target draws its four colours instead of the fill.
            _targetSymbol = CreateSprite("Target", target.Robot.HasValue ? ShapeSprites.TargetSymbol(target.Robot) : ShapeSprites.AnyTargetSymbol(Colors.RobotColors),
                target.Robot.HasValue ? targetColor : Color.white, at, Vector2.one * TargetSize, TargetOrder);
            if (!target.Robot.HasValue)
                _anySpin = _targetSymbol;
            for (int i = 0; i < _targetRings.Length; i++)
            {
                _targetRings[i] = CreateSprite("Target Ring", ShapeSprites.Ring(0.05f), target.Robot.HasValue ? targetColor : Colors.RobotColors[i],
                    at, Vector2.one, GhostOrder); // over the walls and the centre block: a whole circle all the way in
                _targetRings[i].enabled = false;
            }

            for (int i = 0; i < _moveDots.Length; i++)
            {
                _moveDots[i] = CreateSprite("Move Dot", ShapeSprites.Circle, Color.white, Vector3.zero, new Vector2(0.34f, 0.34f), GhostOrder);
                _moveDots[i].enabled = false;
            }
            _cometRing = ShapeSprites.CometRing(SelectionWidth);
            _dashedRing = ShapeSprites.DashedRing(0.09f, 18);
            _selectionRing = CreateSprite("Selection", _cometRing, Colors.Selection, Vector3.zero, new Vector2(1f, 1f), SelectionOrder);
            _selectionHead = CreateSprite("Selection Head", ShapeSprites.CometHead(SelectionWidth), Color.white, Vector3.zero, new Vector2(1f, 1f), SelectionHeadOrder);

            foreach (RobotColor color in AllRobots)
                _robots[color] = CreateRobot(color, robots[color], round.Target.Robot == color);
            for (int i = 0; i < _hintTrail.Length; i++)
            {
                _hintTrail[i] = CreateSprite("Hint Trail", ShapeSprites.Circle, Color.white, Vector3.zero, new Vector2(HintTrailDot, HintTrailDot), GhostOrder);
                _hintTrail[i].enabled = false;
            }
            _pickRing = CreateSprite("Pick Ring", ShapeSprites.Ring(0.12f), Color.white, Vector3.zero, Vector2.one, GhostOrder);
            _pickRing.enabled = false;
            ShowRobots(robots, instant: true);
        }

        /// <summary>
        /// Slides robots towards their new cells (or jumps there if <paramref name="instant"/>). A
        /// <paramref name="quiet"/> slide (undo, a replay stepped back) ends without the bump: no thud, dust,
        /// squash or target burst. An instant jump with <paramref name="popIn"/> (a reset) pops the robots that move
        /// in at their new cells, one after another, instead of having them just appear there.
        /// </summary>
        public void ShowRobots(RobotPositions robots, bool instant, bool quiet = false, bool popIn = false)
        {
            _shownRobots = robots;
            int popped = 0;
            foreach (KeyValuePair<RobotColor, RobotVisual> pair in _robots)
            {
                RobotVisual robot = pair.Value;
                // A rewind still playing is cut short, like a slide: the robot is where it was going.
                if (robot.LastRewind != null)
                    FinishRewind(robot);
                // A robot still sliding from the previous move finishes it instantly first; otherwise
                // it would cut diagonally from mid-slide to the new destination.
                robot.Root.localPosition = robot.Destination;
                // A lesson leaves the robots it doesn't use off the board: they aren't drawn.
                robot.Root.gameObject.SetActive(_round == null || _round.Grid.IsInBounds(robots[pair.Key]));

                Vector3 destination = CellCenter(robots[pair.Key]);
                Vector3 delta = destination - robot.Destination;
                // A step back (undo, a replay stepped back) from where this robot last landed rewinds that landing.
                Landing rewind = null;
                if (quiet && !instant && delta != Vector3.zero)
                {
                    if (robot.Landings.Count > 0 && robot.Landings.Peek().At == robot.Destination)
                        rewind = robot.Landings.Pop();
                    else
                        robot.Landings.Clear(); // out of step with the board's history: nothing to rewind
                }
                if (robot.Exploded && rewind == null)
                {
                    // A reset, undo or replay brings a blown-up robot back, popping in where it now stands.
                    robot.Exploded = false;
                    robot.PoppedInAt = Time.time;
                }
                robot.Destination = destination;
                if (instant || delta == Vector3.zero)
                {
                    robot.Moving = false;
                    robot.Root.localPosition = destination;
                    if (instant)
                    {
                        robot.HopAt = robot.WinceAt = robot.SmileUntil = -10f;
                        _shortest = false;
                    }
                    if (popIn)
                        robot.Landings.Clear(); // back at the start: a robot that went in a circle has nothing to rewind either
                    if (instant && delta != Vector3.zero)
                    {
                        robot.Landings.Clear(); // a jump (reset, a new replay) leaves no landings to rewind
                        if (popIn)
                            robot.PoppedInAt = Time.time + PopInStagger * popped++;
                    }
                    continue;
                }
                robot.Moving = true;
                robot.WinceAt = -10f;
                robot.Quiet = quiet;
                robot.Heading = delta.normalized;
                robot.GhostDistance = 0f;
                // A forward slide is recorded for its landing (trail, look before); a step back plays one in reverse.
                robot.Trail = quiet ? null : new List<(ParticleSpec, float)>();
                robot.SlideStartedAt = Time.time;
                robot.Crossed = WorldToCell(robot.Root.localPosition);
                robot.LookAtSlideStart = robot.Look;
                if (rewind != null)
                    StartRewind(robot, rewind);
            }
            LeaveTarget(instant);
        }

        private const float RunGhostSpacing = 1f, RunGhostSeconds = 0.15f;
        private float _ranTo;

        /// <summary>
        /// The board <paramref name="at"/> moves into a replay (2.5 = halfway through the third): a quick run to another move
        /// goes through here, without the landings. <paramref name="path"/>: the positions after each move, the start first.
        /// </summary>
        public void ShowAlong(IReadOnlyList<RobotPositions> path, IReadOnlyList<Move> moves, float at)
        {
            int step = Mathf.Clamp(Mathf.CeilToInt(at), 0, moves.Count);
            _shownRobots = path[step];
            foreach (KeyValuePair<RobotColor, RobotVisual> pair in _robots)
            {
                RobotVisual robot = pair.Value;
                if (robot.LastRewind != null)
                    FinishRewind(robot);
                robot.Exploded = robot.Moving = false;
                robot.PoppedInAt = robot.ImpactTime = robot.HopAt = robot.WinceAt = robot.SmileUntil = -10f;
                Vector3 destination = CellCenter(path[step][pair.Key]);
                if (destination != robot.Destination)
                    robot.Landings.Clear();
                robot.Destination = destination;
                Vector3 now = destination;
                if (step > 0 && moves[step - 1].Robot == pair.Key)
                {
                    Vector3 from = CellCenter(path[step - 1][pair.Key]);
                    now = Vector3.Lerp(from, destination, at - (step - 1));
                    Color ghost = robot.Color;
                    ghost.a = 0.28f;
                    float ran = Mathf.Clamp(_ranTo, step - 1, step);
                    Vector3 last = Vector3.Lerp(from, destination, ran - (step - 1));
                    for (float d = RunGhostSpacing; d < Vector3.Distance(last, now); d += RunGhostSpacing)
                        Spawn(ShapeSprites.Circle, ghost, Vector3.MoveTowards(last, now, d), Vector3.zero, 0.62f, 0.4f, RunGhostSeconds, GhostOrder, "Ghost");
                }
                robot.Root.localPosition = now;
                robot.Look = Vector2.zero;
                for (int i = step - 1; i >= 0; i--)
                {
                    if (moves[i].Robot != pair.Key)
                        continue;
                    GridPos way = new GridPos(0, 0).Step(moves[i].Direction);
                    robot.Look = new Vector2(way.X, way.Y);
                    break;
                }
            }
            _ranTo = at;
            LeaveTarget(instant: true);
        }

        private const float QuickLeaveSeconds = 0.25f, QuickPopSeconds = 0.15f;

        /// <summary>
        /// A quick run is about to leave the solve: the wave rushes back in and the robot pops back up. Returns the seconds
        /// until it may set off (0 = no solve on the board).
        /// </summary>
        public float LeaveSolve()
        {
            float time = Time.time;
            if (float.IsInfinity(_reachedAt) || Viewport.ReducedMotion)
                return 0f;
            if (!float.IsInfinity(_leftAt))
                return Mathf.Clamp(_leftAt + QuickLeaveSeconds - time, 0f, QuickLeaveSeconds);
            (_leftAt, _leaveSpeed) = (time, _reachSeconds / QuickLeaveSeconds);
            foreach (RobotVisual robot in _robots.Values)
                if (robot.Exploded)
                    (robot.Exploded, robot.PoppedInAt) = (false, time + QuickLeaveSeconds - QuickPopSeconds);
            return QuickLeaveSeconds;
        }

        private const float HopSeconds = 0.32f, HopHeight = 0.28f;

        // A solve: the other robots turn to the winner, then hop one after another. Quicker in a replay, which may be
        // followed by the next one at once.
        private const float HopDelay = 0.3f, HopStagger = 0.11f, ReplayHopDelay = 0.15f, ReplayHopStagger = 0.08f;

        private void Cheer(RobotVisual winner, Vector3 at, bool ownSolve, float elapsed = 0f)
        {
            float delay = ownSolve ? HopDelay : ReplayHopDelay, stagger = ownSolve ? HopStagger : ReplayHopStagger;
            int hopped = 0;
            foreach (RobotColor color in AllRobots)
            {
                if (!_robots.TryGetValue(color, out RobotVisual robot) || robot == winner || robot.Exploded || !robot.Root.gameObject.activeSelf)
                    continue;
                float hopDelay = _grand ? Mathf.Max(0f, GrandStagger * Vector3.Distance(at, robot.Destination) - elapsed) : delay + stagger * hopped++;
                _recording?.Watch(robot, elapsed + hopDelay);
                Vector3 towards = (at - robot.Destination).normalized;
                robot.Look = new Vector2(towards.x, towards.y);
                if (_grand)
                    robot.Smile(Time.time + hopDelay);
                if (!Viewport.ReducedMotion)
                {
                    robot.HopAt = Time.time + hopDelay;
                    robot.HopSpeed = 1f;
                    robot.HopBack = false;
                    robot.HopSeconds = _grand ? GrandHopSeconds : HopSeconds;
                }
            }
        }

        /// <summary>A new board: its robots pop in one after another (the board itself just appears). Moves work meanwhile.</summary>
        public void DealIn()
        {
            int popped = 0;
            foreach (RobotColor color in AllRobots)
                if (_robots.TryGetValue(color, out RobotVisual robot) && robot.Root.gameObject.activeSelf)
                    robot.PoppedInAt = Time.time + PopInStagger * popped++;
        }

        /// <param name="picked">The player picked it (not an undo or a replay): it gives a little bounce.</param>
        public void ShowSelection(RobotColor robot, bool picked = false)
        {
            if (picked && _hasSelection && robot != _selected && !Viewport.ReducedMotion && _robots.TryGetValue(robot, out RobotVisual visual))
                visual.PickedAt = Time.time;
            // The note of the tile it stands on, for the player's own picks; replays switch robots silently.
            if (_hasSelection && robot != _selected && (_mode == BoardMode.Practice || _mode == BoardMode.Round)
                && _robots.TryGetValue(robot, out RobotVisual chosen))
                PlayTile(WorldToCell(chosen.Destination), robot, 0.45f, PlayerSettings.MusicalBoard ? 0.5f : 0f);
            _selected = robot;
            _hasSelection = true;
        }

        /// <summary>
        /// Dots where <paramref name="robot"/> would stop moving in each direction (indexed by <see cref="Direction"/>;
        /// null = no dot), or none if <paramref name="stops"/> is null.
        /// </summary>
        public void ShowMovePreview(RobotColor robot, GridPos?[] stops)
        {
            // Neutral and dark (like chess.com's): a robot-coloured dot would look like a target (blue = circle).
            Color color = Style.Wall;
            color.a = 0.3f;
            _hotDot = -1;
            for (int i = 0; i < _moveDots.Length; i++)
            {
                SpriteRenderer dot = _moveDots[i];
                if (dot == null)
                    continue;
                dot.enabled = stops != null && stops[i].HasValue;
                if (!dot.enabled)
                    continue;
                dot.transform.localPosition = CellCenter(stops[i].Value);
                dot.transform.localScale = new Vector3(0.34f, 0.34f, 1f);
                // Except the tutorial's suggested stop, which is the one dot worth looking at.
                bool hot = _hintStop == stops[i] && robot == _hintRobot;
                dot.color = hot ? Colors.RobotColor(robot) : color;
                if (hot)
                    _hotDot = i;
            }
        }

        /// <summary>The tutorial's suggested move (null = none): where <paramref name="robot"/> would stop, <paramref name="stop"/>.</summary>
        public void ShowHint(RobotColor robot, GridPos? stop)
        {
            _hintRobot = robot;
            _hintStop = stop;
        }

        /// <summary>The robot the tutorial asks the player to pick (null = none): rings spread from it.</summary>
        public void ShowPick(RobotColor? robot) => _pick = robot;

        private void AnimatePick(float time)
        {
            RobotVisual robot = null;
            bool show = _pick is RobotColor pick && _robots.TryGetValue(pick, out robot) && !robot.Moving && !robot.Exploded;
            if (_pickRing == null)
                return;
            _pickRing.enabled = show;
            if (!show)
                return;
            float t = time / 1.2f % 1f, size = Mathf.Lerp(0.8f, 1.7f, 1f - (1f - t) * (1f - t));
            Color ring = robot.Color;
            ring.a = 1f - t;
            _pickRing.color = ring;
            _pickRing.transform.localPosition = robot.Destination;
            _pickRing.transform.localScale = new Vector3(size, size, 1f);
        }

        // The suggested stop dot breathes, and dots march from the robot to it.
        private void AnimateHint(float time)
        {
            _robots.TryGetValue(_hintRobot, out RobotVisual robot);
            bool show = _hotDot >= 0 && _hintStop.HasValue && robot != null && !robot.Moving;
            if (show && _moveDots[_hotDot] != null)
            {
                float pulse = 0.34f * (1.05f + 0.22f * Mathf.Sin(time * 5.5f));
                _moveDots[_hotDot].transform.localScale = new Vector3(pulse, pulse, 1f);
            }
            Vector3 from = show ? robot.Destination : Vector3.zero, to = show ? CellCenter(_hintStop.Value) : Vector3.zero;
            float length = Vector3.Distance(from, to);
            Vector3 along = length > 0f ? (to - from) / length : Vector3.zero;
            float phase = time * 0.9f % 1f * HintTrailGap;
            Color tint = show ? Colors.RobotColor(_hintRobot) : Color.clear;
            for (int i = 0; i < _hintTrail.Length; i++)
            {
                SpriteRenderer dot = _hintTrail[i];
                if (dot == null)
                    continue;
                // Leave the robot and the stop dot clear; fade in near the robot, out near the stop.
                float d = 0.45f + phase + i * HintTrailGap;
                dot.enabled = show && d < length - 0.3f;
                if (!dot.enabled)
                    continue;
                dot.transform.localPosition = from + along * d;
                float edge = Mathf.Clamp01(Mathf.Min(d - 0.45f, length - 0.3f - d) / 0.3f);
                tint.a = 0.75f * edge;
                dot.color = tint;
            }
        }

        /// <summary>Colours the frame for what the board is showing (see <see cref="GameTheme.FrameColor"/>).</summary>
        /// <param name="perfect">The replay on the board is the player's own shortest solve.</param>
        public void ShowMode(BoardMode mode, bool perfect = false)
        {
            _mode = mode;
            _perfectReplay = perfect;
            if (_frame != null)
                _frame.color = FrameColor;
        }

        /// <summary>
        /// The frame's colour now. The shortest solve paints it in the wave's colour as the wave gets there, and it stays
        /// until the robot leaves the target.
        /// </summary>
        public Color FrameColor
        {
            get
            {
                Color frame = Colors.FrameColor(_mode, _target);
                bool replay = _mode == BoardMode.PlayerReplay || _mode == BoardMode.ShortestReplay;
                if (replay ? !_perfectReplay : !_grand)
                    return frame;
                Color paint = _waveColor == Colors.RobotColor(RobotColor.Yellow) ? WaveGold : _waveColor;
                return Color.Lerp(frame, paint, Mathf.SmoothStep(0f, 1f, (Reached(Time.time) - FrameFrom) / (FrameFull - FrameFrom)));
            }
        }

        /// <summary>The number on the centre block: moves made, or a replay's so far (0 = blank).</summary>
        public void ShowMoves(int moves)
        {
            if (_counter == null)
                return;
            string text = moves > 0 ? moves.ToString() : "";
            if (_counter.text == text)
                return;
            _counter.text = _counterShadow.text = text;
            _countedAt = Time.time;
        }

        // How far the target has turned into its reached look, 0 to 1.
        private float Reached(float time)
        {
            float reached = Mathf.Clamp01((time - _reachedAt) / _reachSeconds);
            return time < _leftAt ? reached : Mathf.Min(reached, 1f - Mathf.Clamp01((time - _leftAt) * _leaveSpeed / _reachSeconds));
        }

        private void ShowReached(float reached)
        {
            float seconds = reached * _reachSeconds;
            float look = reached > 0f ? seconds + _lookAhead : 0f;
            float faded = 0.5f * Mathf.Clamp01((look - 0.5f) / 0.5f);
            Color tile = _targetTint;
            tile.a *= 1f - faded;
            _targetTile.color = tile;
            _targetOutline.color = Color.Lerp(_targetLine, Style.TileA, faded);
            Color symbol = _target.Robot.HasValue ? Color.Lerp(Colors.TargetColor(_target), Style.TileA, faded) : Color.white;
            if (!_target.Robot.HasValue)
                symbol.a = 1f - faded; // four colours in one sprite: they can only fade by transparency
            _targetSymbol.color = symbol;

            bool waving = reached > 0f && reached < 1f && !Viewport.ReducedMotion;
            if (waving || _waveShown)
            {
                Color[] mix = Colors.RobotColors;
                float stagger = _grand ? GrandStagger : WaveStagger, life = _grand ? GrandTileSeconds : WaveTileSeconds;
                foreach ((SpriteRenderer waveTile, float distance, int mixed) in _wave)
                {
                    float t = (seconds - distance * stagger) / life;
                    waveTile.enabled = waving && (_grand || distance < WaveReach) && t > 0f && t < 1f;
                    if (!waveTile.enabled)
                        continue;
                    // Snaps on, growing into its cell, then fades.
                    float on = Mathf.Clamp01(t / 0.2f), side = 0.96f * Mathf.Lerp(0.55f, 1f, on * (2f - on));
                    Color colour = _target.Robot.HasValue ? _waveColor : mix[mixed];
                    if (colour == mix[(int)RobotColor.Yellow])
                        colour = WaveGold;
                    colour.a = 0.9f * on * Mathf.Clamp01((1f - t) / 0.65f) * (1f - distance / (_grand ? 30f : 8f));
                    waveTile.color = colour;
                    waveTile.size = new Vector2(side, side);
                }
                _waveShown = waving;
            }
            float size = TargetSize * (Viewport.ReducedMotion ? 1f : 1f + 0.35f * Mathf.Sin(Mathf.Clamp01(look / 0.3f) * Mathf.PI));
            _targetSymbol.transform.localScale = new Vector3(size, size, 1f);
            size *= 1f + OutlineGrow;
            _targetOutline.transform.localScale = new Vector3(size, size, 1f);
        }

        // The robot that reached the target is leaving it: its look goes back, with a rewound burst just as that ends.
        private void LeaveTarget(bool instant)
        {
            if (float.IsInfinity(_reachedAt))
                return;
            float from = Time.time, speed = RewindSpeed;
            foreach (KeyValuePair<RobotColor, RobotVisual> pair in _robots)
            {
                if (_target.AcceptsRobot(pair.Key) && WorldToCell(pair.Value.Destination) == _target.Position)
                    return;
                if (pair.Value.Rewinding != null && pair.Value.Rewinding.Celebrated)
                {
                    if (_grand)
                        speed = Mathf.Max(speed, _reachSeconds / (pair.Value.RewindEnd - from));
                    from = Mathf.Max(from, pair.Value.RewindEnd - _reachSeconds / speed);
                }
            }
            if (instant)
                _reachedAt = float.PositiveInfinity;
            else if (float.IsInfinity(_leftAt))
                (_leftAt, _leaveSpeed) = (from, speed);
        }

        /// <summary>Redraws the board in the current <see cref="BoardStyle"/> (the player picked another), keeping where things are.</summary>
        public void Restyle()
        {
            if (_round == null)
                return;
            float glowFrom = _targetGlowFrom, reachedAt = _reachedAt, leftAt = _leftAt; // a new board's intro glow doesn't start over
            var burst = new List<(RobotColor Color, float At)>(); // a winner that burst stays gone
            foreach (KeyValuePair<RobotColor, RobotVisual> pair in _robots)
                if (pair.Value.Exploded && pair.Value.Rewinding == null)
                    burst.Add((pair.Key, pair.Value.ExplodedAt));
            Build(_round, _shownRobots);
            foreach ((RobotColor color, float at) in burst)
                (_robots[color].Exploded, _robots[color].ExplodedAt) = (true, at);
            (_targetGlowFrom, _reachedAt, _leftAt) = (glowFrom, reachedAt, leftAt);
        }

        /// <summary>Re-colours the frame and the board's shadow (the palette changed).</summary>
        public void RefreshFrame()
        {
            ShowMode(_mode, _perfectReplay);
            if (_plateShadow != null)
                _plateShadow.color = PlateShadowColor;
        }

        // The shadow under the board: fainter on light palettes, where the full one reads as a grey slab (Ink: a hard black one).
        private Color PlateShadowColor
        {
            get
            {
                if (Style.Kind == BoardKind.Ink)
                    return new Color(0f, 0f, 0f, Palette.Current.IsLight ? 0.85f : 1f);
                Color shadow = Colors.Shadow;
                if (Palette.Current.IsLight)
                    shadow.a *= 0.4f;
                return shadow;
            }
        }

        private void Update()
        {
            float time = Time.time;
            foreach (KeyValuePair<RobotColor, RobotVisual> pair in _robots)
                AnimateRobot(pair.Key, pair.Value, time);
            AnimateHint(time);
            AnimatePick(time);

            if (_selectionRing != null && _robots.TryGetValue(_selected, out RobotVisual selected))
            {
                // A faint ring with a bright head chasing round it, in a slightly darker shade of the selected robot's colour
                // (Ink: in ink) with a white glint at the head - or, if the player chose it, slowly turning dashes in that
                // colour - with a gap of board around the robot, centred on the piece as drawn (a wooden pawn's edge sits a
                // little low).
                bool ink = Style.Kind == BoardKind.Ink, dashed = PlayerSettings.DashedSelection;
                _selectionRing.sprite = dashed ? _dashedRing : _cometRing;
                _selectionHead.enabled = !dashed;
                var at = selected.Root.localPosition + new Vector3(0f, Style.Kind == BoardKind.Wood ? -0.0225f : 0f);
                float size = (dashed ? (ink ? 1.18f : 1.12f) : (ink ? 1.3f : 1.24f)) * BurstScale(selected, time);
                var turn = Quaternion.Euler(0f, 0f, -(dashed ? DashedTurnSpeed : SelectionTurnSpeed) * time);
                foreach (SpriteRenderer part in new[] { _selectionRing, _selectionHead })
                {
                    part.transform.localPosition = at;
                    part.transform.localScale = new Vector3(size, size, 1f);
                    part.transform.localRotation = turn;
                }
                _selectionRing.color = ink ? BoardStyle.Ink : Color.Lerp(selected.Color, Color.black, 0.15f);
            }
            if (_anySpin != null)
            {
                _anySpin.transform.localRotation = Quaternion.Euler(0f, 0f, -AnyTargetTurnSpeed * time);
                if (_targetGlow != null)
                    _targetGlow.transform.localRotation = _anySpin.transform.localRotation; // its rainbow glow turns with it
            }
            if (_targetGlow != null)
            {
                float pulse = 1f + 0.12f * Mathf.Sin(time * 3f);
                float age = time - _targetGlowFrom, boost = 0f;
                if (age < IntroGlowSeconds)
                {
                    // Beats from 0 up to 1 and back, each a little weaker than the last.
                    float beat = 0.5f - 0.5f * Mathf.Cos(age / IntroGlowSeconds * IntroGlowBeats * 2f * Mathf.PI);
                    boost = beat * Mathf.SmoothStep(0f, 1f, 1f - age / IntroGlowSeconds * 0.6f);
                }
                float size = 1.5f * pulse + 2.6f * boost;
                _targetGlow.transform.localScale = new Vector3(size, size, 1f);
                Color glow = _targetGlow.color;
                float reached = Reached(time);
                glow.a = (0.55f + 0.45f * boost) * (1f - Mathf.Clamp01(reached * _reachSeconds / 0.3f));
                ShowReached(reached);
                _targetGlow.color = glow;
                for (int i = 0; i < _targetRings.Length; i++)
                {
                    float t = (age - RingDelay - RingStagger * i) / RingSeconds;
                    SpriteRenderer ring = _targetRings[i];
                    ring.enabled = t > 0f && t < 1f && reached <= 0f && !Viewport.ReducedMotion;
                    if (!ring.enabled)
                        continue;
                    float ringSize = Mathf.Lerp(4.6f, 0.9f, Mathf.SmoothStep(0f, 1f, t));
                    ring.transform.localScale = new Vector3(ringSize, ringSize, 1f);
                    Color faded = ring.color;
                    faded.a = 0.9f * Mathf.Clamp01(Mathf.Min(t / 0.3f, (1f - t) / 0.25f));
                    ring.color = faded;
                }
            }
            if (_counter != null)
            {
                float pop = Mathf.Clamp01((time - _countedAt) / 0.18f);
                float counterSize = Viewport.ReducedMotion ? 1f : 1f + 0.16f * Mathf.Sin(pop * Mathf.PI);
                if (_counter.text.Length > 2)
                    counterSize *= 2f / _counter.text.Length; // 100 and up still fit the block
                _counter.transform.localScale = _counterShadow.transform.localScale = new Vector3(counterSize, counterSize, 1f);
            }
            ShowRankWave(time);
            PlayMusic(time);
            UpdateParticles(time);
            for (int i = _pendingSounds.Count - 1; i >= 0; i--)
            {
                if (time < _pendingSounds[i].At)
                    continue;
                Play(_pendingSounds[i].Clip, _pendingSounds[i].Volume);
                _pendingSounds.RemoveAt(i);
            }

            // The big burst shakes the board for a moment (rewound: the shake builds up to the moment it started).
            float shake = time < _shakeUntil ? (_shakeUntil - time) / ShakeSeconds
                : time >= _rewindShakeStart && time < _rewindShakeEnd ? (time - _rewindShakeStart) / (_rewindShakeEnd - _rewindShakeStart)
                : 0f;
            if (_content != null)
                _content.localPosition = shake > 0f ? (Vector3)(Random.insideUnitCircle * 0.14f * shake) : Vector3.zero;
        }

        // ---- Robots ----

        private sealed class RobotVisual
        {
            public Transform Root;
            public Transform Body;
            public Transform[] Eyes;
            public Transform[] Pupils;
            // Ink outlines around the eyes (null = none), and the face's layout for the style.
            public Transform[] EyeRims;
            public Vector3[] EyeAt;
            public Vector2 EyeSize, PupilSize, LookShift;
            public SpriteRenderer Halo;
            public Color Color;
            public Vector3 Destination;
            public Vector3 Heading;
            public Vector2 Look;
            public bool Moving;
            // The current slide is a step back (undo): no bump when it stops.
            public bool Quiet;
            public float GhostDistance;
            public float ImpactTime = -10f;
            public float NextBlink;
            // The big burst blows the robot up: it swells and vanishes in the flash, and stays gone until the
            // board moves it again (undo, reset, the next replay), when it pops back in.
            public bool Exploded;
            public float ExplodedAt = -10f;
            public float PoppedInAt = -10f;
            public float PickedAt = -10f;
            public float HopAt = -10f, HopSpeed = 1f, HopSeconds = BoardView.HopSeconds;
            public bool HopBack; // rewound: the last bounce comes first
            // Eyes closed and smiling, over the usual eyes, from one time until the other.
            public GameObject SmileFace;
            public float SmileFrom, SmileUntil = -10f;

            public void Smile(float from) => (SmileFrom, SmileUntil) = (from, from + SmileSeconds);

            // Bumped by another robot: when, which way it was pushed, and whether that's playing backwards.
            public float WinceAt = -10f;
            public Vector3 WinceAlong;
            public bool WinceBack;
            // Its landings so far, newest on top, for rewinding them one by one.
            public readonly Stack<Landing> Landings = new Stack<Landing>();
            // A landing playing backwards before the slide back (the celebration, or just the squash), until RewindEnd
            // (null = none); LastRewind stays until the slide back arrives (its reversed trail is still playing).
            public Landing Rewinding, LastRewind;
            public float RewindEnd, SquashRewindEnd = -10f;
            // Where the eyes looked before the rewound move, restored when the slide back arrives.
            public Vector2? LookAfterRewind;
            // The forward slide being recorded for its landing: trail ghosts (spawn time from the slide's start), the look before.
            public List<(ParticleSpec Spec, float At)> Trail;
            public float SlideStartedAt;
            public GridPos Crossed; // the last tile a slide has played
            public Vector2 LookAtSlideStart;
        }

        private const float SwellSeconds = 0.1f, PopInSeconds = 0.3f, PopInStagger = 0.06f;

        // The robot's overall size around the big burst (1 = normal).
        private static float BurstScale(RobotVisual robot, float time)
        {
            if (robot.Exploded && robot.Rewinding != null)
            {
                // The swell in reverse: gone until the end of the rewind, then back from a little too big.
                float window = SwellSeconds / RewindSpeed;
                float left = robot.RewindEnd - time;
                return left > window ? 0f : 1f + 0.3f * Mathf.Max(0f, left) / window;
            }
            if (robot.Exploded)
            {
                float t = time - robot.ExplodedAt;
                return t < SwellSeconds ? 1f + 0.3f * t / SwellSeconds : 0f;
            }
            float p = (time - robot.PoppedInAt) / PopInSeconds;
            if (p >= 1f)
                return 1f;
            if (p <= 0f)
                return 0f; // waiting for its turn to pop in
            // Back in with a little overshoot (ease-out-back).
            p -= 1f;
            return 1f + 2.70158f * p * p * p + 1.70158f * p * p;
        }

        private static readonly Vector3[] EyeOffsets = { new Vector3(-0.13f, 0.03f), new Vector3(0.13f, 0.03f) };

        // A round piece with a face, in the board style's look: shadow, (halo if it's the target robot), body, eyes.
        private RobotVisual CreateRobot(RobotColor color, GridPos cell, bool isTargetRobot)
        {
            Color fill = Colors.RobotColor(color);
            var robot = new RobotVisual
            {
                Root = new GameObject(color + " Robot").transform,
                Color = fill,
                Destination = CellCenter(cell),
                NextBlink = Time.time + Random.Range(1.5f, 5f),
                EyeAt = EyeOffsets,
                EyeSize = new Vector2(0.22f, 0.25f),
                PupilSize = new Vector2(0.11f, 0.13f),
                LookShift = new Vector2(0.05f, 0.055f),
            };
            robot.Root.SetParent(_content, false);
            robot.Root.localPosition = robot.Destination;

            BoardKind kind = Style.Kind;
            Color ink = BoardStyle.Ink;
            if (kind == BoardKind.Ink)
                CreateSprite("Shadow", ShapeSprites.Circle, ink, new Vector3(0f, -0.08f), new Vector2(0.9f, 0.9f), RobotShadowOrder, robot.Root);
            else
                CreateSprite("Shadow", ShapeSprites.SoftCircle, kind == BoardKind.Paper ? new Color(0.14f, 0.19f, 0.35f, 0.35f) : Colors.Shadow,
                    new Vector3(0.05f, -0.16f), new Vector2(0.95f, 0.6f), RobotShadowOrder, robot.Root);
            if (isTargetRobot)
            {
                Color halo = fill;
                halo.a = 0.5f;
                robot.Halo = CreateSprite("Target Halo", ShapeSprites.SoftCircle, halo, Vector3.zero, new Vector2(1.45f, 1.45f), HaloOrder, robot.Root);
            }

            robot.Body = new GameObject("Body").transform;
            robot.Body.SetParent(robot.Root, false);
            Color pupil = new Color(0.12f, 0.1f, 0.18f);
            switch (kind)
            {
                case BoardKind.Wood:
                    // A painted wooden pawn seen from above: its dark edge (the thickness), the base, a band, a lighter head with the face.
                    CreateSprite("Edge", ShapeSprites.Circle, Color.Lerp(fill, Color.black, 0.35f), new Vector3(0f, -0.045f), new Vector2(0.9f, 0.9f), RimOrder, robot.Body);
                    CreateSprite("Fill", ShapeSprites.Circle, fill, Vector3.zero, new Vector2(0.9f, 0.9f), BodyOrder, robot.Body);
                    CreateSprite("Band", ShapeSprites.Circle, Color.Lerp(fill, Color.black, 0.2f), new Vector3(0f, 0.03f), new Vector2(0.7f, 0.7f), BandOrder, robot.Body);
                    CreateSprite("Head", ShapeSprites.Circle, Color.Lerp(fill, Color.white, 0.18f), new Vector3(0f, 0.03f), new Vector2(0.6f, 0.6f), HeadOrder, robot.Body);
                    robot.EyeAt = new[] { new Vector3(-0.115f, 0.05f), new Vector3(0.115f, 0.05f) };
                    robot.EyeSize = new Vector2(0.2f, 0.235f);
                    robot.PupilSize = new Vector2(0.1f, 0.12f);
                    robot.LookShift = new Vector2(0.045f, 0.05f);
                    pupil = new Color(0.16f, 0.09f, 0.03f);
                    break;
                case BoardKind.Ink:
                    // Flat colour in a thick ink outline, shaded along the bottom, on a hard ink shadow (the Toybox buttons' look).
                    CreateSprite("Rim", ShapeSprites.Circle, ink, Vector3.zero, new Vector2(0.9f, 0.9f), RimOrder, robot.Body);
                    CreateSprite("Shade", ShapeSprites.Circle, Color.Lerp(fill, Color.black, 0.22f), Vector3.zero, new Vector2(0.76f, 0.76f), BodyOrder, robot.Body);
                    CreateSprite("Fill", ShapeSprites.Circle, fill, new Vector3(0f, 0.035f), new Vector2(0.7f, 0.7f), BodyTopOrder, robot.Body);
                    robot.EyeRims = new Transform[2];
                    pupil = ink;
                    break;
                default:
                    // A sticker: the colour inside a white border.
                    CreateSprite("Rim", ShapeSprites.Circle, Color.white, Vector3.zero, new Vector2(0.9f, 0.9f), RimOrder, robot.Body);
                    CreateSprite("Fill", ShapeSprites.Circle, fill, Vector3.zero, new Vector2(0.72f, 0.72f), BodyOrder, robot.Body);
                    pupil = Style.Wall;
                    break;
            }

            robot.Eyes = new Transform[2];
            robot.Pupils = new Transform[2];
            for (int i = 0; i < 2; i++)
            {
                if (robot.EyeRims != null)
                    robot.EyeRims[i] = CreateSprite("Eye Rim", ShapeSprites.Circle, ink, robot.EyeAt[i], robot.EyeSize, EyeRimOrder, robot.Body).transform;
                robot.Eyes[i] = CreateSprite("Eye", ShapeSprites.Circle, Color.white, robot.EyeAt[i], robot.EyeSize, EyeOrder, robot.Body).transform;
                robot.Pupils[i] = CreateSprite("Pupil", ShapeSprites.Circle, pupil, robot.EyeAt[i], robot.PupilSize, PupilOrder, robot.Body).transform;
            }
            robot.SmileFace = new GameObject("Smile");
            robot.SmileFace.transform.SetParent(robot.Body, false);
            for (int i = 0; i < 2; i++)
                CreateSprite("Eye", ShapeSprites.Arch, pupil, robot.EyeAt[i], new Vector2(0.2f, 0.2f), PupilOrder, robot.SmileFace.transform);
            CreateSprite("Mouth", ShapeSprites.Arch, pupil, new Vector3(0f, robot.EyeAt[0].y - 0.15f), new Vector2(0.22f, 0.22f), PupilOrder, robot.SmileFace.transform)
                .transform.localRotation = Quaternion.Euler(0f, 0f, 180f);
            robot.SmileFace.SetActive(false);
            return robot;
        }

        private const float PickSeconds = 0.18f;

        private void AnimateRobot(RobotColor color, RobotVisual robot, float time)
        {
            Vector3 along = robot.Heading;
            float stretch = 0f;
            if (robot.Rewinding != null && time >= robot.RewindEnd)
            {
                // The celebration has played backwards: whole again, now slide back.
                StopWatching(robot.Rewinding);
                robot.Rewinding = null;
                robot.Exploded = false;
                robot.Moving = robot.Root.localPosition != robot.Destination;
            }
            if (robot.Moving)
            {
                Vector3 from = robot.Root.localPosition;
                float speed = _slideSpeed * (robot.LastRewind != null ? RewindSlideSpeed : 1f);
                Vector3 to = Vector3.MoveTowards(from, robot.Destination, speed * Time.deltaTime);
                SpawnGhosts(robot, from, to);
                robot.Root.localPosition = to;
                CrossTiles(color, robot, to);
                // Rewound, the robot keeps looking the way it went (a true rewind is a moonwalk) until it is back.
                if (robot.LastRewind == null)
                    robot.Look = new Vector2(along.x, along.y);
                stretch = 0.12f;
                if (to == robot.Destination)
                {
                    robot.Moving = false;
                    if (!robot.Quiet)
                    {
                        robot.ImpactTime = time;
                        // Record what the landing sets off, so it can be rewound.
                        var landing = new Landing { At = robot.Destination, Robot = color, LandedAt = time };
                        _recording = landing;
                        _celebrated = false;
                        Impact(color, robot);
                        _recording = null;
                        landing.Celebrated = _celebrated;
                        landing.Exploded = robot.Exploded;
                        landing.Trail = robot.Trail;
                        landing.SlideSeconds = time - robot.SlideStartedAt;
                        landing.LookBefore = robot.LookAtSlideStart;
                        robot.Trail = null;
                        robot.Landings.Push(landing);
                    }
                    else if (robot.LastRewind != null)
                    {
                        // Back where the rewound move started: the eyes look where they did before it.
                        if (robot.LookAfterRewind.HasValue)
                            robot.Look = robot.LookAfterRewind.Value;
                        robot.LookAfterRewind = null;
                        robot.LastRewind = null;
                        if (!PlayerSettings.MusicalBoard)
                            PlayTile(WorldToCell(robot.Destination), color, SoftNote, 0f);
                    }
                }
            }
            else
            {
                // Squash against the wall, then a little wobble back (rewound: the wobble backwards, before the slide back).
                float t = time < robot.SquashRewindEnd ? (robot.SquashRewindEnd - time) * RewindSpeed / 0.25f
                    : (time - robot.ImpactTime) / 0.25f;
                if (t < 1f)
                    stretch = -0.3f * Mathf.Sin(t * Mathf.PI * 1.5f) * (1f - t);
            }
            float burst = BurstScale(robot, time);
            // Picked: pressed down, then up past its height, like a soft button. A move cuts it short.
            float picked = (time - robot.PickedAt) / PickSeconds;
            float press = picked > 0f && picked < 1f && !robot.Moving ? 0.2f * Mathf.Sin(picked * 2f * Mathf.PI) * (1f - 0.5f * picked) : 0f;
            robot.Root.localScale = new Vector3(burst * (1f + 0.6f * press), burst * (1f - press), 1f);
            float alongScale = 1f + stretch, acrossScale = 1f - stretch * 0.7f;
            robot.Body.localScale = Mathf.Abs(along.x) > 0.5f
                ? new Vector3(alongScale, acrossScale, 1f)
                : new Vector3(acrossScale, alongScale, 1f);
            // A hop: the body lifts off its shadow and lands.
            float hop = (time - robot.HopAt) * robot.HopSpeed / robot.HopSeconds;
            float wince = Wince(robot, time);
            robot.Body.localPosition = (hop > 0f && hop < 1f ? new Vector3(0f, HopLift(robot, hop), 0f) : Vector3.zero)
                + (Viewport.ReducedMotion ? Vector3.zero : robot.WinceAlong * (WinceNudge * wince));

            if (robot.Halo != null)
            {
                Color halo = robot.Halo.color;
                halo.a = 0.4f + 0.15f * Mathf.Sin(time * 2.5f);
                robot.Halo.color = halo;
            }

            bool smiling = time >= robot.SmileFrom && time < robot.SmileUntil;
            if (robot.SmileFace.activeSelf != smiling)
            {
                robot.SmileFace.SetActive(smiling);
                foreach (Transform[] parts in new[] { robot.Eyes, robot.Pupils, robot.EyeRims })
                    for (int i = 0; parts != null && i < 2; i++)
                        parts[i].gameObject.SetActive(!smiling);
            }

            // Eyes look the way the robot last moved, and blink now and then.
            bool blinking = time > robot.NextBlink;
            if (time > robot.NextBlink + 0.12f)
                robot.NextBlink = time + Random.Range(2.5f, 6f);
            float shut = blinking ? 1f : Mathf.Clamp01(wince * 2f);
            float eyeHeight = robot.EyeSize.y * Mathf.Lerp(1f, 0.12f, shut);
            for (int i = 0; i < 2; i++)
            {
                robot.Eyes[i].localScale = new Vector3(robot.EyeSize.x, eyeHeight, 1f);
                robot.Pupils[i].localScale = new Vector3(robot.PupilSize.x, robot.PupilSize.y * Mathf.Lerp(1f, 0.08f, shut), 1f);
                robot.Pupils[i].localPosition = robot.EyeAt[i] + new Vector3(robot.Look.x * robot.LookShift.x, robot.Look.y * robot.LookShift.y);
                if (robot.EyeRims != null)
                    robot.EyeRims[i].localScale = new Vector3(robot.EyeSize.x + EyeRimGrow, eyeHeight + EyeRimGrow, 1f);
            }
        }

        // Faint copies left along the slide, so fast moves read as motion instead of a jump.
        private void SpawnGhosts(RobotVisual robot, Vector3 from, Vector3 to)
        {
            if (PlayerSettings.MusicalBoard)
                return; // the tiles it plays light up instead (CrossTiles)
            if (robot.Quiet && robot.LastRewind?.Trail != null)
                return; // sliding back over a recorded trail: it plays in reverse instead (StartRewind)
            const float spacing = 0.35f;
            float distance = Vector3.Distance(from, to);
            robot.GhostDistance += distance;
            while (robot.GhostDistance >= spacing)
            {
                robot.GhostDistance -= spacing;
                Vector3 at = to - robot.Heading * robot.GhostDistance;
                Color ghost = robot.Color;
                ghost.a = 0.28f;
                ParticleSpec spec = Spawn(ShapeSprites.Circle, ghost, at, Vector3.zero, 0.62f, 0.4f, 0.2f, GhostOrder, "Ghost");
                robot.Trail?.Add((spec, Time.time - robot.SlideStartedAt));
            }
        }

        private void Impact(RobotColor color, RobotVisual robot)
        {
            Vector3 contact = robot.Destination + robot.Heading * 0.3f;
            Vector3 side = new Vector3(-robot.Heading.y, robot.Heading.x);
            for (int i = 0; i < 6; i++)
            {
                float spread = (i % 2 == 0 ? 1f : -1f) * Random.Range(0.8f, 1.8f);
                Vector3 velocity = side * spread - robot.Heading * Random.Range(0.3f, 0.8f);
                Spawn(ShapeSprites.SoftCircle, Colors.Dust, contact + side * spread * 0.08f, velocity, 0.3f, 0.6f, 0.4f, EffectOrder);
            }
            if (PlayerSettings.MusicalBoard)
            {
                PlayTile(WorldToCell(robot.Destination), color, 0.8f, 0.9f);
                Play(BoardSounds.Thud, 0.25f);
            }
            else
            {
                Play(BoardSounds.Thud, 0.8f);
                PlayTile(WorldToCell(robot.Destination), color, SoftNote, 0f);
            }
            Bump(robot);

            if (WorldToCell(robot.Destination) == _target.Position && _target.AcceptsRobot(color))
                Celebrate(robot, _target.Robot.HasValue ? Colors.TargetColor(_target) : robot.Color); // any-robot: the robot's own colour
        }

        private const float WinceSeconds = 0.28f, WinceNudge = 0.09f;

        // The robot that stopped this one squeezes its eyes shut and gives a little.
        private void Bump(RobotVisual robot)
        {
            Vector3 heading = robot.Heading;
            Walls side = heading.x > 0.5f ? Walls.East : heading.x < -0.5f ? Walls.West : heading.y > 0.5f ? Walls.North : Walls.South;
            if (_round == null || (_round.Grid.GetWalls(WorldToCell(robot.Destination)) & side) != 0)
                return; // a wall stopped it
            GridPos next = WorldToCell(robot.Destination + heading);
            foreach (KeyValuePair<RobotColor, RobotVisual> pair in _robots)
            {
                RobotVisual other = pair.Value;
                if (other == robot || other.Exploded || !other.Root.gameObject.activeSelf || WorldToCell(other.Destination) != next)
                    continue;
                other.WinceAt = Time.time;
                other.WinceAlong = heading;
                other.WinceBack = false;
                if (_recording != null)
                    _recording.Bumped = other;
                if (PlayerSettings.MusicalBoard)
                    PlayTile(next, pair.Key, 0.4f, 0.5f); // it answers with its own note
            }
        }

        // How hard it's wincing, 0 to 1: at once, then easing off (rewound: the other way round).
        private static float Wince(RobotVisual robot, float time)
        {
            float t = (time - robot.WinceAt) * (robot.WinceBack ? RewindSpeed : 1f) / WinceSeconds;
            if (t <= 0f || t >= 1f)
                return 0f;
            return Mathf.Sin(Mathf.PI * Mathf.Sqrt(robot.WinceBack ? 1f - t : t));
        }

        // How high a hop is at this point of it, 0 to 1; the shortest solve's is a big one, then a small one.
        private static float HopLift(RobotVisual robot, float hop)
        {
            if (robot.HopBack)
                hop = 1f - hop;
            if (robot.HopSeconds <= HopSeconds)
                return HopHeight * Mathf.Sin(hop * Mathf.PI);
            return (hop < 0.5f ? 0.5f : HopHeight) * Mathf.Abs(Mathf.Sin(hop * 2f * Mathf.PI));
        }

        /// <summary>When the board is done celebrating the solve on it; 0 = there's none (yet).</summary>
        public float CelebrationEnds => float.IsInfinity(_reachedAt) ? 0f : _reachedAt + _reachSeconds;

        /// <summary>When the frame is fully painted and only the last tiles still fade; 0 = no celebration (yet).</summary>
        public float FramePainted => float.IsInfinity(_reachedAt) ? 0f : _reachedAt + _reachSeconds * FrameFull;

        private float FromMiddle(Vector3 at) => Vector2.Distance(at, new Vector2(_round.Grid.Width, _round.Grid.Height) / 2f);

        /// <summary>A new rank: each wave is one or more bands of colour, and the robots smile and hop with the last one.</summary>
        public void PlayRankWave(Color[][] waves)
        {
            _rankWaves = waves;
            _rankWaveAt = Time.time;
            foreach (RobotVisual robot in _robots.Values)
            {
                if (robot.Exploded || !robot.Root.gameObject.activeSelf)
                    continue;
                float hopAt = Time.time + RankWaveGap * (waves.Length - 1) + RankWaveStagger * FromMiddle(robot.Destination);
                robot.Smile(hopAt);
                (robot.HopAt, robot.HopSpeed, robot.HopSeconds, robot.HopBack) = (hopAt, 1f, GrandHopSeconds, false);
            }
            Play(BoardSounds.Boom, 0.5f);
        }

        public void PlayNote(int note, RobotColor robot, float volume) => Play(BoardSounds.Note(note, robot), volume);

        private void ShowRankWave(float time)
        {
            if (_rankWaves == null)
                return;
            bool going = false;
            foreach ((SpriteRenderer tile, _, _) in _wave)
            {
                float distance = FromMiddle(tile.transform.localPosition);
                tile.enabled = false;
                for (int i = 0; i < _rankWaves.Length; i++)
                {
                    float t = (time - _rankWaveAt - RankWaveGap * i - RankWaveStagger * distance) / RankTileSeconds;
                    going |= t < 1f;
                    if (t <= 0f || t >= 1f)
                        continue;
                    float on = Mathf.Clamp01(t / 0.2f), side = 0.96f * Mathf.Lerp(0.55f, 1f, on * (2f - on));
                    Color colour = _rankWaves[i][(int)(distance / RankBand) % _rankWaves[i].Length];
                    if (colour == Colors.RobotColor(RobotColor.Yellow))
                        colour = WaveGold;
                    colour.a = 0.88f * on * Mathf.Clamp01((1f - t) / 0.65f);
                    tile.color = colour;
                    tile.size = new Vector2(side, side);
                    tile.enabled = true;
                }
            }
            if (!going)
                _rankWaves = null;
        }

        private float GrandSeconds()
        {
            float seconds = ReachSeconds;
            foreach ((_, float distance, _) in _wave)
                seconds = Mathf.Max(seconds, distance * GrandStagger + GrandTileSeconds);
            return seconds;
        }

        /// <summary>
        /// The server says the solve on the board is the shortest. Usually that's while the robot still slides in; after it
        /// landed, the normal wave carries on from where it is as the big one.
        /// </summary>
        public void ConfirmShortest()
        {
            if (float.IsInfinity(_reachedAt))
            {
                _shortest = true;
                return;
            }
            if (_grand || !float.IsInfinity(_leftAt))
                return;
            foreach (KeyValuePair<RobotColor, RobotVisual> pair in _robots)
            {
                RobotVisual winner = pair.Value;
                if (!_target.AcceptsRobot(pair.Key) || WorldToCell(winner.Destination) != _target.Position)
                    continue;
                _grand = true;
                _reachSeconds = GrandSeconds();
                float elapsed = Mathf.Min((Time.time - _reachedAt) / WaveStagger, WaveReach) * GrandStagger;
                _lookAhead = Time.time - _reachedAt - elapsed;
                _reachedAt = Time.time - elapsed;
                if (winner.Landings.Count > 0)
                {
                    _recording = winner.Landings.Peek();
                    _recording.Grand = true;
                }
                winner.Smile(Time.time);
                Cheer(winner, winner.Destination, true, elapsed);
                _recording = null;
                PlayTune(winner.Landings.Count > 0 ? winner.Landings.Peek() : null);
                return;
            }
        }

        private void Celebrate(RobotVisual robot, Color color)
        {
            Vector3 at = robot.Destination;
            if (_notShorter)
            {
                _notShorter = _shortest = false;
                Spawn(ShapeSprites.Ring(0.12f), Colors.MutedText, at, Vector3.zero, 0.9f, 1.6f, 0.35f, EffectOrder);
                Play(BoardSounds.NotShorter, 0.8f);
                return;
            }
            _celebrated = true;
            _grand = _shortest;
            _shortest = false;
            _reachSeconds = ReachSeconds;
            if (_grand)
            {
                _reachSeconds = GrandSeconds();
                _recording.Grand = true;
                robot.Smile(Time.time);
            }
            _reachedAt = Time.time;
            _lookAhead = 0f;
            _waveColor = color;
            _leftAt = float.PositiveInfinity;
            bool ownSolve = _mode == BoardMode.Practice || _mode == BoardMode.Round;
            Cheer(robot, at, ownSolve);
            if (PlayerSettings.BigBurst)
            {
                // Replays too (with the boom); the success chime is only for the player's own solve.
                Explode(at, color, ownSolve);
                robot.Exploded = true;
                robot.ExplodedAt = Time.time;
                return;
            }
            // An expanding ring, then stars and sparks flying out from the robot's edge.
            Spawn(ShapeSprites.Ring(0.12f), color, at, Vector3.zero, 0.9f, 2.8f, 0.5f, EffectOrder);
            Color light = Color.Lerp(color, Color.white, 0.35f);
            Sprite star = ShapeSprites.TargetSymbol(RobotColor.Yellow);
            for (int i = 0; i < 18; i++)
            {
                float angle = i / 18f * Mathf.PI * 2f + Random.Range(-0.15f, 0.15f);
                var direction = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle));
                bool spark = i % 3 == 0;
                Spawn(spark ? ShapeSprites.Circle : star, spark ? Color.white : light, at + direction * 0.4f,
                    direction * Random.Range(4.5f, 7.5f), spark ? 0.14f : 0.32f, 0.04f, Random.Range(0.55f, 0.85f), EffectOrder);
            }
            // Only for the player's own solve; replays (theirs or the shortest) just show the burst.
            if (_mode == BoardMode.Practice || _mode == BoardMode.Round)
                PlayWin();
        }

        // Unless turned off (PlayerSettings.BigBurst), reaching the target (own solve or a replay): a flash, two
        // shockwaves, a shower of stars, sparks and confetti in the robots' colours, smoke, a boom and a short shake.
        private void Explode(Vector3 at, Color color, bool ownSolve)
        {
            Color light = Color.Lerp(color, Color.white, 0.35f);
            Spawn(ShapeSprites.SoftCircle, new Color(1f, 1f, 1f, 0.9f), at, Vector3.zero, 0.8f, 4.5f, 0.35f, EffectOrder);
            Spawn(ShapeSprites.Ring(0.1f), color, at, Vector3.zero, 0.9f, 6f, 0.6f, EffectOrder);
            Spawn(ShapeSprites.Ring(0.06f), light, at, Vector3.zero, 0.6f, 9f, 0.85f, EffectOrder);

            Sprite star = ShapeSprites.TargetSymbol(RobotColor.Yellow);
            for (int i = 0; i < 44; i++)
            {
                float angle = Random.Range(0f, Mathf.PI * 2f);
                var direction = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle));
                int kind = i % 4;
                Sprite sprite = kind == 0 ? ShapeSprites.Circle : star;
                Color piece = kind == 0 ? Color.white : kind == 1 ? color : kind == 2 ? light : Colors.RobotColor(AllRobots[i / 4 % 4]);
                float size = kind == 0 ? 0.16f : Random.Range(0.28f, 0.5f);
                Spawn(sprite, piece, at + direction * 0.3f, direction * Random.Range(6f, 15f), size, 0.04f,
                    Random.Range(0.6f, 1.1f), EffectOrder);
            }
            for (int i = 0; i < 10; i++)
            {
                Vector3 drift = Random.insideUnitCircle * 2.2f;
                Spawn(ShapeSprites.SoftCircle, Colors.Dust, at + drift * 0.15f, drift, 0.6f, 1.8f, Random.Range(0.7f, 1f), EffectOrder);
            }
            _shakeUntil = Time.time + ShakeSeconds;
            if (ownSolve)
                PlayWin();
            Play(BoardSounds.Boom, ownSolve ? 0.35f : 0.8f); // softer under the tune
        }

        // ---- The board as an instrument: a solve's tune, and with PlayerSettings.MusicalBoard every move ----

        private const float SoftNote = 0.22f; // under a landing's thud
        private const float LitSeconds = 0.5f;
        // Tiles lit by the note they just played, and the notes still to come after a solve.
        private readonly List<(SpriteRenderer Tile, float At, Color Color)> _lit = new List<(SpriteRenderer, float, Color)>();
        private readonly List<(float At, GridPos Cell, int Above, RobotColor Robot, Landing Landing)> _tune =
            new List<(float, GridPos, int, RobotColor, Landing)>();

        // A slide plays the tiles it passes, like a stick along a xylophone; sliding back plays them the other way.
        private void CrossTiles(RobotColor color, RobotVisual robot, Vector3 at)
        {
            GridPos cell = WorldToCell(at), end = WorldToCell(robot.Destination);
            int stepX = Mathf.RoundToInt(robot.Heading.x), stepY = Mathf.RoundToInt(robot.Heading.y);
            if (!PlayerSettings.MusicalBoard || Mathf.Abs(stepX) + Mathf.Abs(stepY) != 1)
                return;
            for (int tiles = _round.Grid.Width; tiles > 0 && robot.Crossed != cell; tiles--)
            {
                int before = BoardScale.Note(robot.Crossed, _target.Position);
                robot.Crossed = new GridPos(robot.Crossed.X + stepX, robot.Crossed.Y + stepY);
                if (robot.Crossed == end && !robot.Quiet)
                    return; // the landing plays this one
                bool newNote = BoardScale.Note(robot.Crossed, _target.Position) != before;
                PlayTile(robot.Crossed, color, newNote ? 0.28f : 0f, 0.7f);
            }
        }

        private void PlayTile(GridPos cell, RobotColor robot, float volume, float light, int above = 0)
        {
            if (volume > 0f)
                Play(BoardSounds.Note(Mathf.Min(BoardScale.Note(cell, _target.Position) + above, BoardScale.Highest), robot), volume);
            if (light <= 0f)
                return;
            Color colour = robot == RobotColor.Yellow ? WaveGold : Colors.RobotColor(robot);
            colour.a = light;
            _lit.Add((CreateRounded("Lit", 0.03f, colour, CellCenter(cell), new Vector2(0.96f, 0.96f), BlockShadowOrder), Time.time, colour));
        }

        // The player's own solve: the home note rings on, or for the shortest their whole tune comes back.
        private void PlayWin()
        {
            if (_grand)
            {
                PlayTune(_recording);
                return;
            }
            if (!PlayerSettings.MusicalBoard) // else the landing has just played it
                _tune.Add((Time.time, _target.Position, 0, _recording.Robot, _recording));
            AddChord(Time.time + 0.08f, _recording);
        }

        private const float TuneDelay = 0.35f, TuneGap = 0.17f, TuneSeconds = 1.6f;

        private void PlayTune(Landing solve)
        {
            _tune.Clear();
            var landings = new List<Landing>();
            foreach (RobotVisual robot in _robots.Values)
                landings.AddRange(robot.Landings);
            if (solve != null && !landings.Contains(solve))
                landings.Add(solve); // still being recorded
            landings.Sort((a, b) => a.LandedAt.CompareTo(b.LandedAt));
            float at = Time.time + TuneDelay, gap = Mathf.Min(TuneGap, TuneSeconds / Mathf.Max(1, landings.Count));
            foreach (Landing landing in landings)
            {
                _tune.Add((at, WorldToCell(landing.At), 0, landing.Robot, solve));
                at += gap;
            }
            AddChord(at, solve);
        }

        // Up from the home note: the fifth, the octave, the third above it.
        private void AddChord(float at, Landing solve)
        {
            RobotColor robot = solve != null ? solve.Robot : _selected;
            // A home note near the top has no room above it: the same chord an octave down.
            int down = BoardScale.Note(_target.Position, _target.Position) + 7 > BoardScale.Highest ? -5 : 0;
            _tune.Add((at, _target.Position, 3 + down, robot, solve));
            _tune.Add((at + 0.08f, _target.Position, 5 + down, robot, solve));
            _tune.Add((at + 0.16f, _target.Position, 7 + down, robot, solve));
        }

        private void PlayMusic(float time)
        {
            BoardSounds.WarmNotes();
            for (int i = 0; i < _tune.Count; i++)
            {
                if (time < _tune[i].At)
                    continue;
                (_, GridPos cell, int above, RobotColor robot, _) = _tune[i];
                _tune.RemoveAt(i--);
                PlayTile(cell, robot, 0.6f, above == 0 ? 0.95f : 0f, above);
            }
            for (int i = _lit.Count - 1; i >= 0; i--)
            {
                (SpriteRenderer tile, float at, Color colour) = _lit[i];
                float t = (time - at) / LitSeconds;
                if (t >= 1f)
                {
                    Destroy(tile.gameObject);
                    _lit.RemoveAt(i);
                    continue;
                }
                // Like the solve's wave: snaps on, growing into its cell, then fades.
                float on = Viewport.ReducedMotion ? 1f : Mathf.Clamp01(t / 0.2f), side = 0.96f * Mathf.Lerp(0.55f, 1f, on * (2f - on));
                colour.a *= on * Mathf.Clamp01((1f - t) / 0.65f);
                tile.color = colour;
                tile.size = new Vector2(side, side);
            }
        }

        /// <summary>A countdown second (3, 2, 1).</summary>
        public void PlayTick() => Play(BoardSounds.Tick, 0.6f);

        /// <summary>The board arrived after a countdown.</summary>
        public void PlayStart() => Play(BoardSounds.Start, 0.45f);

        // ---- Short-lived effect sprites ----

        // One effect sprite as spawned: enough to play it again, forwards or backwards.
        private sealed class ParticleSpec
        {
            public Sprite Sprite;
            public Color Color;
            public Vector3 Start, Velocity;
            public float StartSize, EndSize, Life;
            public int Order;
            public string Name;
        }

        private sealed class Particle
        {
            public SpriteRenderer Renderer;
            public ParticleSpec Spec;
            // Shown from Born (hidden before: a rewound trail ghost waits for the robot), starting at StartAge.
            public float Born, StartAge;
            // Played backwards towards age 0, Speed times as fast (an undone landing's rewind).
            public bool Reverse;
            public float Speed = 1f;
            // The landing it belongs to (if any), so a rewind can take over from it.
            public Landing Landing;
        }

        // Everything a robot's landing set off (dust, a celebration), kept per robot so undo / a replay stepped back can
        // play it backwards (RobotVisual.Landings).
        private sealed class Landing
        {
            public Vector3 At;
            public readonly List<ParticleSpec> Specs = new List<ParticleSpec>();
            // It reached the target with a celebration (rewound before the robot slides back), and blew the robot up.
            public bool Celebrated, Exploded, Grand;
            public RobotColor Robot;
            public float LandedAt;
            // The slide that led here: its trail ghosts, how long it took, and where the robot looked before it.
            public List<(ParticleSpec Spec, float At)> Trail;
            public float SlideSeconds;
            public Vector2 LookBefore;
            // The robots that turned to watch the win, where they looked before it, and when they hopped after it.
            public readonly List<(RobotVisual Robot, Vector2 Look, float HopDelay)> Watched = new List<(RobotVisual, Vector2, float)>();

            // A solve confirmed as the shortest after it landed cheers again: only the hop's time changes.
            public void Watch(RobotVisual robot, float hopDelay)
            {
                int at = Watched.FindIndex(watched => watched.Robot == robot);
                if (at < 0)
                    Watched.Add((robot, robot.Look, hopDelay));
                else
                    Watched[at] = (robot, Watched[at].Look, hopDelay);
            }

            // The robot it bumped into (null = none).
            public RobotVisual Bumped;
            // The sounds it played (thud, success, boom), played reversed when it's rewound.
            public readonly List<(AudioClip Clip, float Volume)> Sounds = new List<(AudioClip, float)>();
        }

        // The landing being recorded (set around Impact), or null.
        private Landing _recording;
        // Reversed landing sounds scheduled to end as the robot sets off back (dropped if the rewind is cut short).
        private readonly List<(float At, AudioClip Clip, float Volume, Landing Landing)> _pendingSounds =
            new List<(float, AudioClip, float, Landing)>();
        private bool _celebrated;
        private const float RewindSpeed = 1.6f;
        // The shortest solve's wave, hops and smiles take over twice as long as a normal burst: they rewind faster to fit.
        private const float GrandRewindSeconds = 1.15f;
        private float _leaveSpeed = RewindSpeed;
        // The slide back (and its reversed trail) relative to a normal slide; 1 = as fast as the move it undoes.
        private const float RewindSlideSpeed = 1f;
        private float _rewindShakeStart = -10f, _rewindShakeEnd = -10f;

        // Drag: speed falls to 4% per second, so a particle starting at v has moved v * Drift(age) after age seconds
        // (the exact distance, so the same particle can be placed at any age - which a rewind needs).
        private static readonly float DragRate = -Mathf.Log(0.04f);
        private static float Drift(float age) => (1f - Mathf.Exp(-DragRate * age)) / DragRate;

        private ParticleSpec Spawn(Sprite sprite, Color color, Vector3 at, Vector3 velocity, float startSize, float endSize, float life, int order,
            string name = "Effect")
        {
            var spec = new ParticleSpec
            {
                Sprite = sprite, Color = color, Start = at, Velocity = velocity,
                StartSize = startSize, EndSize = endSize, Life = life, Order = order, Name = name,
            };
            _recording?.Specs.Add(spec);
            AddParticle(spec, reverse: false, 1f, _recording);
            return spec;
        }

        private void AddParticle(ParticleSpec spec, bool reverse, float speed, Landing landing, float delay = 0f, float? startAge = null)
        {
            SpriteRenderer renderer = CreateSprite(spec.Name, spec.Sprite, spec.Color, spec.Start,
                new Vector2(spec.StartSize, spec.StartSize), spec.Order);
            var particle = new Particle
            {
                Renderer = renderer, Spec = spec, Born = Time.time + delay, StartAge = startAge ?? (reverse ? spec.Life : 0f),
                Reverse = reverse, Speed = speed, Landing = landing,
            };
            _particles.Add(particle);
            renderer.enabled = delay <= 0f;
            PlaceParticle(particle, particle.StartAge);
        }

        private void UpdateParticles(float time)
        {
            for (int i = _particles.Count - 1; i >= 0; i--)
            {
                Particle p = _particles[i];
                if (p.Renderer == null)
                {
                    RemoveParticle(i);
                    continue;
                }
                if (time < p.Born)
                    continue; // not yet
                p.Renderer.enabled = true;
                float elapsed = (time - p.Born) * p.Speed;
                float age = p.Reverse ? p.StartAge - elapsed : p.StartAge + elapsed;
                if (p.Reverse ? age <= 0f : age >= p.Spec.Life)
                {
                    RemoveParticle(i);
                    continue;
                }
                PlaceParticle(p, age);
            }
        }

        private static void PlaceParticle(Particle p, float age)
        {
            ParticleSpec s = p.Spec;
            float t = Mathf.Clamp01(age / s.Life);
            Transform tr = p.Renderer.transform;
            tr.localPosition = s.Start + s.Velocity * Drift(age);
            float size = Mathf.Lerp(s.StartSize, s.EndSize, t);
            tr.localScale = new Vector3(size, size, 1f);
            Color c = s.Color;
            c.a *= 1f - t * t;
            p.Renderer.color = c;
        }

        private void RemoveParticle(int index)
        {
            if (_particles[index].Renderer != null)
                Destroy(_particles[index].Renderer.gameObject);
            _particles.RemoveAt(index);
        }

        private void RemoveParticles(Landing landing, bool reverse)
        {
            for (int i = _particles.Count - 1; i >= 0; i--)
                if (_particles[i].Landing == landing && _particles[i].Reverse == reverse)
                    RemoveParticle(i);
        }

        // ---- Rewind (undo / a replay stepped back) ----

        // Plays the robot's last landing backwards: its dust (and celebration: the burst flies back in, the shake builds
        // up, the boom sucks in, the robot reforms) - a celebration first, then the slide back; plain dust while it slides.
        private void StartRewind(RobotVisual robot, Landing landing)
        {
            _tune.RemoveAll(note => note.Landing == landing);
            RemoveParticles(landing, reverse: false); // still flying from the landing itself: the rewind takes over
            float time = Time.time;
            float effects = 0f;
            foreach (ParticleSpec spec in landing.Specs)
                effects = Mathf.Max(effects, spec.Life / RewindSpeed);
            float burst = effects;
            // Held before sliding back: through the whole celebration, or just the squash wobble played backwards.
            float hops = landing.Grand ? _reachSeconds : 0f, hopSeconds = landing.Grand ? GrandHopSeconds : HopSeconds;
            foreach ((_, _, float hopDelay) in landing.Watched)
                hops = Mathf.Max(hops, hopDelay + hopSeconds);
            float hopSpeed = landing.Grand ? Mathf.Max(RewindSpeed, hops / GrandRewindSeconds) : RewindSpeed;
            effects = Mathf.Max(effects, hops / hopSpeed);
            float squash = 0.25f / RewindSpeed;
            float hold = landing.Celebrated ? Mathf.Max(effects, squash) : squash;
            foreach (ParticleSpec spec in landing.Specs)
                AddParticle(spec, reverse: true, RewindSpeed, landing, delay: landing.Grand ? hold - burst : 0f);
            robot.Rewinding = landing;
            robot.LastRewind = landing;
            robot.RewindEnd = time + hold;
            robot.Moving = false; // until RewindEnd (AnimateRobot)
            robot.LookAfterRewind = landing.LookBefore;
            RewindSmile(robot, 0f);
            foreach ((RobotVisual watcher, _, float hopDelay) in landing.Watched)
            {
                RewindSmile(watcher, hopDelay);
                if (Viewport.ReducedMotion)
                    break;
                // The hops in reverse order. One still in the air comes down from there; one yet to start doesn't.
                float hop = (time - watcher.HopAt) * watcher.HopSpeed / watcher.HopSeconds;
                watcher.HopSpeed = hopSpeed;
                watcher.HopBack = true;
                if (hop >= 1f)
                    watcher.HopAt = time + hold - (hopDelay + watcher.HopSeconds) / hopSpeed;
                else
                    watcher.HopAt = hop > 0f ? time - (1f - hop) * watcher.HopSeconds / hopSpeed : -10f;
            }

            // Only a smile that had begun comes back, and goes as the wave passes it on its way in.
            void RewindSmile(RobotVisual smiler, float delay)
            {
                bool smiled = landing.Grand && smiler.SmileUntil > 0f && time >= smiler.SmileFrom;
                float from = time < smiler.SmileUntil ? time : time + hold - (delay + SmileSeconds) / hopSpeed;
                (smiler.SmileFrom, smiler.SmileUntil) = smiled ? (from, time + hold - delay / hopSpeed) : (0f, -10f);
            }

            if (landing.Bumped != null)
            {
                landing.Bumped.WinceAt = time + hold - WinceSeconds / RewindSpeed;
                landing.Bumped.WinceBack = true;
            }
            if (!landing.Exploded)
                robot.SquashRewindEnd = time + squash;
            else
            {
                robot.Exploded = true;
                _rewindShakeStart = time + hold - ShakeSeconds / RewindSpeed;
                _rewindShakeEnd = time + hold;
            }
            if (PlayerSettings.MusicalBoard)
                _tune.Add((robot.RewindEnd, WorldToCell(landing.At), 0, landing.Robot, landing)); // the run back starts on its note
            // Its sounds backwards, at the rewind's speed, each ending as the robot sets off back (where it began).
            foreach ((AudioClip clip, float volume) in landing.Sounds)
            {
                if (BoardSounds.IsNote(clip))
                    continue; // sped up backwards, a note is a squeak
                AudioClip reversed = BoardSounds.Reversed(clip, RewindSpeed);
                if (reversed != null)
                    _pendingSounds.Add((time + Mathf.Max(0f, hold - reversed.length), reversed, volume, landing));
            }

            // The slide's trail in reverse once the robot sets off back (at its normal speed, so it takes as long): a
            // ghost left `at` seconds into a slide lasting `slide` shows while the robot is still on its way to it,
            // brightening, and vanishes as the robot passes it.
            if (landing.Trail == null)
                return;
            float slide = landing.SlideSeconds;
            foreach ((ParticleSpec spec, float at) in landing.Trail)
            {
                float age = Mathf.Min(spec.Life, slide - at);
                if (age > 0f)
                    AddParticle(spec, reverse: true, RewindSlideSpeed, landing,
                        delay: hold + Mathf.Max(0f, slide - at - spec.Life) / RewindSlideSpeed, startAge: age);
            }
        }

        // The win is undone: the robots that watched it look where they did before.
        private static void StopWatching(Landing landing)
        {
            foreach ((RobotVisual watcher, Vector2 look, _) in landing.Watched)
            {
                watcher.Look = look;
                watcher.HopAt = watcher.SmileUntil = -10f;
            }
        }

        // Cuts a rewind short (the player moved on): its effects vanish and the robot is whole, wherever it was going.
        private void FinishRewind(RobotVisual robot)
        {
            RemoveParticles(robot.LastRewind, reverse: true);
            _pendingSounds.RemoveAll(sound => sound.Landing == robot.LastRewind);
            _tune.RemoveAll(note => note.Landing == robot.LastRewind);
            if (robot.Rewinding != null)
            {
                StopWatching(robot.Rewinding);
                robot.Exploded = false;
                _rewindShakeEnd = -10f;
            }
            if (robot.LookAfterRewind.HasValue)
                robot.Look = robot.LookAfterRewind.Value;
            robot.Rewinding = null;
            robot.LastRewind = null;
            robot.LookAfterRewind = null;
            robot.SquashRewindEnd = -10f;
        }

        /// <summary>Another player locked in a new best solution.</summary>
        public void PlayOpponentSolved() => Play(BoardSounds.OpponentSolved, 0.5f);

        /// <summary>A skip/done vote, or the board was skipped.</summary>
        public void PlaySkip() => Play(BoardSounds.Skip, 0.8f);

        /// <summary>The solve that's sliding in doesn't beat the best: no celebration when it lands, just a "nope".</summary>
        public void MarkNotShorter() => _notShorter = true;

        /// <summary>The solve that's sliding in is the shortest possible: the whole board celebrates when it lands.</summary>
        public void MarkShortest() => _shortest = true;

        private void Play(AudioClip clip, float volume)
        {
            _recording?.Sounds.Add((clip, volume));
            if (_audio != null && _volume > 0f && !PlayerSettings.Muted)
                _audio.PlayOneShot(clip, volume * _volume);
        }

        // ---- Board pieces ----

        private static bool IsInsideBlock(GridState grid, GridPos pos, Direction side)
        {
            GridPos neighbour = pos.Step(side);
            return grid.IsInBounds(neighbour) && grid.IsEnclosed(pos) && grid.IsEnclosed(neighbour);
        }

        // Wood: a lighter top face on the walnut, so walls read as raised fences.
        private static readonly Color WalnutTop = new Color(0.49f, 0.3f, 0.15f);

        private void CreateWall(Vector3 center, Vector2 size)
        {
            float radius = WallThickness / 2f;
            switch (Style.Kind)
            {
                case BoardKind.Wood:
                    Color shadow = Colors.Shadow;
                    shadow.a = 0.45f;
                    CreateRounded("Wall Shadow", radius, shadow, center + new Vector3(0.03f, -0.08f), size, WallShadowOrder);
                    CreateRounded("Wall", radius * 0.6f, Style.Wall, center, size, WallOrder);
                    CreateRounded("Wall Top", radius * 0.5f, WalnutTop, center + new Vector3(0f, 0.025f), size - new Vector2(0.07f, 0.07f), WallTopOrder);
                    break;
                case BoardKind.Ink:
                    Color ink = BoardStyle.Ink;
                    CreateRounded("Wall Shadow", radius, new Color(ink.r, ink.g, ink.b, 0.25f), center + new Vector3(0f, -0.08f), size, WallShadowOrder);
                    CreateRounded("Wall", radius, ink, center, size, WallOrder);
                    break;
                default:
                    CreateRounded("Wall", radius, Style.Wall, center, size, WallOrder);
                    break;
            }
        }

        // The walled-off centre: a raised block showing the active target's symbol (wood: walnut with the symbol in its
        // colour; ink and paper: a block in its colour with a white symbol).
        private void CreateCentreBlock(GridPos min, GridPos max)
        {
            var size = new Vector2(max.X - min.X + 1, max.Y - min.Y + 1);
            var centre = new Vector3(min.X + size.x / 2f, min.Y + size.y / 2f);
            Color ink = BoardStyle.Ink;
            switch (Style.Kind)
            {
                case BoardKind.Wood:
                    CreateRounded("Block Shadow", 0.25f, Colors.Shadow, centre + new Vector3(0.06f, -0.12f), size - new Vector2(0.1f, 0.1f), BlockShadowOrder);
                    CreateRounded("Block", 0.25f, Style.Wall, centre, size - new Vector2(0.14f, 0.14f), BlockOrder);
                    centre += new Vector3(0f, 0.04f);
                    CreateRounded("Block Top", 0.2f, WalnutTop, centre, size - new Vector2(0.3f, 0.3f), BlockTopOrder);
                    break;
                case BoardKind.Ink:
                    CreateRounded("Block Shadow", 0.25f, ink, centre + new Vector3(0f, -0.12f), size - new Vector2(0.14f, 0.14f), BlockShadowOrder);
                    CreateRounded("Block", 0.25f, ink, centre, size - new Vector2(0.14f, 0.14f), BlockOrder);
                    CreateRounded("Block Top", 0.18f, Color.Lerp(ink, Color.white, 0.14f), centre, size - new Vector2(0.38f, 0.38f), BlockTopOrder);
                    break;
                default:
                    CreateRounded("Block", 0.2f, Style.Wall, centre, size - new Vector2(0.14f, 0.14f), BlockOrder);
                    CreateRounded("Block Top", 0.14f, Color.Lerp(Style.Wall, Color.white, 0.14f), centre, size - new Vector2(0.3f, 0.3f), BlockTopOrder);
                    break;
            }
            // The move counter: empty until the first move, so it isn't taken for a goal.
            _counterShadow = CreateCounter("Move Counter Shadow", new Color(0f, 0f, 0f, 0.45f), centre + new Vector3(0f, -0.05f), TargetGlowOrder);
            _counter = CreateCounter("Move Counter", CounterColor, centre, TargetOutlineOrder);
        }

        private static readonly Color CounterColor = new Color(0.98f, 0.93f, 0.82f);

        private TextMesh CreateCounter(string name, Color color, Vector3 at, int order)
        {
            var go = new GameObject(name);
            go.transform.SetParent(_content, false);
            go.transform.localPosition = at;
            var text = go.AddComponent<TextMesh>();
            Font font = Colors.TitleFont;
            text.font = font;
            text.fontSize = 160;
            text.characterSize = 0.08f;
            text.anchor = TextAnchor.MiddleCenter;
            text.alignment = TextAlignment.Center;
            text.color = color;
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = font.material;
            renderer.sortingOrder = order;
            return text;
        }

        private SpriteRenderer CreateRounded(string name, float radius, Color color, Vector3 position, Vector2 size, int order)
        {
            SpriteRenderer renderer = CreateSprite(name, ShapeSprites.RoundedRect(radius), color, position, Vector2.one, order);
            renderer.drawMode = SpriteDrawMode.Sliced;
            renderer.size = size;
            return renderer;
        }

        private SpriteRenderer CreateSprite(string name, Sprite sprite, Color color, Vector3 position, Vector2 size, int order, Transform parent = null)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent != null ? parent : _content, false);
            go.transform.localPosition = position;
            go.transform.localScale = new Vector3(size.x, size.y, 1f);
            var renderer = go.AddComponent<SpriteRenderer>();
            renderer.sprite = sprite;
            renderer.color = color;
            renderer.sortingOrder = order;
            return renderer;
        }
    }
}

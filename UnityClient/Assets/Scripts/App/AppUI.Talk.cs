using System.Collections.Generic;
using Ricochet.Client.Game;
using SharedLogic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Ricochet.Client.App
{
    // The tutorial's talking robot: whichever robot moves next says the line.
    public partial class AppUI
    {
        private TalkingRobot _tutorialFace;
        private VisualElement _tutorialBubble;
        private float _talkFrom;
        private readonly List<VisualElement> _tutorialKeys = new List<VisualElement>(); // W A S D
        private List<RankFanfare.Note> _crewNotes;
        private float _crewTime;
        private int _crewNote;

        // The done screen's four robots, from the start.
        private void StartCrew()
        {
            _crewNotes = _crewNotes ?? TutorialChime.Notes();
            _crewTime = 0f;
            _crewNote = 0;
            foreach (VisualElement pawn in _tutorialPawns)
                pawn.AddToClassList("is-hidden");
        }

        private void ShowCrew()
        {
            _crewTime += Time.deltaTime;
            float hop = Mathf.Clamp01((_crewTime - TutorialChime.AllHop) / TutorialChime.HopSeconds);
            for (int i = 0; i < _tutorialPawns.Count; i++)
            {
                PaintPawn(_tutorialPawns[i], Theme.RobotColor((RobotColor)i));
                _tutorialPawns[i].EnableInClassList("is-hidden", _crewTime < TutorialChime.ArrivesAt(i));
                _tutorialPawns[i].style.top = _still ? 0f : -16f * Mathf.Sin(hop * Mathf.PI);
            }
            for (; _crewNote < _crewNotes.Count && _crewNotes[_crewNote].At <= _crewTime; _crewNote++)
            {
                RankFanfare.Note note = _crewNotes[_crewNote];
                if (_crewTime - note.At < 0.25f)
                    Scratchpad.View.PlayNote(note.Pitch, note.Robot, note.Volume);
            }
        }

        private void ShowTalker(bool newLine)
        {
            if (newLine)
                _talkFrom = Time.time;
            // It looks the way it wants to go, else at the board (under the card on phones, beside it otherwise).
            Vector2 look = Compact ? Vector2.down : Vector2.left;
            if (_tutorial.Hint is Move next && !_tutorial.AsksToPick(Session.Selected))
                look = new Vector2(next.Direction.DeltaX(), next.Direction.DeltaY());
            float said = Time.time - _talkFrom;
            float nod = _still || said > 0.75f ? 0f : Mathf.Abs(Mathf.Sin(said * 12.6f)) * (1f - said / 0.75f);
            bool blink = !_still && Time.time % 3.4f < 0.12f;
            _tutorialFace.Show(Theme.RobotColor(_tutorial.Speaker), look, nod, _tutorial.Solved, blink);
        }

        private sealed class TalkingRobot : VisualElement
        {
            private const float Size = 80f;

            private enum Eyes { Open, Smiling, Shut }

            private readonly VisualElement _pawn = Pawn("talk-pawn", Size), _lids = new VisualElement();
            private Eyes _eyes;

            public TalkingRobot()
            {
                pickingMode = _lids.pickingMode = PickingMode.Ignore;
                _lids.style.position = Position.Absolute;
                _lids.style.left = _lids.style.top = 0f;
                _lids.style.width = _lids.style.height = Size;
                _lids.generateVisualContent += DrawLids;
                _pawn.Add(_lids);
                Add(_pawn);
            }

            public void Show(Color color, Vector2 look, float nod, bool happy, bool blink)
            {
                PaintPawn(_pawn, color);
                _pawn.style.translate = new Translate(0f, -nod * Size * 0.06f);
                _pawn.Query(className: "pawn-pupil").ForEach(pupil =>
                    pupil.style.translate = new Translate(look.x * Size * 0.04f, -look.y * Size * 0.05f));
                Eyes eyes = happy ? Eyes.Smiling : blink ? Eyes.Shut : Eyes.Open;
                if (_eyes == eyes)
                    return;
                _eyes = eyes;
                _pawn.Query(className: "pawn-eye").ForEach(eye => eye.style.visibility = eyes == Eyes.Open ? Visibility.Visible : Visibility.Hidden);
                _lids.MarkDirtyRepaint();
            }

            private void DrawLids(MeshGenerationContext context)
            {
                if (_eyes == Eyes.Open)
                    return;
                Painter2D painter = context.painter2D;
                painter.strokeColor = new Color32(0x29, 0x17, 0x08, 255);
                painter.lineWidth = Size * 0.045f;
                painter.lineCap = LineCap.Round;
                foreach (float side in new[] { -1f, 1f })
                {
                    float x = Size * (0.5f + side * 0.128f);
                    painter.BeginPath();
                    if (_eyes == Eyes.Smiling)
                        painter.Arc(new Vector2(x, Size * 0.48f), Size * 0.078f, 198f, 342f);
                    else
                    {
                        painter.MoveTo(new Vector2(x - Size * 0.07f, Size * 0.44f));
                        painter.LineTo(new Vector2(x + Size * 0.07f, Size * 0.44f));
                    }
                    painter.Stroke();
                }
            }
        }
    }
}

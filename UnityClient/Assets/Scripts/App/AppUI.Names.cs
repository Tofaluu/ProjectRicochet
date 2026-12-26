using Ricochet.Client.Game;
using SharedLogic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Ricochet.Client.App
{
    // Names on the leaderboards: the box asking players without one, and the player's own row opening the profile.
    public partial class AppUI
    {
        private const string NameAskedOnPrefKey = "Ricochet.NameAskedOn";
        private const float NameSavedSeconds = 4f;

        private Label _nameTaken;
        private NameAsk _dailyNameAsk, _miniNameAsk, _puzzlesNameAsk;
        private bool _namedJustNow; // the reminder offer would push the leaderboard away: it waits for the next visit

        private sealed class NameAsk : VisualElement
        {
            public readonly TextField Field = new TextField { maxLength = PlayerNames.MaxLength };
            private readonly Label _title = new Label();
            private readonly VisualElement _row = new VisualElement();
            private readonly AppUI _ui;
            private float _savedUntil;
            private bool _sent;

            public NameAsk(AppUI ui)
            {
                _ui = ui;
                AddToClassList("name-ask");
                _title.AddToClassList("name-ask-title");
                Add(_title);
                _row.AddToClassList("row");
                Field.AddToClassList("field");
                Field.textEdition.placeholder = "Your name";
                Field.RegisterCallback<KeyDownEvent>(e =>
                {
                    if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter)
                        Save();
                }, TrickleDown.TrickleDown);
                _row.Add(Field);
                var save = new Button { text = "Save" };
                save.AddToClassList("btn");
                save.AddToClassList("btn--small");
                save.AddToClassList("name-ask-save");
                AddShadow(save);
                save.clicked += Save;
                _row.Add(save);
                Add(_row);
            }

            public void Show(bool listed)
            {
                if (_sent && !_ui._game.NameSending)
                {
                    _sent = false;
                    if (_ui._game.TakenName == null)
                        _savedUntil = Time.unscaledTime + NameSavedSeconds;
                }
                bool saved = Time.unscaledTime < _savedUntil, ask = !saved && (_sent || NameOffer.Asks(_ui._game.PlayerName, listed));
                Display(this, listed && (ask || saved));
                Display(_row, ask);
                _title.text = saved ? $"You're on it as {_ui._game.PlayerName}." : _ui.TakenLine ?? "Pick a name for the leaderboard";
            }

            private void Save()
            {
                string name = PlayerNames.Clean(Field.value);
                if (name.Length == 0)
                {
                    Field.Focus();
                    return;
                }
                Field.Blur();
                _ui._namedJustNow = true;
                _ui._game.PlayerName = name;
                _ui._game.SendName();
                _sent = true;
            }
        }

        private void BindNames()
        {
            _dailyNameAsk = new NameAsk(this);
            VisualElement card = _dailyAll.parent;
            card.Insert(card.IndexOf(_dailyAll) + 1, _dailyNameAsk);
            _miniNameAsk = new NameAsk(this);
            _miniAll.parent.Insert(_miniAll.parent.IndexOf(_miniAll) + 1, _miniNameAsk);
            _puzzlesNameAsk = new NameAsk(this);
            _puzzlesRows.parent.Insert(_puzzlesRows.parent.IndexOf(_puzzlesRows) + 1, _puzzlesNameAsk);
            // Not the lobby's box: a name that's taken can still be used with friends.
            _profileNameField.RegisterCallback<FocusOutEvent>(_ => _game.SendName());
            _nameTaken = new Label();
            _nameTaken.AddToClassList("name-taken");
            _profileNameField.parent.Insert(_profileNameField.parent.IndexOf(_profileNameField) + 1, _nameTaken);
        }

        private string TakenLine => _game.TakenName == null ? null
            : _game.NameRefused ? "Pick a different name."
            : _account.SignedIn ? $"{_game.TakenName} is taken. Try another." : $"{_game.TakenName} is taken. If it's yours, sign in.";

        private void ShowNames(Screen screen)
        {
            bool solved = screen == Screen.Daily && _daily.State.Stage == DailyStage.Playing && _daily.State.HasSolved;
            if (!solved)
                _namedJustNow = false;
            _dailyNameAsk.Show(solved);
            _miniNameAsk.Show(screen == Screen.Mini && _mini.State.Stage == DailyStage.Playing && _mini.State.HasSolved);
            Display(_nameTaken, _game.TakenName != null);
            _nameTaken.text = TakenLine ?? "";
            _puzzlesNameAsk.Show(screen == Screen.Puzzles && _rated.State.Status.Played > 0);
            if (solved && _game.PlayerName.Length == 0 && PlayerPrefs.GetInt(NameAskedOnPrefKey, 0) == 0)
                PlayerPrefs.SetInt(NameAskedOnPrefKey, _daily.State.Number);
        }

        private bool ReminderWaits => _namedJustNow || NameOffer.ReminderWaits(_game.PlayerName, PlayerPrefs.GetInt(NameAskedOnPrefKey, 0), _daily.State.Number);

        // The player's own row: the name is changed in the profile.
        private VisualElement OwnRow(VisualElement row)
        {
            row.RegisterCallback<ClickEvent>(_ =>
            {
                if (!_profilePopover.ClassListContains("is-open"))
                    TogglePopover(_profilePopover);
            });
            return row;
        }
    }
}

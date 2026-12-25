using Ricochet.Client.Network;
using UnityEngine.UIElements;

namespace Ricochet.Client.App
{
    /// <summary>The "Send feedback" box, opened from Settings and from the Puzzles page after "Done for today".</summary>
    public partial class AppUI
    {
        private VisualElement _feedbackPopover;
        private TextField _feedbackText, _feedbackEmail;
        private Label _feedbackStatus;
        private Button _feedbackSend, _puzzlesFeedback;
        private bool _feedbackBusy;

        private void BindFeedback()
        {
            _feedbackPopover = _root.Q("feedback-popover");
            _feedbackText = _root.Q<TextField>("feedback-text");
            _feedbackEmail = _root.Q<TextField>("feedback-email");
            _feedbackStatus = _root.Q<Label>("feedback-status");
            _feedbackSend = Click("feedback-send", SendFeedback);
            Click("feedback-close", () => ClosePopover(_feedbackPopover));
            Click("settings-feedback", OpenFeedback);
            _puzzlesFeedback = Click("puzzles-feedback", OpenFeedback);
            Display(_puzzlesFeedback, false);
        }

        private void DoneForToday()
        {
            Display(_puzzlesFeedback, true);
            Choose(Screen.Puzzles);
        }

        private void OpenFeedback()
        {
            if (!_feedbackBusy)
                ShowFeedback(_feedbackStatus, null);
            TogglePopover(_feedbackPopover);
        }

        private void SendFeedback()
        {
            string text = _feedbackText.value.Trim(), email = _feedbackEmail.value.Trim();
            if (_feedbackBusy)
                return;
            if (text.Length == 0 || (email.Length > 0 && !email.Contains("@")))
            {
                ShowFeedback(_feedbackStatus, text.Length == 0 ? "Write something first." : "Check your email address.");
                return;
            }
            _feedbackBusy = true;
            _feedbackSend.SetEnabled(false);
            ShowFeedback(_feedbackStatus, "Sending...");
            string device = !Viewport.TouchPrimary ? "computer" : Compact && _root.layout.width < 600f ? "phone" : "tablet";
            UsageTracker.SendFeedback(text, email, device, code =>
            {
                _feedbackBusy = false;
                _feedbackSend.SetEnabled(true);
                bool sent = code == 204;
                if (sent)
                    _feedbackText.value = "";
                ShowFeedback(_feedbackStatus, sent ? "Sent. Thank you!"
                    : code == 429 ? "Too many messages today. Try again tomorrow." : "Couldn't send it. Try again.");
            });
        }
    }
}

using System;
using Newtonsoft.Json;
using Ricochet.Client.Network;
using SharedLogic;
using UnityEngine;
using UnityEngine.UIElements;
#if UNITY_WEBGL && !UNITY_EDITOR
using System.Runtime.InteropServices;
using AOT;
#endif

namespace Ricochet.Client.App
{
    public partial class AppUI
    {
        private VisualElement _profileDetails, _passwordPanel;
        private Button _emailSignIn, _addPassword, _passwordSubmit, _passwordClose, _passwordCreate, _passwordReset, _passwordBack;
        private TextField _passwordEmail, _passwordCode, _passwordValue;
        private Label _passwordTitle, _passwordNote, _passwordStatus;
        private string _passwordMode, _passwordAddress, _passwordGoogleToken, _passwordFeedback;
        private bool _passwordCodeSent, _passwordBusy, _offerPassword;

        private void BindPasswordForm()
        {
            _profileDetails = _root.Q("profile-details");
            _passwordPanel = _root.Q("password-form");
            _passwordEmail = _root.Q<TextField>("password-email");
            _passwordCode = _root.Q<TextField>("password-code");
            _passwordValue = _root.Q<TextField>("password-value");
            _passwordValue.isPasswordField = true;
            _passwordTitle = _root.Q<Label>("password-title");
            _passwordNote = _root.Q<Label>("password-note");
            _passwordStatus = _root.Q<Label>("password-status");
            _emailSignIn = Click("account-password", () => OpenPasswordForm("sign-in", ""));
            _addPassword = Click("account-add-password", ConfirmPasswordLink);
            _passwordSubmit = Click("password-submit", () => PasswordAction("submit", _passwordEmail.value, _passwordCode.value, _passwordValue.value));
            _passwordClose = Click("password-close", ClosePasswordForm);
            _passwordCreate = Click("password-create", () => PasswordAction("create", _passwordEmail.value));
            _passwordReset = Click("password-reset", () => PasswordAction("reset", _passwordEmail.value));
            _passwordBack = Click("password-back", () => PasswordAction("back", _passwordEmail.value));
            _passwordPanel.RegisterCallback<KeyDownEvent>(e =>
            {
                if ((e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) && e.target is not Button)
                {
                    e.StopPropagation();
                    PasswordAction("submit", _passwordEmail.value, _passwordCode.value, _passwordValue.value);
                }
            });
        }

        private async void ConfirmPasswordLink()
        {
            if (!_account.CanAddPassword || _account.Busy)
                return;
            ClosePopover(_profilePopover);
            try
            {
                _passwordGoogleToken = await _account.ConfirmGoogleAsync();
                if (_passwordGoogleToken != null)
                    OpenPasswordForm("link", _account.Email.Contains("@") ? _account.Email : "");
                else
                    _profilePopover.AddToClassList("is-open");
            }
            catch (Exception e)
            {
                _profilePopover.AddToClassList("is-open");
                _account.ShowMessage(NetworkManager.DescribeError(e));
            }
        }

        private void OpenPasswordForm(string mode, string address)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            ClosePopover(_profilePopover);
            _webPasswordOwner = this;
            _previousKeyboardCapture = WebGLInput.captureAllKeyboardInput;
            WebGLInput.captureAllKeyboardInput = false;
#endif
            ChangePasswordForm(mode, address);
        }

        private void ChangePasswordForm(string mode, string address, string feedback = null, bool codeSent = false)
        {
            _passwordMode = mode;
            _passwordAddress = address;
            _passwordFeedback = feedback;
            _passwordCodeSent = codeSent;
            _passwordCode.SetValueWithoutNotify("");
            _passwordValue.SetValueWithoutNotify("");
            _passwordEmail.SetValueWithoutNotify(address);
            RenderPasswordForm();
        }

        private void ClosePasswordForm()
        {
            if (_passwordMode == null || _passwordBusy)
                return;
            _passwordMode = _passwordGoogleToken = _passwordAddress = _passwordFeedback = null;
            _passwordValue.SetValueWithoutNotify("");
            _passwordCode.SetValueWithoutNotify("");
            _passwordEmail.SetValueWithoutNotify("");
            _passwordEmail.Blur();
            _passwordValue.Blur();
            _passwordCode.Blur();
            _passwordPanel.style.display = DisplayStyle.None;
            _profileDetails.style.display = DisplayStyle.Flex;
#if UNITY_WEBGL && !UNITY_EDITOR
            _webPasswordOwner = null;
            Ricochet_ClosePassword();
            WebGLInput.captureAllKeyboardInput = _previousKeyboardCapture;
            _profilePopover.AddToClassList("is-open");
#endif
        }

        private async void PasswordAction(string action, string email, string code = null, string password = null)
        {
            if (_passwordMode == null || _passwordBusy)
                return;
            if (action == "close")
            {
                ClosePasswordForm();
                return;
            }
            if (action is "create" or "reset" or "back")
            {
                ChangePasswordForm(action == "back" ? (_passwordCodeSent ? _passwordMode : "sign-in") : action, email);
                return;
            }
            if (action != "submit")
                return;
            string address = (email ?? "").Trim();
            string currentMode = _passwordMode;
            bool requestCode = currentMode != "sign-in" && !_passwordCodeSent;
            _passwordBusy = true;
            _passwordFeedback = null;
            RenderPasswordForm();
            try
            {
                if (requestCode)
                {
                    await _account.BeginPasswordAsync(currentMode, address, _passwordGoogleToken);
                    ChangePasswordForm(currentMode, address, codeSent: true);
                }
                else
                {
                    await _account.FinishPasswordAsync(currentMode, address, code?.Trim(), password);
                    _passwordBusy = false;
                    if (currentMode == "reset")
                        ChangePasswordForm("sign-in", address, "Password updated. Sign in with your new password.");
                    else
                        ClosePasswordForm();
                }
            }
            catch (Exception e)
            {
                _passwordFeedback = NetworkManager.DescribeError(e);
            }
            finally
            {
                _passwordBusy = false;
                if (_passwordMode != null)
                    RenderPasswordForm();
            }
        }

        private void RenderPasswordForm()
        {
            bool signIn = _passwordMode == "sign-in";
            bool showPassword = signIn || _passwordCodeSent;
            string title = _passwordMode switch
            {
                "create" => "Create account",
                "reset" => "Reset password",
                "link" => "Add a password",
                _ => "Sign in with email",
            };
            string note = _passwordCodeSent
                ? (_passwordMode == "reset" ? "If that email has a password account, we'll send a code." : "Check your inbox for a code.")
                    + $" Use at least {AccountPasswordPolicy.MinimumLength} characters for your password."
                : "";
            string submit = !showPassword ? "Send code" : (_passwordMode == "reset" ? "Save password" : title);
            if (signIn)
                submit = "Sign in";
            string back = _passwordCodeSent ? "Change email or resend code" : "Back to sign in";
#if UNITY_WEBGL && !UNITY_EDITOR
            Ricochet_ShowPassword(JsonConvert.SerializeObject(new
            {
                mode = _passwordMode, title, note, submit, back, email = _passwordAddress,
                status = _passwordFeedback, busy = _passwordBusy, code = _passwordCodeSent, signIn, showPassword,
                minimumPasswordLength = AccountPasswordPolicy.MinimumLength,
            }), OnWebPasswordAction);
#else
            _profileDetails.style.display = DisplayStyle.None;
            _passwordPanel.style.display = DisplayStyle.Flex;
            _passwordTitle.text = title;
            _passwordNote.text = note;
            _passwordNote.style.display = note.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            _passwordStatus.text = _passwordFeedback ?? "";
            _passwordStatus.style.display = string.IsNullOrEmpty(_passwordFeedback) ? DisplayStyle.None : DisplayStyle.Flex;
            _passwordEmail.SetEnabled(!_passwordBusy && !_passwordCodeSent);
            _passwordCode.style.display = _passwordCodeSent ? DisplayStyle.Flex : DisplayStyle.None;
            _passwordCode.SetEnabled(!_passwordBusy);
            _passwordValue.style.display = showPassword ? DisplayStyle.Flex : DisplayStyle.None;
            _passwordValue.SetEnabled(!_passwordBusy);
            _passwordValue.label = signIn ? "Password" : "New password";
            _passwordSubmit.text = _passwordBusy ? "Please wait..." : submit;
            _passwordCreate.style.display = signIn ? DisplayStyle.Flex : DisplayStyle.None;
            _passwordReset.style.display = signIn ? DisplayStyle.Flex : DisplayStyle.None;
            _passwordBack.style.display = !signIn && (_passwordMode != "link" || _passwordCodeSent) ? DisplayStyle.Flex : DisplayStyle.None;
            _passwordBack.text = back;
            foreach (var button in new[] { _passwordSubmit, _passwordClose, _passwordBack, _passwordCreate, _passwordReset })
                button.SetEnabled(!_passwordBusy);
#endif
        }

#if UNITY_WEBGL && !UNITY_EDITOR
        private static AppUI _webPasswordOwner;
        private bool _previousKeyboardCapture;
        private delegate void WebPasswordCallback(string json);

        [DllImport("__Internal")]
        private static extern void Ricochet_ShowPassword(string state, WebPasswordCallback callback);
        [DllImport("__Internal")]
        private static extern void Ricochet_ClosePassword();

        private sealed class WebPasswordAction
        {
            public string Action, Email, Code, Password;
        }

        [MonoPInvokeCallback(typeof(WebPasswordCallback))]
        private static void OnWebPasswordAction(string json)
        {
            var input = JsonConvert.DeserializeObject<WebPasswordAction>(json);
            _webPasswordOwner?.PasswordAction(input.Action, input.Email, input.Code, input.Password);
        }
#endif
    }
}

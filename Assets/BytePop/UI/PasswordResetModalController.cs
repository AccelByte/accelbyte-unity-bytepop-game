using System;
using BytePop.AGS.Access.Authentication;
using UnityEngine;

namespace BytePop
{
    /// <summary>Forgot password from the login screen, and Change Password from Manage Account.</summary>
    public sealed class PasswordResetModalController : ModalControllerBase
    {
        public TextInputView email, code, password, confirmation;
        public ButtonView sendCode, submit, back;
        public StatusMessageView status;

        public event Action SendCodeRequested, Submitted, BackRequested;

        public override void Initialize()
        {
            sendCode.Clicked += () => SendCodeRequested?.Invoke();
            submit.Clicked += () => Submitted?.Invoke();
            back.Clicked += () => BackRequested?.Invoke();
            email.input.onValueChanged.AddListener(_ => code.Clear());
            code.input.onValidateInput += (text, index, value) => char.IsWhiteSpace(value) ? '\0' : value;
        }

        /// <param name="typedEmail">What the player typed on the login form, to save typing it again.</param>
        public void Display(PasswordResetController reset, string typedEmail = "")
        {
            Open(frame.theme.accountEmail, reset.Changing ? "Change Password" : "Reset Password",
                reset.Changing
                    ? "We'll email a code to your account's address. Enter it with your new password."
                    : "Enter your account's email. We'll send a code to set a new password.");
            ClearSecrets();
            email.input.text = reset.Changing ? reset.LockedEmail : (typedEmail ?? "").Trim();
            Render(reset);
        }

        public void Render(PasswordResetController reset)
        {
            password.SetHint(reset.Requirements?.Hint(AccountField.Password) ?? "");
            email.SetError(reset.ErrorField == AccountField.Email);
            code.SetError(reset.ErrorField == AccountField.Code);
            password.SetError(reset.ErrorField == AccountField.Password);
            confirmation.SetError(reset.ErrorField == AccountField.Confirmation);
            // In Change Password the address is the account's own, so it can't be edited.
            email.SetBusy(reset.Busy || reset.Changing);
            foreach (var field in new[] { code, password, confirmation })
                field.SetBusy(reset.Busy);
            sendCode.SetBusy(reset.Busy);
            submit.SetBusy(reset.Busy);
            back.SetBusy(reset.Busy);
            submit.SetLabel(reset.Changing ? "Change Password" : "Reset Password");
            status.Set(reset.Busy ? "Working…" : reset.Message, !reset.Busy && reset.MessageIsError);
        }

        public void ClearSecrets()
        {
            code.Clear();
            password.Clear();
            confirmation.Clear();
        }

        private void OnDisable() => ClearSecrets();
        private void OnApplicationPause(bool paused) { if (paused) ClearSecrets(); }
    }
}

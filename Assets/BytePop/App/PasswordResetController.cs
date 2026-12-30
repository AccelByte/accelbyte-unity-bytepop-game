using System;
using System.Text.RegularExpressions;
using BytePop.AGS.Access.Authentication;
using UnityEngine;

namespace BytePop
{
    /// <summary>
    /// Forgot password (signed out) and Change Password (signed in). Both send a code to the email address and then
    /// set a new password with it, so the player proves they own the address either way.
    /// </summary>
    public sealed class PasswordResetController : MonoBehaviour
    {
        public LoginController login;
        public SecurityWrapper security;

        public bool Busy { get; private set; }
        public string Message { get; private set; } = "";
        public bool MessageIsError { get; private set; }
        public AccountField ErrorField { get; private set; }
        /// <summary>The signed-in player's email in Change Password, which the player can't edit. Empty for Forgot password.</summary>
        public string LockedEmail { get; private set; } = "";
        public bool Changing => !string.IsNullOrEmpty(LockedEmail);
        public UpgradeRequirements Requirements { get; private set; }

        public event Action Changed;
        /// <summary>The password was changed. Gives the email address it belongs to.</summary>
        public event Action<string> Completed;

        [NonSerialized] private string codeEmail;
        private int operation;
        private bool configured;

        /// <param name="accountEmail">The signed-in player's email for Change Password, or empty for Forgot password.</param>
        /// <param name="rules">Password rules already loaded, if any.</param>
        public void Open(string accountEmail, UpgradeRequirements rules)
        {
            operation++;
            Busy = false;
            codeEmail = null;
            LockedEmail = accountEmail ?? "";
            Requirements = rules;
            SetMessage("", false);
            Configure();
            if (rules != null)
                return;
            int current = operation;
            security.ReadRules(loaded =>
            {
                if (current != operation)
                    return;
                Requirements = loaded;
                Changed?.Invoke();
            });
        }

        public void SendCode(string email)
        {
            if (Busy)
                return;
            email = Changing ? LockedEmail : (email ?? "").Trim();
            if (!ValidEmail(email))
                return;
            Configure();
            int current = Begin();
            security.SendResetCode(email, result =>
            {
                if (current != operation)
                    return;
                if (result.Success)
                {
                    codeEmail = email;
                    result = AccountActionResult.Ok(Changing
                        ? $"A code is on its way to {email}. Check your email."
                        : $"If {email} has an account, a code is on its way. Check your email.");
                }
                Finish(result);
            });
        }

        public void Reset(string email, string code, string password, string confirmation)
        {
            if (Busy)
                return;
            email = Changing ? LockedEmail : (email ?? "").Trim();
            code = (code ?? "").Trim();
            if (!ValidEmail(email))
                return;
            if (!string.Equals(email, codeEmail, StringComparison.OrdinalIgnoreCase))
            {
                Fail("Code: use Send Code for this email address first.", AccountField.Code);
                return;
            }
            if (code.Length == 0)
            {
                Fail("Code: enter the code from your email.", AccountField.Code);
                return;
            }
            if (string.IsNullOrEmpty(password))
            {
                Fail("New password: enter a new password.", AccountField.Password);
                return;
            }
            string problem = Requirements?.Validate(AccountField.Password, password);
            if (!string.IsNullOrEmpty(problem))
            {
                Fail("New " + char.ToLowerInvariant(problem[0]) + problem.Substring(1), AccountField.Password);
                return;
            }
            if (password != confirmation)
            {
                Fail("Confirm password: your passwords do not match.", AccountField.Confirmation);
                return;
            }
            Configure();
            int current = Begin();
            security.ResetPassword(email, code, password, result =>
            {
                if (current != operation)
                    return;
                Finish(result);
                if (!result.Success)
                    return;
                codeEmail = null;
                Completed?.Invoke(email);
            });
        }

        /// <summary>Forgets the form. Ignores the answer to any request still on its way.</summary>
        public void Close()
        {
            operation++;
            Busy = false;
            codeEmail = null;
            LockedEmail = "";
            SetMessage("", false);
        }

        // The wrapper reports a failed request if AGS is not configured, so the form still explains what happened.
        private void Configure()
        {
            if (configured)
                return;
            login.Initialize();
            security.Initialize(login.client);
            configured = true;
        }

        private bool ValidEmail(string email)
        {
            if (!string.IsNullOrEmpty(email) && Regex.IsMatch(email, @"^[^@\s]+@[^@\s]+\.[^@\s]+$"))
                return true;
            Fail("Email: enter a valid address, such as name@example.com.", AccountField.Email);
            return false;
        }

        private int Begin()
        {
            Busy = true;
            SetMessage("", false);
            return ++operation;
        }

        private void Finish(AccountActionResult result)
        {
            Busy = false;
            ErrorField = result.Field;
            SetMessage(result.Message, !result.Success && !result.Cancelled);
        }

        private void Fail(string message, AccountField field)
        {
            ErrorField = field;
            SetMessage(message, true);
        }

        private void SetMessage(string message, bool error)
        {
            Message = message ?? "";
            MessageIsError = error;
            if (!error)
                ErrorField = AccountField.None;
            Changed?.Invoke();
        }

        private void OnDestroy() => codeEmail = null;
    }
}

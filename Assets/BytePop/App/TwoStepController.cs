using System;
using BytePop.AGS.Access.Authentication;
using UnityEngine;

namespace BytePop
{
    public enum TwoStepStage { Loading, Failed, Off, Setup, BackupCodes, On }

    /// <summary>
    /// Turns two-step verification on and off for the signed-in player: an authenticator app, plus one-time backup
    /// codes for when the phone is lost. Each request holds the account lock, so the player can't log out mid-change.
    /// </summary>
    public sealed class TwoStepController : MonoBehaviour
    {
        public LoginController login;
        public SecurityWrapper security;

        public TwoStepStage Stage { get; private set; } = TwoStepStage.Loading;
        public bool Busy { get; private set; }
        public string Message { get; private set; } = "";
        public bool MessageIsError { get; private set; }
        /// <summary>The key and otpauth:// link for the authenticator app, during Setup only.</summary>
        public AuthenticatorSetup Setup { get; private set; }
        /// <summary>The codes to show in the BackupCodes stage. Empty when AGS emailed them instead.</summary>
        public string[] BackupCodes { get; private set; } = Array.Empty<string>();
        public string Email { get; private set; } = "";

        public event Action Changed;

        private TwoStepStatus status = new TwoStepStatus();
        private int operation;
        private bool configured;

        public void Configure(LoginController value)
        {
            if (login) login.Changed -= SessionChanged;
            login = value;
            login.Changed += SessionChanged;
        }

        /// <summary>Starts by reading which factors are on.</summary>
        /// <param name="email">The account's email, which AGS may send backup codes to.</param>
        public void Open(string email)
        {
            Email = email ?? "";
            Forget();
            Stage = TwoStepStage.Loading;
            Load("");
        }

        public void Retry() { if (Stage == TwoStepStage.Failed) Load(""); }

        private void Load(string message)
        {
            Request(TwoStepStage.Loading, (current, done) => security.ReadTwoStep((result, read) =>
            {
                if (!Current(current)) return;
                if (!result.Success) { Stage = TwoStepStage.Failed; done(result); return; }
                status = read;
                Stage = read.Authenticator || read.BackupCodes ? TwoStepStage.On : TwoStepStage.Off;
                done(AccountActionResult.Ok(message));
            }));
        }

        public void StartSetup()
        {
            if (Stage != TwoStepStage.Off) return;
            Request(Stage, (current, done) => security.CreateAuthenticatorKey((result, setup) =>
            {
                if (!Current(current)) return;
                if (result.Success) { Setup = setup; Stage = TwoStepStage.Setup; }
                done(result);
            }));
        }

        /// <summary>Checks the app's first code and turns verification on, then creates the backup codes.</summary>
        public void Enable(string code)
        {
            if (Stage != TwoStepStage.Setup) return;
            code = new string(Array.FindAll((code ?? "").ToCharArray(), char.IsDigit));
            if (code.Length != 6)
            {
                SetMessage("Enter the 6-digit code your authenticator app shows for Byte Pop.", true);
                return;
            }
            Request(Stage, (current, done) => security.EnableAuthenticator(code, result =>
            {
                if (!Current(current)) return;
                if (!result.Success) { done(result); return; }
                Setup = null;
                status.Authenticator = true;
                Stage = TwoStepStage.On;
                CreateBackupCodes(current, done, "Two-step verification is on.");
            }));
        }

        public void ShowBackupCodes()
        {
            if (Stage != TwoStepStage.On) return;
            Request(Stage, (current, done) =>
            {
                if (!status.BackupCodes) { CreateBackupCodes(current, done, ""); return; }
                security.ReadBackupCodes((result, codes) =>
                {
                    if (!Current(current)) return;
                    if (result.Success) ShowCodes(codes);
                    done(result.Success ? AccountActionResult.Ok(CodesMessage(codes, "")) : result);
                });
            });
        }

        private void CreateBackupCodes(int current, Action<AccountActionResult> done, string intro)
        {
            security.EnableBackupCodes((result, codes) =>
            {
                if (!Current(current)) return;
                if (!result.Success)
                {
                    done(AccountActionResult.Fail((intro + " Backup codes could not be created, so tap Show Backup Codes to try again.").Trim()));
                    return;
                }
                status.BackupCodes = true;
                ShowCodes(codes);
                done(AccountActionResult.Ok(CodesMessage(codes, intro)));
            });
        }

        private void ShowCodes(string[] codes)
        {
            BackupCodes = codes ?? Array.Empty<string>();
            Stage = TwoStepStage.BackupCodes;
        }

        private string CodesMessage(string[] codes, string intro) =>
            (intro + (codes?.Length > 0
                ? " Save these backup codes somewhere safe. Each one works once if you lose your phone."
                : $" Your backup codes were emailed to {(string.IsNullOrEmpty(Email) ? "your account's email" : Email)}. Keep them somewhere safe.")).Trim();

        /// <summary>Leaves the backup codes screen. The codes are not kept on screen or in memory.</summary>
        public void DoneWithCodes()
        {
            if (Stage != TwoStepStage.BackupCodes || Busy) return;
            BackupCodes = Array.Empty<string>();
            Stage = TwoStepStage.On;
            SetMessage("", false);
        }

        /// <summary>Turns off the authenticator and the backup codes, so login no longer asks for a code.</summary>
        public void Disable()
        {
            if (Stage != TwoStepStage.On) return;
            Request(Stage, (current, done) => security.DisableAuthenticator(result =>
            {
                if (!Current(current)) return;
                if (!result.Success && status.Authenticator) { done(result); return; }
                security.DisableBackupCodes(codes =>
                {
                    if (!Current(current)) return;
                    // An account without backup codes gets an error here that means nothing.
                    if (!codes.Success && status.BackupCodes) { done(codes); return; }
                    // Read again: a code-only account would still be asked for a code at login.
                    done(AccountActionResult.Ok());
                    Load("Two-step verification is off.");
                });
            }));
        }

        public void Close()
        {
            if (Busy) return;
            Forget();
            Changed?.Invoke();
        }

        private void Forget()
        {
            operation++;
            Busy = false;
            Setup = null;
            BackupCodes = Array.Empty<string>();
            Message = "";
            MessageIsError = false;
        }

        // Runs one request under the account lock. The callback gets the operation number and calls done once.
        private void Request(TwoStepStage stage, Action<int, Action<AccountActionResult>> send)
        {
            if (Busy || !login.TryBeginAccountOperation()) return;
            if (!configured) { security.Initialize(login.client); configured = true; }
            int current = ++operation;
            Busy = true;
            Stage = stage;
            Message = "";
            MessageIsError = false;
            Changed?.Invoke();
            bool settled = false;
            void Done(AccountActionResult result)
            {
                if (settled || !Current(current)) return;
                settled = true;
                Busy = false;
                login.EndAccountOperation();
                SetMessage(result.Message, !result.Success && !result.Cancelled);
            }
            try { send(current, Done); }
            catch (Exception) { Done(AccountActionResult.Fail("Something went wrong. Please retry.")); }
        }

        private bool Current(int current) => current == operation && login.State == AuthenticationState.SignedIn;

        private void SetMessage(string message, bool error)
        {
            Message = message ?? "";
            MessageIsError = error;
            Changed?.Invoke();
        }

        // Signing out drops everything, including any key or codes on screen.
        private void SessionChanged()
        {
            if (login.State == AuthenticationState.SignedIn) return;
            Forget();
            status = new TwoStepStatus();
            Stage = TwoStepStage.Loading;
        }

        private void OnDestroy()
        {
            if (login) login.Changed -= SessionChanged;
            Forget();
        }
    }
}

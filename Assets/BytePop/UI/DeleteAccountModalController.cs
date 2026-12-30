using System;
using System.Globalization;
using BytePop.AGS.Access.Authentication;

namespace BytePop
{
    /// <summary>Confirms an account deletion, or asks a returning player whether to keep the account.</summary>
    public sealed class DeleteAccountModalController : ModalControllerBase
    {
        [UnityEngine.Tooltip("The password area. Guests don't need it.")]
        public UnityEngine.GameObject form;
        public TextInputView password;
        public ButtonView delete, keep, retry, back;
        public StatusMessageView status;

        public event Action DeleteRequested, KeepRequested, RetryRequested, BackRequested, LogoutRequested;

        private bool scheduled;

        public override void Initialize()
        {
            delete.Clicked += () => DeleteRequested?.Invoke();
            keep.Clicked += () => KeepRequested?.Invoke();
            retry.Clicked += () => RetryRequested?.Invoke();
            back.Clicked += () => { if (scheduled) LogoutRequested?.Invoke(); else BackRequested?.Invoke(); };
        }

        public void Display(AccountController account)
        {
            scheduled = false;
            Open(frame.theme.warning, "Delete account?",
                "You will lose your level, coins, Hammers and purchases, and your progress in our other games that use this account.");
            Render(account);
        }

        public void Render(AccountController account)
        {
            if (scheduled) return;
            var summary = account.Summary;
            bool ready = summary != null && !account.Busy;
            bool needsPassword = summary?.CanUpgrade == false;
            form.SetActive(needsPassword);
            password.SetBusy(!ready);
            password.SetError(account.ErrorField == AccountField.Password);
            keep.gameObject.SetActive(false);
            retry.gameObject.SetActive(summary == null && !account.Busy);
            delete.gameObject.SetActive(summary != null || account.Busy);
            delete.SetLabel("Delete account");
            delete.SetBusy(!ready);
            back.SetLabel("Cancel");
            back.SetBusy(account.Busy);
            status.Set(account.Busy ? "Working…" :
                !string.IsNullOrEmpty(account.Message) ? account.Message :
                summary == null ? "Could not load account details." : Explain(summary), !account.Busy && account.MessageIsError);
        }

        /// <summary>The player signed in while their account is waiting to be deleted.</summary>
        public void DisplayScheduled(LoginController login)
        {
            scheduled = true;
            Open(frame.theme.warning, "Keep your account?",
                $"This account will be deleted on {FormatDate(login.DeletionDate)}. Keep it to continue playing.");
            form.SetActive(false);
            delete.gameObject.SetActive(false);
            retry.gameObject.SetActive(false);
            keep.gameObject.SetActive(true);
            keep.SetBusy(login.AccountBusy);
            back.SetLabel("Log out");
            back.SetBusy(login.AccountBusy);
            status.Set(login.AccountBusy ? "Working…" : login.Status, !login.AccountBusy && login.LoginFailed);
        }

        private static string Explain(AccountSummary summary) =>
            $"Deletion happens after {AccountDeletionWrapper.WaitingDays} days. Sign in before then to keep your account." +
            (summary.AppleLinked ? "\nAlso remove Byte Pop in iPhone Settings > your name > Sign in with Apple." : "");

        public static string FormatDate(DateTime date) => date.ToLocalTime().ToString("d MMMM yyyy", CultureInfo.InvariantCulture);

        private void OnDisable() => password.Clear();
        private void OnApplicationPause(bool paused) { if (paused) password.Clear(); }
    }
}

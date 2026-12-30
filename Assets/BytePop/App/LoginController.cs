using System;
using AccelByte.Core;
using BytePop.AGS;
using BytePop.AGS.Access.Authentication;
using BytePop.AGS.Access.Legal;
using BytePop.AGS.Access.Lobby;
using BytePop.AGS.Access.PlayerProfile;
using UnityEngine;

namespace BytePop
{
    public enum AuthenticationState { SignedOut, SigningIn, VerificationRequired, LegalRequired, DeletionScheduled, SignedIn, SigningOut }

    /// <summary>
    /// The player's session: log in, start the optional online services (Lobby, profile), log out.
    /// Gameplay is admitted on login alone; Lobby or profile failures never sign the player out.
    /// </summary>
    public sealed class LoginController : MonoBehaviour
    {
        public AgsClient client;
        public AuthWrapper auth;
        public LobbyWrapper lobby;
        public ProfileWrapper profile;
        public AccountDeletionWrapper deletion;
        public LegalWrapper legal;
        [Tooltip("Show Google/Apple login and linking on supported mobile platforms. Enable when native integrations are ready.")]
        public bool showNativeProviders = false;

        private readonly ProviderAuth google = new ProviderAuth(LoginMethod.Google);
        private readonly ProviderAuth apple = new ProviderAuth(LoginMethod.Apple);
        private bool initialized, configured, cancelled, verifying;
        // Bumped by every login/logout, so callbacks from an older operation are ignored.
        private int operation;

        public AuthenticationState State { get; private set; }
        public LoginMethod Method { get; private set; }
        public string Status { get; private set; } = "";
        public bool LoginFailed { get; private set; }
        public bool AccountBusy { get; private set; }
        /// <summary>When AGS will delete this account. Only set in the DeletionScheduled state.</summary>
        public DateTime DeletionDate { get; private set; }
        /// <summary>What the player must accept in the LegalRequired state. Empty when it could not be loaded.</summary>
        public LegalDocument[] LegalDocuments { get; private set; } = Array.Empty<LegalDocument>();
        public bool Busy => AccountBusy || State == AuthenticationState.SigningIn || State == AuthenticationState.SigningOut;

        /// <summary>Which codes the player can enter in the VerificationRequired state.</summary>
        public bool CanUseAuthenticator => auth.Challenge?.Authenticator == true;
        public bool CanUseBackupCode => auth.Challenge?.BackupCode == true;

        public ApiClient Api => configured ? client.Api : null;
        public string PlayerId => auth.PlayerId;
        public string ProfileName => profile.DisplayName;
        public string AvatarUrl => profile.AvatarUrl;
        public bool OnlineServicesFailed => profile.State == ProfileState.Failed || lobby.State == LobbyState.Failed;

        public event Action Changed;

        public bool IsProviderVisible(LoginMethod method, RuntimePlatform platform) =>
            showNativeProviders &&
            ((method == LoginMethod.Google && platform == RuntimePlatform.Android) ||
             (method == LoginMethod.Apple && platform == RuntimePlatform.IPhonePlayer));

        public ProviderAuth Provider(LoginMethod method) =>
            method == LoginMethod.Google ? google : method == LoginMethod.Apple ? apple : null;

        public void Initialize()
        {
            if (initialized)
                return;
            initialized = true;
            try
            {
                configured = client.Initialize();
                if (configured)
                {
                    auth.Initialize(client);
                    lobby.Initialize(client);
                    profile.Initialize(client);
                    if (deletion) deletion.Initialize(client);
                    if (legal) legal.Initialize(client);
                    lobby.Changed += OnlineServicesChanged;
                    profile.Changed += OnlineServicesChanged;
                }
            }
            catch (Exception)
            {
                configured = false;
            }
            Status = configured ? "" : "Device login is not configured.";
            Changed?.Invoke();
        }

        public void Login() => StartLogin(LoginMethod.DeviceId, "", "");

        public void LoginWithEmail(string email, string password)
        {
            if (string.IsNullOrWhiteSpace(email) || string.IsNullOrEmpty(password))
            {
                LoginFailed = true;
                Status = "Enter your email and password.";
                Changed?.Invoke();
                return;
            }
            StartLogin(LoginMethod.Ags, email, password);
        }

        public void LoginWithProvider(LoginMethod method)
        {
            if (method == LoginMethod.Google || method == LoginMethod.Apple)
                StartLogin(method, "", "");
        }

        private void StartLogin(LoginMethod method, string email, string password)
        {
            Initialize();
            if (State != AuthenticationState.SignedOut || AccountBusy)
                return;
            if (!configured)
            {
                LoginFailed = true;
                Changed?.Invoke();
                return;
            }

            Method = method;
            cancelled = false;
            auth.ForgetChallenge();
            int current = ++operation;
            State = AuthenticationState.SigningIn;
            LoginFailed = false;
            Status = "Signing in…";
            Changed?.Invoke();

            void Queued()
            {
                if (current != operation || State != AuthenticationState.SigningIn)
                    return;
                Status = "Waiting in the login queue…";
                Changed?.Invoke();
            }
            void Completed(AccountActionResult result) => OnLoginCompleted(current, result);

            switch (method)
            {
                case LoginMethod.DeviceId:
                    auth.LoginWithDeviceId(Queued, Completed);
                    break;
                case LoginMethod.Ags:
                    auth.LoginWithEmail(email, password, Queued, Completed);
                    break;
                default:
                    // Get the native provider token first, then exchange it for an AGS session.
                    Provider(method).Request(credential =>
                    {
                        if (current != operation || State != AuthenticationState.SigningIn)
                            return;
                        if (cancelled || !credential.Result.Success)
                        {
                            cancelled |= credential.Result.Cancelled;
                            Completed(credential.Result.Success ? AccountActionResult.Cancel() : credential.Result);
                            return;
                        }
                        auth.LoginWithPlatform(method, credential.Token, Queued, Completed);
                    });
                    break;
            }
        }

        private void OnLoginCompleted(int current, AccountActionResult result)
        {
            if (current != operation || State != AuthenticationState.SigningIn)
                return;
            cancelled |= result.Cancelled;
            // AGS paused the sign-in for a two-step code, or the code was wrong and can be entered again.
            if (!result.Success && !cancelled && auth.Challenge != null)
            {
                State = AuthenticationState.VerificationRequired;
                LoginFailed = verifying;
                Status = result.Message;
                verifying = false;
                Changed?.Invoke();
                return;
            }
            verifying = false;
            if (!result.Success || cancelled)
            {
                auth.ForgetChallenge();
                FinishLogin(result);
                return;
            }
            // This comes first: AGS can withhold the token's permissions until the player accepts, and then every other
            // request fails. Always ask, because the token can say that the player complies when they don't.
            if (legal)
                LoadLegalDocuments();
            else
                CheckDeletion();
        }

        /// <summary>Sends the two-step code. Legal and deletion checks then run as after any login.</summary>
        /// <param name="backupCode">True for a one-time backup code, false for the authenticator app's code.</param>
        public void SubmitCode(string code, bool backupCode)
        {
            if (State != AuthenticationState.VerificationRequired || AccountBusy)
                return;
            code = (code ?? "").Trim();
            if (code.Length == 0)
            {
                LoginFailed = true;
                Status = backupCode ? "Enter one of your backup codes." : "Enter the 6-digit code from your authenticator app.";
                Changed?.Invoke();
                return;
            }
            int current = ++operation;
            cancelled = false;
            verifying = true;
            State = AuthenticationState.SigningIn;
            LoginFailed = false;
            Status = "Checking your code…";
            Changed?.Invoke();
            auth.Verify(backupCode, code, result => OnLoginCompleted(current, result));
        }

        /// <summary>Gives up on the two-step code and returns to the login menu.</summary>
        public void CancelVerification()
        {
            if (State != AuthenticationState.VerificationRequired)
                return;
            operation++;
            auth.ForgetChallenge();
            State = AuthenticationState.SignedOut;
            LoginFailed = false;
            Status = "";
            Changed?.Invoke();
        }

        private void LoadLegalDocuments()
        {
            int current = operation;
            var state = State;
            Status = "Checking your account…";
            Changed?.Invoke();
            legal.ReadPending(documents =>
            {
                if (current != operation || State != state)
                    return;
                if (cancelled)
                {
                    auth.ClearLocalSession();
                    FinishLogin(AccountActionResult.Cancel());
                    return;
                }
                AccountBusy = false;
                if (documents?.Length == 0 && legal.Complies)
                {
                    State = AuthenticationState.SigningIn;
                    LoginFailed = false;
                    CheckDeletion();
                    return;
                }
                State = AuthenticationState.LegalRequired;
                // Never ask a player to accept something they can't read.
                bool missingPage = documents != null && Array.Exists(documents, document => document.Url == null);
                LoginFailed = documents == null || missingPage;
                LegalDocuments = LoginFailed ? Array.Empty<LegalDocument>() : documents;
                Status = missingPage ? "A document isn't available right now. Please try again later." :
                    LoginFailed ? "The documents could not be loaded. Check your connection and try again." : "";
                // Everything is already accepted, so only the token is out of date.
                if (documents?.Length == 0)
                    SendAcceptance();
                else
                    Changed?.Invoke();
            });
        }

        public void RetryLegal()
        {
            if (State != AuthenticationState.LegalRequired || AccountBusy)
                return;
            AccountBusy = true;
            LoginFailed = false;
            LoadLegalDocuments();
        }

        /// <summary>Accepts the documents on screen, then continues the sign-in.</summary>
        public void AcceptLegal()
        {
            if (State == AuthenticationState.LegalRequired && !AccountBusy && LegalDocuments.Length > 0)
                SendAcceptance();
        }

        private void SendAcceptance()
        {
            int current = operation;
            AccountBusy = true;
            LoginFailed = false;
            Changed?.Invoke();
            legal.Accept(LegalDocuments, result =>
            {
                if (current != operation || State != AuthenticationState.LegalRequired)
                    return;
                AccountBusy = false;
                // After a failure, Retry reads them again: AGS may have recorded the acceptance already.
                LegalDocuments = Array.Empty<LegalDocument>();
                if (result.Success)
                {
                    State = AuthenticationState.SigningIn;
                    CheckDeletion();
                    return;
                }
                LoginFailed = true;
                Status = result.Message;
                Changed?.Invoke();
            });
        }

        private void CheckDeletion()
        {
            int current = operation;
            var result = AccountActionResult.Ok();
            if (!deletion)
            {
                FinishLogin(result);
                return;
            }
            // Ask before anything loads. A failed check lets the player in, so it never locks anyone out.
            Status = "Checking your account…";
            Changed?.Invoke();
            deletion.ReadSchedule(date =>
            {
                if (current != operation || State != AuthenticationState.SigningIn)
                    return;
                if (cancelled || !date.HasValue)
                {
                    if (cancelled) auth.ClearLocalSession();
                    FinishLogin(result);
                    return;
                }
                DeletionDate = date.Value;
                State = AuthenticationState.DeletionScheduled;
                Status = "";
                Changed?.Invoke();
            });
        }

        private void FinishLogin(AccountActionResult result)
        {
            bool success = result.Success && !cancelled;
            State = success ? AuthenticationState.SignedIn : AuthenticationState.SignedOut;
            LoginFailed = !success && !cancelled;
            Status = success ? $"{Method} · Signed in" :
                cancelled ? "" :
                string.IsNullOrEmpty(result.Message) ? "Please check your connection and try again." : result.Message;
            Changed?.Invoke();
            if (success)
                RetryOnlineServices();
        }

        /// <summary>Cancels the scheduled deletion, then continues the sign-in.</summary>
        public void KeepAccount()
        {
            if (State != AuthenticationState.DeletionScheduled || AccountBusy)
                return;
            int current = operation;
            AccountBusy = true;
            LoginFailed = false;
            Changed?.Invoke();
            deletion.Cancel(result =>
            {
                if (current != operation || State != AuthenticationState.DeletionScheduled)
                    return;
                AccountBusy = false;
                if (result.Success)
                {
                    FinishLogin(result);
                    return;
                }
                LoginFailed = true;
                Status = result.Message;
                Changed?.Invoke();
            });
        }

        /// <summary>Signs out on this device after AGS accepted a deletion. Sends no logout request.</summary>
        /// <remarks>
        /// A new deletion request ends the session on the server. After an "already requested" answer,
        /// AccountDeletionWrapper has already sent the logout before this runs.
        /// </remarks>
        public void EndDeletedSession()
        {
            if (State != AuthenticationState.SignedIn)
                return;
            operation++;
            State = AuthenticationState.SigningOut;
            AccountBusy = false;
            lobby.Disconnect();
            profile.Clear();
            auth.ClearLocalSession();
            State = AuthenticationState.SignedOut;
            LoginFailed = false;
            Status = "";
            Changed?.Invoke();
        }

        /// <summary>Starts Lobby and profile loading. Each skips itself when it is already ready or loading.</summary>
        public void RetryOnlineServices()
        {
            if (State != AuthenticationState.SignedIn)
                return;
            lobby.Connect();
            profile.Load();
        }

        /// <summary>Re-reads the player's name without clearing the one on screen.</summary>
        public void RefreshProfile()
        {
            if (State == AuthenticationState.SignedIn && !AccountBusy)
                profile.Refresh();
        }

        public void RefreshIdentity()
        {
            profile.Clear();
            profile.Load();
        }

        /// <summary>Account changes (link, upgrade) block login/logout until they settle.</summary>
        public bool TryBeginAccountOperation()
        {
            if (State != AuthenticationState.SignedIn || AccountBusy)
                return false;
            AccountBusy = true;
            return true;
        }

        public void EndAccountOperation()
        {
            AccountBusy = false;
            Changed?.Invoke();
        }

        public void Logout()
        {
            if ((State != AuthenticationState.SignedIn && State != AuthenticationState.DeletionScheduled &&
                 State != AuthenticationState.LegalRequired) || AccountBusy)
                return;
            int current = ++operation;
            State = AuthenticationState.SigningOut;
            LoginFailed = false;
            Status = "Signing out…";
            Changed?.Invoke();
            lobby.Disconnect();
            profile.Clear();
            auth.Logout(success =>
            {
                if (current != operation || State != AuthenticationState.SigningOut)
                    return;
                State = AuthenticationState.SignedOut;
                Status = success ? "" : "Signed out on this device. Server sign-out could not be confirmed.";
                Changed?.Invoke();
            });
        }

        public void CancelPending()
        {
            if (State != AuthenticationState.SigningIn)
                return;
            cancelled = true;
            Provider(Method)?.CancelPending();
            auth.CancelPending();
            if (State == AuthenticationState.SigningIn)
            {
                Status = "Cancelling login…";
                Changed?.Invoke();
            }
        }

        private void OnlineServicesChanged()
        {
            if (State == AuthenticationState.SignedIn)
                Changed?.Invoke();
        }

        private void Update()
        {
            google.DeliverCompletions();
            apple.DeliverCompletions();
        }

        private void OnDestroy()
        {
            CancelPending();
            if (lobby)
            {
                lobby.Changed -= OnlineServicesChanged;
                lobby.Disconnect();
            }
            if (profile)
            {
                profile.Changed -= OnlineServicesChanged;
                profile.Clear();
            }
        }
    }
}

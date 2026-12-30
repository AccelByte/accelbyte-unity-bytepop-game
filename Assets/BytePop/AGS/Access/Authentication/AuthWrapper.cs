using System;
using System.Threading;
using AccelByte.Api;
using AccelByte.Core;
using AccelByte.Models;
using UnityEngine;

namespace BytePop.AGS.Access.Authentication
{
    /// <summary>A sign-in that AGS has paused until the player enters a two-step code. Never serialize it.</summary>
    public sealed class LoginChallenge
    {
        public string Token;
        public bool Authenticator, BackupCode;
    }

    /// <summary>AGS IAM login and logout. LoginController owns the flow; this class only talks to the SDK.</summary>
    public class AuthWrapper : MonoBehaviour
    {
        private const int LoginTimeoutMs = 30000;

        protected AgsClient client;
        private User user;
        private CancellationTokenSource pending;

        public string PlayerId { get; protected set; } = "";
        /// <summary>Set when the last login needs a two-step code. Cleared by a new login, a verified code or <see cref="ForgetChallenge"/>.</summary>
        public LoginChallenge Challenge { get; protected set; }

        public virtual void Initialize(AgsClient sharedClient)
        {
            client = sharedClient;
            user = client.Api.GetUser();
            ClearLocalSession();
        }

        public virtual void LoginWithDeviceId(Action queued, Action<AccountActionResult> completed) =>
            RunLogin(completed, (token, cancelled, finish) => user.LoginWithDeviceIdV4(
                new LoginWithDeviceIdV4OptionalParameters
                {
                    CancellationToken = token,
                    LoginTimeout = new LoginV4Timeout(LoginTimeoutMs),
                    OnQueueUpdatedEvent = _ => queued(),
                    OnCancelledEvent = cancelled
                }, finish));

        public virtual void LoginWithEmail(string email, string password, Action queued, Action<AccountActionResult> completed) =>
            RunLogin(completed, (token, cancelled, finish) => user.LoginWithEmailV4(email.Trim(), password,
                new LoginWithEmailV4OptionalParameters
                {
                    CancellationToken = token,
                    LoginTimeout = new LoginV4Timeout(LoginTimeoutMs),
                    RememberMe = false,
                    OnQueueUpdatedEvent = _ => queued(),
                    OnCancelledEvent = cancelled
                }, finish));

        public virtual void LoginWithPlatform(LoginMethod method, string providerToken, Action queued, Action<AccountActionResult> completed)
        {
            var platform = new LoginPlatformType(method == LoginMethod.Google ? PlatformType.Google : PlatformType.Apple);
            RunLogin(completed, (token, cancelled, finish) => user.LoginWithOtherPlatformV4(platform, providerToken,
                new LoginWithOtherPlatformV4OptionalParameters
                {
                    CreateHeadless = true,
                    CancellationToken = token,
                    LoginTimeout = new LoginV4Timeout(LoginTimeoutMs),
                    OnQueueUpdatedEvent = _ => queued(),
                    OnCancelledEvent = cancelled
                }, finish));
        }

        /// <summary>Answers <see cref="Challenge"/>. A wrong code keeps the challenge, so the player can try again.</summary>
        public virtual void Verify(bool backupCode, string code, Action<AccountActionResult> completed)
        {
            var challenge = Challenge;
            if (challenge == null)
            {
                completed(AccountActionResult.Fail("This sign-in has expired. Go back and log in again."));
                return;
            }
            var factor = backupCode ? TwoFAFactorType.BACKUPCODE : TwoFAFactorType.AUTHENTICATOR;
            // The SDK saves the session from this answer the same way it does after a login.
            RunLogin(completed, (token, cancelled, finish) => user.Verify2FACode(challenge.Token, factor, code.Trim(), finish),
                challenge);
        }

        public virtual void ForgetChallenge() => Challenge = null;

        /// <summary>Runs one login request at a time and settles it exactly once: success, failure or cancel.</summary>
        /// <param name="verifying">The challenge being answered, or null for a new login.</param>
        private void RunLogin(Action<AccountActionResult> completed,
            Action<CancellationToken, Action, ResultCallback<TokenData, OAuthError>> send, LoginChallenge verifying = null)
        {
            if (pending != null)
                return;
            Challenge = verifying;
            if (Application.internetReachability == NetworkReachability.NotReachable)
            {
                completed(AccountActionResult.Fail("Please check your connection and try again."));
                return;
            }

            var request = new CancellationTokenSource();
            pending = request;
            bool settled = false;

            void Finish(AccountActionResult result)
            {
                if (settled)
                    return;
                settled = true;
                pending = null;
                if (request.IsCancellationRequested)
                    result = AccountActionResult.Cancel();
                request.Dispose();
                if (!result.Success)
                    ClearLocalSession();
                completed(result);
            }

            void OnCancelled()
            {
                if (settled)
                    return;
                request.Cancel();
                Finish(AccountActionResult.Cancel());
            }

            try
            {
                send(request.Token, OnCancelled, result =>
                {
                    if (settled)
                        return;
                    if (result.IsError)
                    {
                        if (result.Error.error_description == "Queue timeout")
                            ResetUser();
                        if (!string.IsNullOrEmpty(result.Error.mfa_token))
                            Challenge = ToChallenge(result.Error);
                        else if (verifying != null && Expired(result.Error))
                            Challenge = null;
                        Finish(AccountActionResult.Fail(verifying != null ? CodeError(result.Error) : LoginError(result.Error)));
                        return;
                    }
                    Challenge = null;
                    PlayerId = result.Value.user_id;
                    Finish(AccountActionResult.Ok());
                });
            }
            catch (Exception)
            {
                Finish(AccountActionResult.Fail("Sign-in could not be completed. Please try again."));
            }
        }

        // After a login-queue timeout the SDK's cached User wrapper cannot log in again, so replace it.
        private void ResetUser()
        {
            client.Api.wrapperBaseCollection.Remove(typeof(User).FullName);
            user = client.Api.GetUser();
        }

        internal static LoginChallenge ToChallenge(OAuthError error)
        {
            var factors = error.factors ?? Array.Empty<string>();
            bool Has(TwoFAFactorType factor) =>
                Array.Exists(factors, f => f == factor.GetString()) || error.default_factor == factor.GetString();
            bool authenticator = Has(TwoFAFactorType.AUTHENTICATOR), backupCode = Has(TwoFAFactorType.BACKUPCODE);
            // An empty list should not happen; offer the authenticator so the player still has a way in.
            return new LoginChallenge { Token = error.mfa_token, Authenticator = authenticator || !backupCode, BackupCode = backupCode };
        }

        private static string LoginError(OAuthError error)
        {
            if (!string.IsNullOrEmpty(error.mfa_token))
                return "Enter the code from your authenticator app.";
            string code = error.error ?? "";
            bool needsMfa = code.IndexOf("mfa", StringComparison.OrdinalIgnoreCase) >= 0
                || code.IndexOf("2fa", StringComparison.OrdinalIgnoreCase) >= 0;
            return needsMfa
                ? "This account needs a two-step code, but AGS did not ask for one. Please try again."
                : "Sign-in failed. Check your credentials, connection and account requirements.";
        }

        private static string Describe(OAuthError error) => (error.error + " " + error.error_description).ToLowerInvariant();

        // AGS answers invalid_mfa_token when the sign-in is over, and invalid_code when only the code is wrong.
        internal static bool Expired(OAuthError error)
        {
            string text = Describe(error);
            return text.Contains("expire") || text.Contains("mfa_token");
        }

        internal static string CodeError(OAuthError error)
        {
            if (Expired(error))
                return "This sign-in has expired. Log in again.";
            string text = Describe(error);
            if (text.Contains("network") || text.Contains("timeout") || text.Contains("timed out"))
                return "Could not reach the server. Check your connection and try again.";
            return "That code didn't work. Check it and try again.";
        }

        /// <summary>Signs out on the server. The local session is cleared whatever the server answers.</summary>
        public virtual void Logout(Action<bool> completed)
        {
            bool settled = false;
            void Finish(bool ok)
            {
                if (settled)
                    return;
                settled = true;
                ClearLocalSession();
                completed(ok);
            }

            try { user.Logout(result => Finish(!result.IsError)); }
            catch (Exception) { Finish(false); }
        }

        public virtual void CancelPending() => pending?.Cancel();

        public virtual void ClearLocalSession()
        {
            user?.Session.ClearSession(true);
            PlayerId = "";
        }

        private void OnDestroy() => CancelPending();
    }
}

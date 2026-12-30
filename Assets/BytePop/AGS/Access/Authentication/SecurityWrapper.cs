using System;
using AccelByte.Api;
using AccelByte.Core;
using AccelByte.Models;
using BytePop.AGS.Access.AccountLinking;
using UnityEngine;

namespace BytePop.AGS.Access.Authentication
{
    /// <summary>What the player needs to add this game to an authenticator app.</summary>
    public sealed class AuthenticatorSetup
    {
        public string Key;
    }

    /// <summary>The two-step factors turned on for the signed-in player.</summary>
    public sealed class TwoStepStatus
    {
        public bool Authenticator, BackupCodes;
    }

    /// <summary>
    /// Password reset and two-step verification through the AGS IAM SDK. Reset works signed out; the two-step
    /// calls need a session. Never changes which player is signed in.
    /// </summary>
    public class SecurityWrapper : MonoBehaviour
    {
        private AgsClient client;

        public virtual void Initialize(AgsClient sharedClient) => client = sharedClient;

        private User User => client.Api.GetUser();

        /// <summary>Emails a reset code. Succeeds for an address without an account too, so nobody can use it to find accounts.</summary>
        public virtual void SendResetCode(string email, Action<AccountActionResult> completed) =>
            Run(completed, "The code could not be sent. Check your connection and email address, then retry.",
                done => User.SendResetPasswordCode(email, result => done(HideUnknownEmail(result, Result.CreateOk()))), email);

        public virtual void ResetPassword(string email, string code, string password, Action<AccountActionResult> completed) =>
            Run(completed, "Your password could not be changed. Check the code, then retry.",
                done => User.ResetPassword(code, email, password, result => done(HideUnknownEmail(result, WrongResetCode))), email, code, password);

        // What AGS answers when the address has an account but the code is wrong.
        internal static Result WrongResetCode =>
            Result.CreateError(ErrorCode.BadRequest, "unable to reset password: code not match, userID: undefined");

        // AGS answers "user not found" for an address without an account. Give the answer a real account would get.
        internal static Result HideUnknownEmail(Result result, Result sameAsRealAccount) =>
            result.IsError && result.Error.Code == ErrorCode.UserNotFound ? sameAsRealAccount : result;

        /// <summary>Reads the namespace's password rules for form hints. Gives null when they can't be read.</summary>
        public virtual void ReadRules(Action<UpgradeRequirements> completed)
        {
            try
            {
                var options = new GetInputValidationsByNamespaceOptionalParameters
                {
                    LanguageCode = BytePopDeployment.Current.Locale.language,
                    DefaultOnEmpty = true
                };
                User.GetInputValidationsByNamespace(options, rules =>
                    completed(rules.IsError ? null : AccountLinkingWrapper.MapRequirements(rules.Value)));
            }
            catch (Exception)
            {
                completed(null);
            }
        }

        /// <summary>Reads which factors are on. AGS answers with an error when none are, which counts as off.</summary>
        public virtual void ReadTwoStep(Action<AccountActionResult, TwoStepStatus> completed)
        {
            try
            {
                User.GetUserEnabledFactors(result =>
                {
                    if (result.IsError)
                    {
                        int status = (int)result.Error.Code;
                        bool saysOff = Mentions(result.Error, "not enabled", "no factor");
                        // A wrong address also answers 404, often with "page not found".
                        if (status == 404 && !saysOff)
                            Debug.LogWarning("AGS answered 404 for the two-step status, so it shows as off. If that's wrong, check the IAM client and that this AGS supports player 2FA.");
                        if (status == 404 || saysOff || Mentions(result.Error, "not found"))
                            completed(AccountActionResult.Ok(), new TwoStepStatus());
                        else
                            completed(Format(result.Error, "Two-step verification could not be loaded. Please retry."), null);
                        return;
                    }
                    var enabled = result.Value?.enabled ?? Array.Empty<string>();
                    completed(AccountActionResult.Ok(), new TwoStepStatus
                    {
                        Authenticator = Array.Exists(enabled, f => f == TwoFAFactorType.AUTHENTICATOR.GetString()),
                        BackupCodes = Array.Exists(enabled, f => f == TwoFAFactorType.BACKUPCODE.GetString())
                    });
                });
            }
            catch (Exception)
            {
                completed(AccountActionResult.Fail("Two-step verification could not be loaded. Please retry."), null);
            }
        }

        public virtual void CreateAuthenticatorKey(Action<AccountActionResult, AuthenticatorSetup> completed)
        {
            const string failed = "The setup key could not be created. Please retry.";
            try
            {
                User.GenerateSecretKeyFor3rdPartyAuthenticateApp(result => completed(
                    result.IsError ? Format(result.Error, failed) : AccountActionResult.Ok(),
                    result.IsError ? null : new AuthenticatorSetup { Key = result.Value.secretKey }));
            }
            catch (Exception)
            {
                completed(AccountActionResult.Fail(failed), null);
            }
        }

        public virtual void EnableAuthenticator(string code, Action<AccountActionResult> completed) =>
            Run(completed, "That code didn't work. Enter the code your authenticator app shows now.",
                done => User.Enable2FAAuthenticator(code, done), code);

        public virtual void DisableAuthenticator(Action<AccountActionResult> completed) =>
            Run(completed, "Two-step verification could not be turned off. Please retry.",
                done => User.Disable2FAAuthenticator(done));

        /// <summary>Turns backup codes on and returns them. Some AGS versions email them instead, so the list can be empty.</summary>
        public virtual void EnableBackupCodes(Action<AccountActionResult, string[]> completed) =>
            Codes(completed, "Backup codes could not be created. Please retry.", done => User.Enable2FABackupCodes(done));

        public virtual void ReadBackupCodes(Action<AccountActionResult, string[]> completed) =>
            Codes(completed, "Backup codes could not be loaded. Please retry.", done => User.GetBackUpCode(done));

        public virtual void DisableBackupCodes(Action<AccountActionResult> completed) =>
            Run(completed, "Backup codes could not be turned off. Please retry.",
                done => User.Disable2FABackupCodes(done));

        private void Codes(Action<AccountActionResult, string[]> completed, string failed, Action<ResultCallback<TwoFACode>> send)
        {
            try
            {
                send(result => completed(
                    result.IsError ? Format(result.Error, failed) : AccountActionResult.Ok(),
                    result.IsError ? null : result.Value?.validCodes ?? Array.Empty<string>()));
            }
            catch (Exception)
            {
                completed(AccountActionResult.Fail(failed), null);
            }
        }

        private static void Run(Action<AccountActionResult> completed, string failed, Action<ResultCallback> send,
            params string[] submitted)
        {
            try
            {
                send(result => completed(result.IsError ? Format(result.Error, failed, submitted) : AccountActionResult.Ok()));
            }
            catch (Exception)
            {
                completed(AccountActionResult.Fail(failed));
            }
        }

        private const string Unavailable = "Two-step verification isn't available for this game yet.";

        // AGS answers 20024 "not implemented" when player two-step verification isn't offered in this environment,
        // even with the IAM client's Two-Factor Authentication setting on.
        private static AccountActionResult Format(Error error, string fallback, params string[] submitted) =>
            (int)error.Code == 20024 || Mentions(error, "not implemented")
                ? AccountActionResult.Fail(Unavailable)
                : AccountErrorMessages.Format(error, null, fallback, submitted);

        private static bool Mentions(Error error, params string[] words)
        {
            string text = (error?.Message ?? "").ToLowerInvariant();
            return Array.Exists(words, text.Contains);
        }
    }
}

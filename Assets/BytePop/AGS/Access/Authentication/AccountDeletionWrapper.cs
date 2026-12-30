using System;
using AccelByte.Core;
using UnityEngine;

namespace BytePop.AGS.Access.Authentication
{
    /// <summary>Requests, reads and cancels the deletion of the signed-in player's AGS account.</summary>
    /// <remarks>
    /// AGS deletes the account after a waiting period. The player can still sign in until then, and can cancel.
    /// The request covers the whole publisher account, not only this game.
    /// The submit methods also give the deletion date. It is null after a failure, or when AGS has a date but it cannot be read.
    /// </remarks>
    public class AccountDeletionWrapper : MonoBehaviour
    {
        /// <summary>How long AGS waits. Used for texts, and for the date of a new request because AGS does not return one.</summary>
        public const int WaitingDays = 28;

        private const int AlreadyRequested = 13270;
        private const string Failed = "Your account could not be deleted. Check your connection and try again.";

        private AgsClient client;

        public virtual void Initialize(AgsClient sharedClient) => client = sharedClient;

        /// <summary>For an account with an email and password. A successful request ends every session of the player.</summary>
        public virtual void SubmitWithPassword(string password, Action<AccountActionResult, DateTime?> completed)
        {
            try
            {
                client.Api.GetGdpr().SubmitAccountDeletion(password, result =>
                    Complete(result.Error, "Check your password and try again.", AccountField.Password, completed));
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                completed(AccountActionResult.Fail(Failed), null);
            }
        }

        /// <summary>For a guest account. AGS needs the token of the sign-in method again, to confirm the owner.</summary>
        /// <param name="token">A fresh Google or Apple token. Ignored for Device ID.</param>
        public virtual void SubmitWithPlatform(LoginMethod method, string token, Action<AccountActionResult, DateTime?> completed)
        {
            try
            {
                // For Device ID, the token is the device ID that this session signed in with.
                if (method == LoginMethod.DeviceId)
                    token = client.Api.GetUser().Session.PlatformUserId;
                string platform = method == LoginMethod.DeviceId ? "device" : method.ToString().ToLowerInvariant();
                client.Api.GetGdpr().SubmitAccountDeletionPlatformId(platform, token, result =>
                    Complete(result.Error, "Sign in with the same account you play with, then try again.", AccountField.None, completed));
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                completed(AccountActionResult.Fail(Failed), null);
            }
        }

        /// <summary>Gives the deletion date, or null when none is scheduled or the status cannot be read.</summary>
        public virtual void ReadSchedule(Action<DateTime?> completed)
        {
            try
            {
                client.Api.GetGdpr().GetAccountDeletionStatus(result => completed(
                    !result.IsError && result.Value?.DeletionStatus == true ? result.Value.ExecutionDate : (DateTime?)null));
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                completed(null);
            }
        }

        public virtual void Cancel(Action<AccountActionResult> completed)
        {
            const string failed = "Your account could not be restored. Check your connection and try again.";
            try
            {
                client.Api.GetGdpr().CancelAccountDeletion(result =>
                    completed(result.IsError ? AccountActionResult.Fail(failed) : AccountActionResult.Ok()));
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                completed(AccountActionResult.Fail(failed));
            }
        }

        protected void Complete(Error error, string rejected, AccountField field, Action<AccountActionResult, DateTime?> completed)
        {
            if (error == null)
            {
                // AGS has ended the session by now, so the date can't be read any more.
                completed(AccountActionResult.Ok(), DateTime.UtcNow.AddDays(WaitingDays));
                return;
            }
            if ((int)error.Code == AlreadyRequested)
            {
                // An earlier request already did the job, maybe days ago. It kept this session open, so read its date,
                // then log out. Wait for the logout: the SDK clears the session when it succeeds, so a late answer
                // could end the next player's session.
                ReadSchedule(date => EndSession(() => completed(AccountActionResult.Ok(), date)));
                return;
            }
            completed(Rejected(error, rejected, field), null);
        }

        /// <summary>Asks AGS to end the session. Always completes, because the deletion counts whatever the answer.</summary>
        /// <remarks>
        /// In a test, AGS answered this logout but kept both tokens valid. That is waiting on the AGS team. The request
        /// is still sent, so the session ends on the server whenever AGS supports it.
        /// </remarks>
        protected virtual void EndSession(Action completed)
        {
            try
            {
                client.Api.GetUser().Logout(result =>
                {
                    if (result.IsError)
                        Debug.LogWarning($"AGS did not confirm the logout after the deletion request: {result.Error.Code}");
                    completed();
                });
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                completed();
            }
        }

        private static AccountActionResult Rejected(Error error, string rejected, AccountField field)
        {
            int code = (int)error.Code;
            Debug.LogWarning($"AGS did not accept the account deletion: {code}");
            bool unreachable = error.Code == ErrorCode.NetworkError || code == 408 || code == 429 || (code >= 500 && code <= 599);
            return unreachable ? AccountActionResult.Fail(Failed)
                : AccountActionResult.Fail("AGS could not confirm this account. " + rejected, field);
        }
    }
}

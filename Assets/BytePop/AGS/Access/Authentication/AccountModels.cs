namespace BytePop.AGS.Access.Authentication
{
    public enum LoginMethod { DeviceId, Ags, Google, Apple }

    public enum AccountField { None, Username, Email, Password, Confirmation, Code }

    public readonly struct AccountActionResult
    {
        public bool Success { get; }
        public bool Cancelled { get; }
        public string Message { get; }
        public AccountField Field { get; }

        private AccountActionResult(bool success, bool cancelled, string message, AccountField field = AccountField.None)
        {
            Success = success;
            Cancelled = cancelled;
            Message = message ?? "";
            Field = field;
        }

        public static AccountActionResult Ok(string message = "") => new AccountActionResult(true, false, message);
        public static AccountActionResult Cancel() => new AccountActionResult(false, true, "");
        public static AccountActionResult Fail(string message, AccountField field = AccountField.None) =>
            new AccountActionResult(false, false, message, field);
    }

    /// <summary>A native provider token. Only controllers and wrappers see it: never serialize it or pass it to views.</summary>
    public readonly struct ProviderCredential
    {
        public AccountActionResult Result { get; }
        public string Token { get; }

        public ProviderCredential(AccountActionResult result, string token = "")
        {
            Result = result;
            Token = token;
        }
    }

    public enum UnlinkSafety { Blocked, AllowedThisDeviceOnly, Allowed }

    public sealed class AccountSummary
    {
        public string PlayerId, Email, DisplayName;
        public UpgradeRequirements Requirements;
        public bool GoogleLinked, AppleLinked, DeviceLinked, EmailVerified;
        public bool CanUpgrade => string.IsNullOrWhiteSpace(Email);

        public bool IsLinked(LoginMethod method) =>
            method == LoginMethod.Google ? GoogleLinked : method == LoginMethod.Apple && AppleLinked;

        /// <summary>
        /// Whether the player can still sign in after unlinking this provider. AGS keeps an account that has no
        /// sign-in method left, but nobody can open it again, so the last one must never be unlinked.
        /// </summary>
        /// <param name="session">How the current session signed in.</param>
        public UnlinkSafety CheckUnlink(LoginMethod method, LoginMethod session)
        {
            if (!IsLinked(method))
                return UnlinkSafety.Blocked;
            bool otherLinked = method == LoginMethod.Google ? AppleLinked : GoogleLinked;
            if (otherLinked || (!CanUpgrade && EmailVerified))
                return UnlinkSafety.Allowed;
            // A device link may belong to another phone; a device ID session proves it works on this one.
            return DeviceLinked && session == LoginMethod.DeviceId
                ? UnlinkSafety.AllowedThisDeviceOnly
                : UnlinkSafety.Blocked;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using AccelByte.Core;
using Newtonsoft.Json;
using BytePop.AGS.Access.Authentication;

namespace BytePop.AGS.Access.AccountLinking
{
    /// <summary>
    /// Turns an account-upgrade SDK error into a message with a recovery action. A readable backend reason is
    /// kept, with submitted values, identifiers and tokens removed; raw payloads are never shown or logged.
    /// </summary>
    public static class AccountErrorMessages
    {
        private const int MaxDepth = 8;
        private const int MaxReasonLength = 400;
        private const string NameTaken = "This name is already taken. Choose a different username.";

        public static AccountActionResult Format(Error error, UpgradeRequirements requirements, bool sendingCode = false,
            params string[] submittedValues) =>
            Format(error, requirements, sendingCode
                ? "The code could not be sent. Check your connection and email address, then retry."
                : "The upgrade could not be completed. Retry shortly; if it keeps failing, reopen Link Account to refresh your account details.",
                submittedValues);

        /// <param name="fallback">What to say when the error is not recognized and the backend gave no readable reason.</param>
        public static AccountActionResult Format(Error error, UpgradeRequirements requirements, string fallback,
            params string[] submittedValues)
        {
            var chain = Chain(error).ToArray();
            string backend = BackendReason(chain, submittedValues);
            AccountActionResult Fail(string action, AccountField field = AccountField.None) =>
                AccountActionResult.Fail(string.IsNullOrEmpty(backend) ? action : backend + "\n" + action, field);

            foreach (var e in chain)
            {
                var known = FromCode(e);
                if (known.HasValue)
                    return Fail(known.Value.action, known.Value.field);
            }

            string details = Details(chain);
            bool alreadyUsed = Regex.IsMatch(details, @"already|taken|duplicate|in use");
            if (details.Contains("username") && alreadyUsed)
                return Fail(NameTaken, AccountField.Username);
            if (details.Contains("email") && alreadyUsed)
                return Fail("This address belongs to another account. Use another email, or go back and log in with AGS.", AccountField.Email);
            if (Regex.IsMatch(details, @"unique.?display.?name|display.?name"))
                return Fail("Your username is also used for both display names. Correct Username and retry.", AccountField.Username);
            if (Regex.IsMatch(details, @"\b(code|verification|otp)\b") && Regex.IsMatch(details, @"invalid|expired|expire|incorrect|mismatch|code not match"))
                return Fail("Code: the verification code is invalid or expired. Use Send Code to get a new one, then retry.", AccountField.Code);
            foreach (var field in new[] { AccountField.Password, AccountField.Username, AccountField.Email })
            {
                if (details.Contains(field.ToString().ToLowerInvariant()))
                    return Fail($"{field}: {FieldHint(field, requirements)}", field);
            }

            // A readable backend reason is better than our generic text, even when we cannot classify it.
            if (!string.IsNullOrEmpty(backend))
                return AccountActionResult.Fail(backend);
            return Fail(fallback);
        }

        private static IEnumerable<Error> Chain(Error error)
        {
            int depth = 0;
            for (var e = error; e != null && depth++ < MaxDepth; e = e.InnerError)
                yield return e;
        }

        private static (string action, AccountField field)? FromCode(Error e)
        {
            int status = (int)e.Code;
            if (e.Code == ErrorCode.EmailAlreadyUsed)
                return ("Use another email, or go back and log in with AGS.", AccountField.Email);
            if (e.Code == ErrorCode.UserNameAlreadyUsedException || e.Code == ErrorCode.UniqueDisplayNameAlreadyExists)
                return (NameTaken, AccountField.Username);
            if (e.Code == ErrorCode.NetworkError || status == 408 || status == 504)
                return ("Could not reach the account service. Check your connection and try again.", AccountField.None);
            if (status == 429)
                return ("Too many requests. Wait a moment before trying again.", AccountField.None);
            if (status == 401)
                return ("Your session has expired. Log out and log in again before retrying.", AccountField.None);
            if (status >= 500 && status <= 599)
                return ("The account service is temporarily unavailable. Please try again shortly.", AccountField.None);
            return null;
        }

        // Lower-case text used only to classify the error; it is never displayed or logged.
        private static string Details(IEnumerable<Error> chain)
        {
            var parts = new List<string>();
            foreach (var e in chain)
            {
                parts.Add(e.Message);
                try
                {
                    if (e.messageVariables != null)
                        parts.Add(JsonConvert.SerializeObject(e.messageVariables));
                }
                catch (Exception) { }
            }
            return string.Join(" ", parts).ToLowerInvariant();
        }

        private static string FieldHint(AccountField field, UpgradeRequirements requirements)
        {
            string hint = requirements?.Hint(field);
            if (!string.IsNullOrEmpty(hint))
                return hint;
            return field == AccountField.Email
                ? "Enter a valid email address, such as name@example.com."
                : "Correct this field, then retry.";
        }

        /// <summary>The innermost readable message, made safe to display.</summary>
        private static string BackendReason(IEnumerable<Error> chain, string[] submittedValues)
        {
            string reason = chain.Select(e => e.Message?.Trim()).Where(IsReadable).LastOrDefault();
            if (string.IsNullOrEmpty(reason))
                return "";

            var detail = Regex.Match(reason, @"\bdetails\s*:\s*(.+)$", RegexOptions.IgnoreCase | RegexOptions.Singleline);
            if (detail.Success)
                reason = detail.Groups[1].Value;
            reason = Redact(reason, submittedValues);
            reason = reason.Replace("uniqueDisplayName", "Unique display name")
                .Replace("displayName", "Display name")
                .Replace("emailAddress", "Email");
            return reason.Length > MaxReasonLength ? reason.Substring(0, MaxReasonLength - 3) + "…" : reason;
        }

        // Skip empty text, raw JSON bodies and bare HTTP status phrases.
        private static bool IsReadable(string message) =>
            !string.IsNullOrEmpty(message)
            && !message.StartsWith("{") && !message.StartsWith("[")
            && !Regex.IsMatch(message, @"^(bad request|unknown error|internal server error|unauthorized|forbidden|error)$", RegexOptions.IgnoreCase);

        private static string Redact(string reason, string[] submittedValues)
        {
            foreach (var value in submittedValues ?? Array.Empty<string>())
            {
                if (!string.IsNullOrEmpty(value))
                    reason = reason.Replace(value, "[redacted]");
            }
            reason = Regex.Replace(reason, @"\b(?:user_?id|namespace|request_?id|trace_?id)\s*[:=]\s*[^,;\s]+[,;]?\s*", "", RegexOptions.IgnoreCase);
            reason = Regex.Replace(reason, @"\b[0-9a-f]{32}\b", "[redacted]", RegexOptions.IgnoreCase);
            reason = Regex.Replace(reason, @"\b(?:bearer|token|secret|authorization)\s*[:= ]\s*[^,;\s]+", "[redacted]", RegexOptions.IgnoreCase);
            reason = Regex.Replace(reason, @"\beyJ[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+(?:\.[A-Za-z0-9_-]+)?\b", "[redacted]"); // JWTs
            reason = Regex.Replace(reason, @"<[^>]*>", "");
            return Regex.Replace(reason, @"\s+", " ").Trim(' ', ':', ',', ';');
        }
    }
}

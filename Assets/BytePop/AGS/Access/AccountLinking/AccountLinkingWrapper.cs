using System;
using System.Linq;
using AccelByte.Api;
using AccelByte.Core;
using AccelByte.Models;
using BytePop.AGS.Access.Authentication;
using UnityEngine;

namespace BytePop.AGS.Access.AccountLinking
{
    /// <summary>Reads account details, links and unlinks Google/Apple, and upgrades a headless account. Never changes the signed-in session.</summary>
    public class AccountLinkingWrapper : MonoBehaviour
    {
        private const string LoadFailed = "Account details could not be loaded. Please retry.";

        private AgsClient client;
        private int generation;
        private UpgradeRequirements requirements;

        public virtual void Initialize(AgsClient sharedClient) => client = sharedClient;

        /// <summary>Reads the account, its platform links and the namespace's input rules, in that order.</summary>
        public virtual void Refresh(Action<AccountActionResult, AccountSummary> completed)
        {
            int current = ++generation;
            try
            {
                var user = client.Api.GetUser();
                var summary = new AccountSummary { PlayerId = user.Session.UserId };
                user.RefreshData(data =>
                {
                    if (current != generation)
                        return;
                    if (data.IsError)
                    {
                        completed(AccountActionResult.Fail(LoadFailed), null);
                        return;
                    }
                    summary.Email = data.Value.emailAddress;
                    summary.EmailVerified = data.Value.emailVerified;
                    summary.DisplayName = data.Value.displayName;
                    ReadLinks(user, summary, current, completed);
                }, true);
            }
            catch (Exception)
            {
                completed(AccountActionResult.Fail(LoadFailed), null);
            }
        }

        private void ReadLinks(User user, AccountSummary summary, int current, Action<AccountActionResult, AccountSummary> completed)
        {
            user.GetPlatformLinks(links =>
            {
                if (current != generation)
                    return;
                if (links.IsError)
                {
                    completed(AccountActionResult.Fail("Linked accounts could not be loaded. Please retry."), null);
                    return;
                }
                var platforms = links.Value?.data ?? Array.Empty<PlatformLink>();
                bool Linked(string id) => platforms.Any(p => string.Equals(p.platformId, id, StringComparison.OrdinalIgnoreCase));
                summary.GoogleLinked = Linked("google");
                summary.AppleLinked = Linked("apple");
                summary.DeviceLinked = Linked("device");
                ReadRules(user, summary, current, completed);
            });
        }

        // The rules only improve form hints, so a failure here still completes the refresh.
        private void ReadRules(User user, AccountSummary summary, int current, Action<AccountActionResult, AccountSummary> completed)
        {
            void Done(UpgradeRequirements rules)
            {
                requirements = rules;
                summary.Requirements = rules;
                completed(AccountActionResult.Ok(), summary);
            }

            try
            {
                var options = new GetInputValidationsByNamespaceOptionalParameters
                {
                    LanguageCode = BytePopDeployment.Current.Locale.language,
                    DefaultOnEmpty = true
                };
                user.GetInputValidationsByNamespace(options, rules =>
                {
                    if (current == generation)
                        Done(rules.IsError ? null : MapRequirements(rules.Value));
                });
            }
            catch (Exception)
            {
                Done(null);
            }
        }

        public virtual void Link(LoginMethod method, string providerToken, Action<AccountActionResult> completed)
        {
            var platform = method == LoginMethod.Google ? PlatformType.Google : PlatformType.Apple;
            try
            {
                client.Api.GetUser().LinkOtherPlatform(platform, providerToken, result => completed(result.IsError
                    ? AccountActionResult.Fail("Linking failed. This identity may already belong to another account. Your current account has not changed.")
                    : AccountActionResult.Ok()));
            }
            catch (Exception)
            {
                completed(AccountActionResult.Fail("Linking could not be completed. Your current account has not changed."));
            }
        }

        /// <summary>
        /// Removes the provider from this account in every namespace of the publisher. Callers must first check
        /// <see cref="AccountSummary.CheckUnlink"/>, because AGS does not protect the last sign-in method.
        /// </summary>
        public virtual void Unlink(LoginMethod method, Action<AccountActionResult> completed)
        {
            const string failed = "Unlinking could not be completed. Please retry.";
            var platform = method == LoginMethod.Google ? PlatformType.Google : PlatformType.Apple;
            try
            {
                client.Api.GetUser().UnlinkAllOtherPlatform(platform, result => completed(result.IsError
                    ? AccountActionResult.Fail(failed)
                    : AccountActionResult.Ok()));
            }
            catch (Exception)
            {
                completed(AccountActionResult.Fail(failed));
            }
        }

        public virtual void SendCode(string email, Action<AccountActionResult> completed)
        {
            try
            {
                client.Api.GetUser().SendUpgradeVerificationCode(email, result => completed(result.IsError
                    ? AccountErrorMessages.Format(result.Error, requirements, true, email)
                    : AccountActionResult.Ok()));
            }
            catch (Exception)
            {
                completed(AccountActionResult.Fail("Could not send the verification code. Please retry."));
            }
        }

        public virtual void Upgrade(string username, string email, string password, string code, Action<AccountActionResult> completed)
        {
            try
            {
                client.Api.GetUser().UpgradeAndVerifyHeadlessAccount(CreateUpgradeRequest(username, email, password, code),
                    result => completed(result.IsError
                        ? AccountErrorMessages.Format(result.Error, requirements, false, username, email, password, code)
                        : AccountActionResult.Ok()));
            }
            catch (Exception)
            {
                completed(AccountActionResult.Fail("Account upgrade could not be completed. Please retry."));
            }
        }

        public virtual void Clear()
        {
            generation++;
            requirements = null;
        }

        /// <summary>The form has one name field; it becomes the username and both display names.</summary>
        public static UpgradeAndVerifyHeadlessRequest CreateUpgradeRequest(string username, string email, string password, string code) =>
            new UpgradeAndVerifyHeadlessRequest
            {
                username = username,
                displayName = username,
                UniqueDisplayName = username,
                emailAddress = email,
                password = password,
                code = code
            };

        public static UpgradeRequirements MapRequirements(InputValidation input)
        {
            var result = new UpgradeRequirements();
            foreach (var entry in input?.data ?? Array.Empty<DataInputValidation>())
            {
                var v = entry.validation;
                if (v == null)
                    continue;
                var rule = new AccountFieldRule
                {
                    MinLength = v.minLength,
                    MaxLength = v.maxLength,
                    AllowSpace = v.allowSpace,
                    AllowUnicode = v.allowUnicode,
                    Pattern = v.regex,
                    MinCharacterTypes = v.minCharType,
                    MaxRepeatedLettersOrDigits = v.maxRepeatingAlphaNum,
                    MaxRepeatedSymbols = v.maxRepeatingSpecialCharacter
                };
                switch (entry.field)
                {
                    case "username": rule.Hint = NameHint(v); result.Username = rule; break;
                    case "displayName": rule.Hint = NameHint(v); result.DisplayName = rule; break;
                    case "uniqueDisplayName": rule.Hint = NameHint(v); result.UniqueDisplayName = rule; break;
                    case "password": rule.Hint = PasswordHint(v); result.Password = rule; break;
                    case "email": rule.Hint = "Use a valid email address, such as name@example.com."; result.Email = rule; break;
                }
            }
            return result;
        }

        private static string LengthHint(Validation v) =>
            v.minLength > 0 && v.maxLength > 0 ? $"{v.minLength}–{v.maxLength} characters. " :
            v.minLength > 0 ? $"At least {v.minLength} characters. " : "";

        private static string NameHint(Validation v)
        {
            string characters = v.allowUnicode ? "Letters" : "English letters";
            if (v.allowDigit)
                characters += ", numbers";
            if (v.specialCharacters?.Length > 0)
                characters += ", " + string.Join(" ", v.specialCharacters);
            return LengthHint(v) + characters + "."
                + (v.specialCharacterLocation == "middle" ? " Start/end with a letter or number." : "")
                + (v.allowSpace ? "" : " No spaces.");
        }

        private static string PasswordHint(Validation v)
        {
            bool sameRepeatLimit = v.maxRepeatingAlphaNum > 0 && v.maxRepeatingAlphaNum == v.maxRepeatingSpecialCharacter;
            return LengthHint(v)
                + (v.minCharType > 0 ? $"Use {v.minCharType} of: uppercase, lowercase, numbers, symbols. " : "")
                + (sameRepeatLimit ? $"No {v.maxRepeatingAlphaNum + 1} identical characters in a row. " : "")
                + (v.allowSpace ? "" : "No spaces.");
        }
    }
}

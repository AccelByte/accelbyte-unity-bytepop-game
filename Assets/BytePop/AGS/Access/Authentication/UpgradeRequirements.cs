using System;
using System.Linq;
using System.Text.RegularExpressions;

namespace BytePop.AGS.Access.Authentication
{
    /// <summary>One namespace input-validation rule, as returned by AGS IAM.</summary>
    public sealed class AccountFieldRule
    {
        public int MinLength, MaxLength, MinCharacterTypes, MaxRepeatedLettersOrDigits, MaxRepeatedSymbols;
        public bool AllowSpace, AllowUnicode;
        public string Pattern, Hint;

        /// <summary>Returns a readable problem, or null when the value is valid.</summary>
        public string Validate(string value)
        {
            if (MinLength > 0 && value.Length < MinLength)
                return $"Use at least {MinLength} characters.";
            if (MaxLength > 0 && value.Length > MaxLength)
                return $"Use no more than {MaxLength} characters.";
            if (!AllowSpace && value.Any(char.IsWhiteSpace))
                return "Whitespace is not allowed.";
            if (!AllowUnicode && value.Any(c => c > 127))
                return "Use English letters, numbers and the allowed symbols.";
            if (HasTooManyRepeats(value) || CharacterTypes(value) < MinCharacterTypes || !MatchesPattern(value))
                return Hint;
            return null;
        }

        private bool HasTooManyRepeats(string value)
        {
            int repeat = 0;
            char last = '\0';
            foreach (char c in value)
            {
                repeat = c == last ? repeat + 1 : 1;
                last = c;
                int limit = char.IsLetterOrDigit(c) ? MaxRepeatedLettersOrDigits : MaxRepeatedSymbols;
                if (limit > 0 && repeat > limit)
                    return true;
            }
            return false;
        }

        private static int CharacterTypes(string value)
        {
            bool upper = value.Any(char.IsUpper), lower = value.Any(char.IsLower), digit = value.Any(char.IsDigit);
            bool symbol = value.Any(c => !char.IsLetterOrDigit(c) && !char.IsWhiteSpace(c));
            return (upper ? 1 : 0) + (lower ? 1 : 0) + (digit ? 1 : 0) + (symbol ? 1 : 0);
        }

        // A malformed or slow server pattern is ignored; the structured rules above still apply.
        private bool MatchesPattern(string value)
        {
            if (string.IsNullOrEmpty(Pattern))
                return true;
            try { return Regex.IsMatch(value, Pattern, RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100)); }
            catch (ArgumentException) { return true; }
            catch (RegexMatchTimeoutException) { return true; }
        }
    }

    /// <summary>
    /// Upgrade-form rules. The form sends one name as username, display name and unique display name,
    /// so the Username field must satisfy all three rules at once.
    /// </summary>
    public sealed class UpgradeRequirements
    {
        private static readonly string[] NameLabels = { "username", "display name", "unique display name" };

        public AccountFieldRule Username, DisplayName, UniqueDisplayName, Email, Password;

        private AccountFieldRule[] NameRules => new[] { Username, DisplayName, UniqueDisplayName };

        public AccountFieldRule Get(AccountField field) =>
            field == AccountField.Username ? Username :
            field == AccountField.Email ? Email :
            field == AccountField.Password ? Password : null;

        public string Hint(AccountField field)
        {
            if (field != AccountField.Username)
                return Get(field)?.Hint ?? "";
            var (min, max) = NameBounds();
            string length = min > 0 && max > 0 ? $"{min}–{max} characters. " :
                min > 0 ? $"At least {min} characters. " :
                max > 0 ? $"Up to {max} characters. " : "";
            return length + "A–Z, a–z and 0–9 only; no spaces or symbols. Used for username and both display names.";
        }

        public string Validate(AccountField field, string value)
        {
            if (field != AccountField.Username)
            {
                var problem = Get(field)?.Validate(value);
                return string.IsNullOrEmpty(problem) ? null : $"{field}: {problem}";
            }

            var (min, max) = NameBounds();
            if (value.Length < min)
                return $"Username: use at least {min} characters for the shared name.";
            if (max > 0 && value.Length > max)
                return $"Username: use no more than {max} characters for the shared name.";
            if (!Regex.IsMatch(value, @"\A[A-Za-z0-9]+\z"))
                return "Username: use English letters and numbers only. No spaces or symbols; this value is also used for both display names.";
            var rules = NameRules;
            for (int i = 0; i < rules.Length; i++)
            {
                string issue = rules[i]?.Validate(value);
                if (!string.IsNullOrEmpty(issue))
                    return $"Username (also used as {NameLabels[i]}): {issue}";
            }
            return null;
        }

        // The shared name must fit every rule: the largest minimum and the smallest maximum.
        private (int min, int max) NameBounds()
        {
            int min = 0, max = 0;
            foreach (var rule in NameRules.Where(rule => rule != null))
            {
                min = Math.Max(min, rule.MinLength);
                if (rule.MaxLength > 0)
                    max = max == 0 ? rule.MaxLength : Math.Min(max, rule.MaxLength);
            }
            return (min, max);
        }
    }
}

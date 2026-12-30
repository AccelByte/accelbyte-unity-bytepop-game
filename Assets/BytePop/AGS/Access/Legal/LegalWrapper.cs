using System;
using System.Collections.Generic;
using System.Linq;
using AccelByte.Core;
using AccelByte.Models;
using BytePop.AGS.Access.Authentication;
using UnityEngine;

namespace BytePop.AGS.Access.Legal
{
    /// <summary>A required document the player has not accepted yet, in the text chosen for them.</summary>
    public sealed class LegalDocument
    {
        public string Name, Url, PolicyId, VersionId, TextId;
    }

    /// <summary>Reads the legal documents from AGS and records that the player accepted them.</summary>
    /// <remarks>AGS can give a player who has not accepted every required document a token without permissions.</remarks>
    public class LegalWrapper : MonoBehaviour
    {
        private const string Failed = "Your choice could not be saved. Check your connection and try again.";

        private AgsClient client;

        public virtual void Initialize(AgsClient sharedClient) => client = sharedClient;

        /// <summary>Whether the token says that the player complies. False means that it has no permissions.</summary>
        /// <remarks>True is not proof: AGS Legal can still list documents to accept. Only <see cref="ReadPending"/> is.</remarks>
        public virtual bool Complies => client.Api.GetUser().Session.IsComply;

        /// <summary>Gives the documents the player still has to accept, or null when they can't be read.</summary>
        public virtual void ReadPending(Action<LegalDocument[]> completed)
        {
            try
            {
                client.Api.GetAgreement().QueryLegalEligibilities(result =>
                {
                    if (result.IsError) Debug.LogWarning($"AGS did not return the legal documents: {(int)result.Error.Code}");
                    completed(result.IsError ? null : Pending(result.Value, BytePopDeployment.Current.Locale.language));
                });
            }
            catch (Exception) { completed(null); }
        }

        /// <summary>Accepts the documents, then renews the token if the current one has no permissions.
        /// AGS Legal decides what is left to accept, so a renewed token that still says it doesn't comply is not a failure.</summary>
        /// <param name="documents">May be empty when everything was accepted but the token is still the old one.</param>
        public virtual void Accept(LegalDocument[] documents, Action<AccountActionResult> completed)
        {
            if (documents.Length == 0)
            {
                RenewToken(completed);
                return;
            }
            var requests = documents.Select(document => new AcceptAgreementRequest
            {
                policyId = document.PolicyId,
                policyVersionId = document.VersionId,
                localizedPolicyVersionId = document.TextId,
                isAccepted = true
            }).ToArray();
            try
            {
                client.Api.GetAgreement().BulkAcceptPolicyVersions(requests, result =>
                {
                    if (!result.IsError)
                    {
                        if (Complies) completed(AccountActionResult.Ok());
                        else RenewToken(completed);
                        return;
                    }
                    Debug.LogWarning($"AGS did not record the accepted documents: {(int)result.Error.Code}");
                    completed(AccountActionResult.Fail(Failed));
                });
            }
            catch (Exception) { completed(AccountActionResult.Fail(Failed)); }
        }

        private void RenewToken(Action<AccountActionResult> completed)
        {
            try
            {
                client.Api.GetUser().RefreshSession((Result<TokenData, OAuthError> result) =>
                {
                    if (result.IsError)
                    {
                        completed(AccountActionResult.Fail(Failed));
                        return;
                    }
                    // Failing here would loop: Retry finds nothing to accept and renews again. Continue, and let AGS
                    // refuse any request that really needs the permissions.
                    if (!result.Value.is_comply)
                        Debug.LogWarning("The renewed token still says the player hasn't accepted the legal documents. Continuing, because AGS Legal lists none.");
                    completed(AccountActionResult.Ok());
                });
            }
            catch (Exception) { completed(AccountActionResult.Fail(Failed)); }
        }

        /// <summary>Gives the address of the live document with this tag, or null. Works without signing in.</summary>
        public virtual void FindDocument(string tag, Action<string> completed)
        {
            var deployment = BytePopDeployment.Current;
            if (client == null || client.Api == null || string.IsNullOrEmpty(tag))
            {
                completed(null);
                return;
            }
            var (region, language) = deployment.Locale;
            // GetLegalPoliciesByCountry also returns the policies of other games, so ask for this namespace.
            var options = new GetPoliciesByNamespaceAndCountryOptionalParameters
            {
                Tags = new[] { tag },
                DefaultOnEmpty = true
            };
            try
            {
                client.Api.GetAgreement().GetLegalPoliciesByNamespaceAndCountry(region, options, result =>
                    completed(result.IsError ? null : DocumentUrl(result.Value, language)));
            }
            catch (Exception) { completed(null); }
        }

        /// <summary>The address of the first live document that has a safe file, in the player's language if it has one.</summary>
        public static string DocumentUrl(PublicPolicy[] policies, string language) =>
            policies?.Select(policy => Choose(policy.policyVersions, language).text)
                .Select(text => SecureUrl(text?.attachmentLocation)).FirstOrDefault(url => url != null);

        /// <summary>The required documents the player has not accepted. Url is null for one that can't be opened.</summary>
        public static LegalDocument[] Pending(RetrieveUserEligibilitiesResponse[] policies, string language)
        {
            var pending = new List<LegalDocument>();
            foreach (var policy in policies ?? Array.Empty<RetrieveUserEligibilitiesResponse>())
            {
                if (!policy.isMandatory || policy.isAccepted) continue;
                var (version, text) = Choose(policy.policyVersions, language);
                pending.Add(new LegalDocument
                {
                    Name = policy.policyName, Url = SecureUrl(text?.attachmentLocation, policy.baseUrls?.FirstOrDefault()),
                    PolicyId = policy.policyId, VersionId = version?.id, TextId = text?.id
                });
            }
            return pending.ToArray();
        }

        // The version in effect, in the player's language or else the default one.
        private static (PolicyVersionWithLocalizedVersionObject version, LocalizedPolicyVersionObject text) Choose(
            PolicyVersionWithLocalizedVersionObject[] versions, string language)
        {
            var version = versions?.FirstOrDefault(v => v.isInEffect);
            var texts = version?.localizedPolicyVersions ?? Array.Empty<LocalizedPolicyVersionObject>();
            var text = texts.FirstOrDefault(t => (t.localeCode ?? "").Split('-', '_')[0]
                           .Equals(language, StringComparison.OrdinalIgnoreCase))
                ?? texts.FirstOrDefault(t => t.isDefaultSelection) ?? texts.FirstOrDefault();
            return (version, text);
        }

        // The list of documents to accept has a path and a separate host. The public list has the full address.
        // For a document without a file, the public list has only the host.
        private static string SecureUrl(string value, string host = null)
        {
            bool valid = Uri.TryCreate(host, UriKind.Absolute, out var root)
                ? Uri.TryCreate(root, value ?? "", out var url)
                : Uri.TryCreate(value, UriKind.Absolute, out url);
            return valid && url.Scheme == Uri.UriSchemeHttps && url.AbsolutePath != "/" ? url.AbsoluteUri : null;
        }
    }
}

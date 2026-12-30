using System;
using AccelByte.Core;
using AccelByte.ThirdParties.Google;
using BytePop.AGS.Access.Authentication;
using UnityEngine;
using UnityEngine.Scripting;

[assembly: AlwaysLinkAssembly]

namespace BytePop.AGS.Access.Google
{
    /// <summary>Gets a Google ID token through the AccelByte Google extension (Android only).</summary>
    [Preserve]
    public static class GoogleSignInBridge
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Install() => ProviderAuth.Register(LoginMethod.Google, Request);

        private static void Request(Action<ProviderCredential> completed)
        {
            if (string.IsNullOrWhiteSpace(AccelByteSDK.GetClientOAuthConfig().GoogleWebClientId))
            {
                completed(new ProviderCredential(AccountActionResult.Fail("This sign-in method is unavailable or not configured on this platform.")));
                return;
            }

            // Unity 6: basic identity only, no additional scopes or custom Activity.
            new AccelByteGoogle().GetSignInWithGoogle(new GetSignInWithGoogleOptionalParameters { RequestServerAuthCode = false })
                .OnSuccess(result => completed(string.IsNullOrEmpty(result.IdToken)
                    ? new ProviderCredential(AccountActionResult.Fail("Google returned no identity credential."))
                    : new ProviderCredential(AccountActionResult.Ok(), result.IdToken)))
                .OnFailed(error => completed(new ProviderCredential(
                    (error.Message ?? "").IndexOf("cancel", StringComparison.OrdinalIgnoreCase) >= 0
                        ? AccountActionResult.Cancel()
                        : AccountActionResult.Fail("Google sign-in could not be completed."))));
        }
    }
}

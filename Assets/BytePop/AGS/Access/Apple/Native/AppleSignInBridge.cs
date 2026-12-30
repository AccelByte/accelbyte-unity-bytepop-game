using System;
using System.Collections;
using AccelByte.ThirdParties.Apple;
using AppleAuth;
using AppleAuth.Native;
using BytePop.AGS.Access.Authentication;
using UnityEngine;
using UnityEngine.Scripting;

[assembly: AlwaysLinkAssembly]

namespace BytePop.AGS.Access.Apple
{
    /// <summary>
    /// Gets the Apple identity token through the official AccelByte Apple extension
    /// (com.accelbyte.unitysdkapple + Assets/AccelByteExtensions/Apple), which wraps the AppleAuth plugin.
    /// </summary>
    [Preserve]
    public sealed class AppleSignInBridge : MonoBehaviour
    {
        // ASAuthorizationError.canceled: the player closed the Apple sheet.
        private const int AppleCanceledCode = 1001;
        // The extension times out after 60 s but then never settles its result, so finish the request ourselves.
        private const float TimeoutSeconds = 65f;

        // AppleAuth delivers native callbacks only while some AppleAuthManager.Update() runs (its queue is static).
        // AccelByte's extension never pumps it, so this component does, as AccelByte's own sample does.
        private IAppleAuthManager callbackPump;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Install()
        {
            if (!AppleAuthManager.IsCurrentPlatformSupported)
                return;
            var host = new GameObject("Byte Pop Apple sign-in");
            DontDestroyOnLoad(host);
            host.AddComponent<AppleSignInBridge>();
        }

        private void Awake()
        {
            callbackPump = new AppleAuthManager(new PayloadDeserializer());
            ProviderAuth.Register(LoginMethod.Apple, Request);
        }

        private void Request(Action<ProviderCredential> finish)
        {
            bool done = false;
            void Completed(ProviderCredential result)
            {
                done = true;
                finish(result);
            }

            StartCoroutine(Timeout(() => done, finish));
            // Results may arrive off the main thread; ProviderAuth marshals them back and ignores repeats.
            AccelByteApple.GetAppleSignInToken()
                .OnSuccess(result => Completed(string.IsNullOrEmpty(result?.AppleIdToken)
                    ? new ProviderCredential(AccountActionResult.Fail("Apple returned no identity credential."))
                    : new ProviderCredential(AccountActionResult.Ok(), result.AppleIdToken)))
                .OnFailed(error => Completed(new ProviderCredential(
                    (error as AccelByteAppleError)?.GetAppleError?.Code == AppleCanceledCode
                        ? AccountActionResult.Cancel()
                        : AccountActionResult.Fail("Apple sign-in could not be completed."))));
        }

        private static IEnumerator Timeout(Func<bool> done, Action<ProviderCredential> finish)
        {
            float end = Time.realtimeSinceStartup + TimeoutSeconds;
            while (!done() && Time.realtimeSinceStartup < end)
                yield return null;
            if (!done())
                finish(new ProviderCredential(AccountActionResult.Fail("Apple sign-in timed out. Please try again.")));
        }

        private void Update() => callbackPump?.Update();

        private void OnDestroy() => ProviderAuth.Unregister(LoginMethod.Apple);
    }
}

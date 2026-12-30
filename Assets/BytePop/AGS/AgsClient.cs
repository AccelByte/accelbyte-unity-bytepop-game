using AccelByte.Core;
using UnityEngine;

namespace BytePop.AGS
{
    /// <summary>Validates the SDK configuration and hands out the shared ApiClient. Never logs in.</summary>
    public class AgsClient : MonoBehaviour
    {
        public ApiClient Api { get; private set; }

        public virtual bool Initialize()
        {
            if (Api != null)
                return true;

            var config = AccelByteSDK.GetClientConfig();
            var oauth = AccelByteSDK.GetClientOAuthConfig();
            bool valid = !string.IsNullOrWhiteSpace(config.Namespace)
                && !string.IsNullOrWhiteSpace(config.BaseUrl)
                && !string.IsNullOrWhiteSpace(oauth.ClientId)
                && string.IsNullOrEmpty(oauth.ClientSecret) // A game client must be a public client.
                && config.Namespace == BytePopDeployment.Current.namespaceId;
            if (!valid)
                return false;

            // Keep the sample quiet: no automatic analytics, telemetry or presence events.
            config.EnableDebugLog = false;
            config.EnablePresenceBroadcastEvent = false;
            config.EnableClientAnalyticsEvent = false;
            config.EnablePreDefinedEvent = false;
            config.EnableGameTelemetryStartupAutoSend = false;
            config.UsePlayerPrefs = false;
            config.RandomizeDeviceId = false;

            Api = AccelByteSDK.GetClientRegistry().GetApi();
            return true;
        }
    }
}

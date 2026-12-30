using System;
using System.Globalization;
using UnityEngine;

namespace BytePop.AGS
{
    [Serializable]
    public sealed class BytePopDeployment
    {
        public string namespaceId, currency, hammerSku, category, display, baseSection, challenge, levelReward, wins, tiles, cloudSave, settingsRecord;
        public string fallbackRegion, fallbackLanguage;
        // Weekly challenge counters. Empty in a deployment file generated before Byte Pop challenges.
        public string yellowPopped, goldPopped;
        // The game record that names the challenge to feature on the card.
        public string featuredRecord;
        public string currentLevel, starterSku, advancedSku, nativeCoinSku, appleCoinProduct, googleCoinProduct;
        public bool nativeIapEnabled;
        public string[] appleProducts, googleProducts;
        public string privacyPolicyUrl;
        // These mark the documents in AGS Legal. privacyPolicyUrl is used when AGS has no privacy policy.
        public string termsTag, privacyPolicyTag;
        // Player two-step verification works only on AGS Private Cloud. Public Cloud answers 20024, so the
        // Manage Account item stays hidden unless this is true. The login code step always works.
        public bool playerTwoStepEnabled;

        /// <summary>The public privacy policy, or null while none is set.</summary>
        public string PrivacyPolicy =>
            Uri.TryCreate(privacyPolicyUrl, UriKind.Absolute, out var url) && url.Scheme == Uri.UriSchemeHttps ? url.AbsoluteUri : null;

        private static BytePopDeployment cached;
        public static BytePopDeployment Current => cached ??= Read();

        private static BytePopDeployment Read()
        {
            var asset = Resources.Load<TextAsset>("BytePopDeployment");
            if (!asset) throw new InvalidOperationException("Assets/Resources/BytePopDeployment.json is missing.");
            return JsonUtility.FromJson<BytePopDeployment>(asset.text);
        }

        public (string region, string language) Locale
        {
            get
            {
                var culture = CultureInfo.CurrentUICulture;
                string region = fallbackRegion;
                if (!culture.IsNeutralCulture && !string.IsNullOrEmpty(culture.Name))
                {
                    try { region = new RegionInfo(culture.Name).TwoLetterISORegionName; }
                    catch (ArgumentException) { }
                }
                return (region, string.IsNullOrEmpty(culture.Name) ? fallbackLanguage : culture.TwoLetterISOLanguageName);
            }
        }
    }
}

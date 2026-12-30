using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;

namespace BytePop
{
    /// <summary>Shows an item's AGS image: a spinner while it downloads, the placeholder when there is none.</summary>
    [RequireComponent(typeof(Image)), DisallowMultipleComponent]
    public sealed class ShopIcon : MonoBehaviour
    {
        // Offer cards are rebuilt when the catalog changes. Images are shared by URL until the app closes, so a
        // rebuilt card shows its image at once. Cards must not destroy them.
        private static readonly Dictionary<string, Sprite> Downloaded = new Dictionary<string, Sprite>();

        private Image icon;
        private Sprite placeholder;
        private GameObject spinner;
        private UnityWebRequest iconRequest;
        private Coroutine iconDownload;
        private string iconUrl;

        public static void Bind(Image target, string url, Sprite placeholder, Color spinnerColor)
        {
            target.sprite = placeholder;
            target.preserveAspect = true;
            if (string.IsNullOrEmpty(url)) return;
            if (Downloaded.TryGetValue(url, out var known) && known)
            {
                target.sprite = known;
                return;
            }
            var loader = target.gameObject.AddComponent<ShopIcon>();
            loader.icon = target;
            loader.placeholder = placeholder;
            loader.iconUrl = url;
            loader.spinner = CreateSpinner(target.transform, spinnerColor);
            loader.SetLoading(true);
            if (loader.isActiveAndEnabled) loader.StartIconDownload();
        }

        private void OnEnable() => StartIconDownload();

        private void StartIconDownload()
        {
            if (iconDownload != null || string.IsNullOrEmpty(iconUrl)) return;
            if (Downloaded.TryGetValue(iconUrl, out var known) && known)
            {
                Finish(null);
                return;
            }
            SetLoading(true);
            iconDownload = StartCoroutine(DownloadIcon());
        }

        private static GameObject CreateSpinner(Transform parent, Color color)
        {
            var item = new GameObject("Icon spinner", typeof(RectTransform));
            var rect = (RectTransform)item.transform;
            rect.SetParent(parent, false);
            // Centred, at 60% of the icon.
            rect.anchorMin = Vector2.one * .2f;
            rect.anchorMax = Vector2.one * .8f;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            var ring = item.AddComponent<LoadingSpinner>();
            ring.raycastTarget = false;
            ring.color = color;
            return item;
        }

        // The icon's LayoutElement keeps its space while the image is off.
        private void SetLoading(bool loading)
        {
            icon.enabled = !loading;
            spinner.SetActive(loading);
        }

        private void Finish(Texture2D texture)
        {
            if (Downloaded.TryGetValue(iconUrl, out var sprite) && sprite)
            {
                // Another card finished the same image first.
                if (texture) Destroy(texture);
            }
            else if (texture)
            {
                sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(.5f, .5f));
                Downloaded[iconUrl] = sprite;
            }
            icon.sprite = sprite ? sprite : placeholder;
            SetLoading(false);
        }

        private IEnumerator DownloadIcon()
        {
            iconRequest = UnityWebRequestTexture.GetTexture(iconUrl, true);
            iconRequest.timeout = 8;
            yield return iconRequest.SendWebRequest();

            Finish(iconRequest.result == UnityWebRequest.Result.Success ? DownloadHandlerTexture.GetContent(iconRequest) : null);
            iconRequest.Dispose();
            iconRequest = null;
            iconDownload = null;
        }

        private void OnDisable()
        {
            if (iconDownload != null) StopCoroutine(iconDownload);
            iconDownload = null;
            iconRequest?.Dispose();
            iconRequest = null;
        }
    }
}

using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;

namespace BytePop
{
    /// <summary>Shows the player's AGS avatar, or the default icon while there is no picture to show.</summary>
    public sealed class AvatarView : MonoBehaviour
    {
        private RawImage picture;
        private Graphic placeholder;
        private string url = "";
        private Coroutine download;
        private UnityWebRequest request;
        private Texture2D texture;

        public void Initialize(RawImage target, Graphic fallback)
        {
            picture = target;
            placeholder = fallback;
            SetPicture(null);
        }

        public void Show(string avatarUrl)
        {
            avatarUrl = IsHttps(avatarUrl) ? avatarUrl : "";
            if (avatarUrl == url) return;
            url = avatarUrl;
            StopDownload();
            // Remove the old picture at once, so it never appears for the next player.
            SetPicture(null);
            StartDownload();
        }

        /// <summary>The part of a picture that fills a square without stretching it.</summary>
        public static Rect SquareCrop(int width, int height)
        {
            float x = width > height ? (float)height / width : 1, y = height > width ? (float)width / height : 1;
            return new Rect((1 - x) / 2, (1 - y) / 2, x, y);
        }

        private static bool IsHttps(string value) =>
            Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps;

        // Opening the tab again retries a failed download.
        private void OnEnable() => StartDownload();
        private void OnDisable() => StopDownload();

        private void StartDownload()
        {
            if (isActiveAndEnabled && download == null && !texture && url.Length > 0)
                download = StartCoroutine(Download());
        }

        private IEnumerator Download()
        {
            request = UnityWebRequestTexture.GetTexture(url, true);
            request.timeout = 8;
            yield return request.SendWebRequest();
            if (request.result == UnityWebRequest.Result.Success)
                SetPicture(DownloadHandlerTexture.GetContent(request));
            request.Dispose();
            request = null;
            download = null;
        }

        private void StopDownload()
        {
            if (download != null) StopCoroutine(download);
            download = null;
            request?.Dispose();
            request = null;
        }

        private void SetPicture(Texture2D value)
        {
            if (texture) Destroy(texture);
            texture = value;
            picture.texture = value;
            picture.enabled = value;
            placeholder.enabled = !value;
            if (value) picture.uvRect = SquareCrop(value.width, value.height);
        }

        private void OnDestroy()
        {
            if (texture) Destroy(texture);
        }
    }
}

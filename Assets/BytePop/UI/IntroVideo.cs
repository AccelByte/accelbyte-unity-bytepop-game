using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;

namespace BytePop
{
    /// <summary>
    /// Plays the AccelByte intro once, on black, above everything else. It always ends, also when the video cannot play.
    /// </summary>
    public static class IntroVideo
    {
        public const string Path = "/Movies/AccelByte_IntroDark_720.mp4";
        // The video takes three seconds. This only ends one that got stuck.
        private const float LongestSeconds = 6;
        private const int Width = 1280, Height = 720;
        // The sides of the video are empty. Without them the logo is large enough on an upright phone.
        private static readonly Rect Shown = new Rect(.125f, 1 / 6f, .75f, 2 / 3f);

        public static IEnumerator Play(bool sound, string path = Path)
        {
            var root = new GameObject("Intro", typeof(Canvas));
            var picture = new RenderTexture(Width, Height, 0);
            try
            {
                var canvas = root.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = short.MaxValue;
                Fill(new GameObject("Black", typeof(Image)), root).GetComponent<Image>().color = Color.black;
                var screen = Fill(new GameObject("Picture", typeof(RawImage), typeof(AspectRatioFitter)), root).GetComponent<RawImage>();
                screen.texture = picture;
                screen.uvRect = Shown;
                screen.enabled = false;
                var shape = screen.GetComponent<AspectRatioFitter>();
                shape.aspectRatio = Width * Shown.width / (Height * Shown.height);
                shape.aspectMode = AspectRatioFitter.AspectMode.FitInParent;

                bool ended = false;
                var video = root.AddComponent<VideoPlayer>();
                video.playOnAwake = false;
                video.source = VideoSource.Url;
                video.url = Application.streamingAssetsPath + path;
                video.renderMode = VideoRenderMode.RenderTexture;
                video.targetTexture = picture;
                video.audioOutputMode = sound ? VideoAudioOutputMode.Direct : VideoAudioOutputMode.None;
                video.loopPointReached += _ => ended = true;
                video.errorReceived += (_, message) =>
                {
                    Debug.LogWarning("The intro cannot play: " + message);
                    ended = true;
                };
                video.Play();
                float started = Time.realtimeSinceStartup;
                while (!ended && Time.realtimeSinceStartup - started < LongestSeconds)
                {
                    // Until the first frame, the texture holds whatever was in memory.
                    screen.enabled = video.frame >= 0;
                    yield return null;
                }
            }
            finally
            {
                Object.Destroy(root);
                picture.Release();
                Object.Destroy(picture);
            }
        }

        private static GameObject Fill(GameObject child, GameObject parent)
        {
            var area = child.GetComponent<RectTransform>();
            area.SetParent(parent.transform, false);
            area.anchorMin = Vector2.zero;
            area.anchorMax = Vector2.one;
            area.offsetMin = area.offsetMax = Vector2.zero;
            return child;
        }
    }
}

using System;
using System.Collections.Generic;
using AccelByte.Core;
using AccelByte.Models;
using UnityEngine;
using UnityEngine.Networking;

namespace BytePop.AGS.Engagement
{
    /// <summary>
    /// Reads the card panel of an event or weekly goal from the Cloud Save game binary record that has its code as key.
    /// Calls back with null when there is none, so the card uses the default one.
    /// </summary>
    public static class EventPanel
    {
        /// <summary>The panel design: 752 x 386 pixels with 84 pixel corners, which keep their shape on the card.</summary>
        public const int Width = 752, Height = 386, Corner = 84;
        private const int DownloadSeconds = 5, MaxSize = 2048;
        // The SDK has no name for this one.
        private const ErrorCode BinaryRecordNotFound = (ErrorCode)18303;

        // Kept by record name and upload time until the app closes. Download links expire, and AGS restarts the version
        // at 1 when a record is deleted and created again, so neither identifies an image.
        // A null sprite is an unusable image, which is not worth downloading again.
        private static readonly Dictionary<string, (DateTime Uploaded, Sprite Panel)> Loaded =
            new Dictionary<string, (DateTime Uploaded, Sprite Panel)>();

        // Keys already reported as having no usable image, so each card refresh does not repeat it.
        private static readonly HashSet<string> Reported = new HashSet<string>();

        /// <summary>
        /// Record key for what the card shows: a featured event's challenge code, or the weekly challenge's active goal,
        /// because that goal changes every week. Null when the weekly challenge has no single goal.
        /// </summary>
        public static string KeyFor(string challenge, string weekly, string goal)
        {
            string key = challenge == weekly ? goal : challenge;
            return string.IsNullOrEmpty(key) ? null : key;
        }

        /// <param name="active">Returns false once the owner is disposed, so late callbacks are dropped.</param>
        public static void Read(ApiClient api, string key, Func<bool> active, Action<Sprite> done)
        {
            if (key == null)
            {
                done(null);
                return;
            }
            api.GetBinaryCloudSave().GetGameBinaryRecord(key, result =>
            {
                if (!active())
                    return;
                if (result.IsError)
                {
                    bool missing = result.Error.Code == BinaryRecordNotFound || result.Error.Code == ErrorCode.NotFound;
                    if (missing)
                        Report(key, "AGS has no game binary record with this key");
                    // Without an answer from AGS, keep the panel the card already shows.
                    done(missing ? null : Known(key));
                    return;
                }
                if (!Trusted(result.Value))
                {
                    Report(key, "its game binary record has no image, or is not set_by SERVER");
                    done(null);
                    return;
                }
                var image = result.Value.BinaryInfo;
                if (TryGet(key, image.UpdatedAt, out var panel))
                {
                    done(panel);
                    return;
                }
                Download(image.Url, (received, texture) =>
                {
                    if (received)
                        panel = Keep(key, image.UpdatedAt, texture);
                    if (active())
                        done(received ? panel : Known(key));
                });
            });
        }

        private static void Report(string key, string reason)
        {
            if (Reported.Add(key))
                Debug.LogWarning($"Challenge card '{key}' uses the default panel: {reason}.");
        }

        /// <summary>Players may create game records too, so only an image written by the server is shown.</summary>
        public static bool Trusted(GameBinaryRecord record) => record?.SetBy == "SERVER" &&
            Uri.TryCreate(record.BinaryInfo?.Url, UriKind.Absolute, out var link) && link.Scheme == Uri.UriSchemeHttps;

        private static void Download(string url, Action<bool, Texture2D> done)
        {
            var request = UnityWebRequestTexture.GetTexture(url, true);
            request.timeout = DownloadSeconds;
            request.SendWebRequest().completed += _ =>
            {
                bool received = request.result == UnityWebRequest.Result.Success;
                // A file that is not an image arrives but cannot be decoded.
                bool unreadable = request.result == UnityWebRequest.Result.DataProcessingError;
                var texture = received ? DownloadHandlerTexture.GetContent(request) : null;
                request.Dispose();
                done(received || unreadable, texture);
            };
        }

        /// <summary>Finds a panel already loaded from this upload. The panel is null when that image was unusable.</summary>
        public static bool TryGet(string key, DateTime uploaded, out Sprite panel)
        {
            panel = null;
            if (!Loaded.TryGetValue(key, out var entry) || entry.Uploaded != uploaded)
                return false;
            // The editor can keep this list between Play sessions after destroying its images.
            if (!ReferenceEquals(entry.Panel, null) && !entry.Panel)
                return false;
            panel = entry.Panel;
            return true;
        }

        /// <summary>Remembers a downloaded image as the current panel and returns it, or null when it is unusable.</summary>
        public static Sprite Keep(string key, DateTime uploaded, Texture2D texture)
        {
            var panel = ToPanel(texture);
            if (!panel)
            {
                Report(key, $"its image is unreadable or does not fit the card ({Width} x {Height})");
                if (texture) UnityEngine.Object.Destroy(texture);
            }
            // The old panel can still be on screen, so it is not destroyed here.
            Loaded[key] = (uploaded, panel);
            return panel;
        }

        private static Sprite Known(string key) => Loaded.TryGetValue(key, out var entry) ? entry.Panel : null;

        /// <summary>Makes a panel whose corners match the design, or returns null for a size that cannot fit the card.</summary>
        public static Sprite ToPanel(Texture2D texture)
        {
            if (!texture || texture.width < Width / 2 || texture.width > MaxSize || texture.height > MaxSize)
                return null;
            float corner = Mathf.Round((float)texture.width * Corner / Width);
            if (texture.height <= corner * 2)
                return null;
            texture.wrapMode = TextureWrapMode.Clamp;
            return Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), Vector2.one * .5f, 100, 0,
                SpriteMeshType.FullRect, Vector4.one * corner);
        }
    }
}

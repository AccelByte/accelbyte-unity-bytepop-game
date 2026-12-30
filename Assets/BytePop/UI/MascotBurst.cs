using UnityEngine;
using UnityEngine.UI;

namespace BytePop
{
    // A separate layer lets the light pulse without moving the mascot or its layout.
    public sealed class MascotBurst : MonoBehaviour
    {
        private Image mascot;
        private Sprite pose;
        private RawImage rays;
        private float opacity;

        public static void Behind(Image image, Sprite pose, Texture2D texture, float size, float opacity, bool peek = false)
        {
            if (!texture || !pose) return;
            var layer = new GameObject("Mascot rays", typeof(RectTransform), typeof(RawImage), typeof(LayoutElement));
            layer.GetComponent<LayoutElement>().ignoreLayout = true;
            var rays = layer.GetComponent<RawImage>();
            rays.texture = texture;
            rays.raycastTarget = false;
            var rect = rays.rectTransform;
            rect.SetParent(image.transform.parent, false);
            rect.SetSiblingIndex(image.transform.GetSiblingIndex());
            rect.sizeDelta = Vector2.one * size;
            if (peek)
            {
                // Only the upper part of the burst should show above the login panel.
                rect.anchorMin = rect.anchorMax = new Vector2(.5f, 1);
                rect.pivot = new Vector2(.5f, 0);
                rect.sizeDelta = new Vector2(size, size * .64f);
                rays.uvRect = new Rect(0, .36f, 1, .64f);
            }
            var effect = layer.AddComponent<MascotBurst>();
            effect.mascot = image;
            effect.pose = pose;
            effect.rays = rays;
            effect.opacity = opacity;
            effect.LateUpdate();
        }

        private void LateUpdate()
        {
            rays.enabled = mascot && mascot.isActiveAndEnabled && mascot.sprite == pose;
            if (rays.enabled)
                rays.canvasRenderer.SetAlpha(opacity * (.9f + .1f * Mathf.Sin(Time.unscaledTime * 2f)));
        }
    }
}

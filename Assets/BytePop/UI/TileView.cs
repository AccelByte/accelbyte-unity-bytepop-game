using UnityEngine;
using UnityEngine.UI;

namespace BytePop
{
    public sealed class TileView : MonoBehaviour
    {
        public Image body, outline;
        public Button button;
        public CanvasGroup opacity;
        private Image sparkle;
        private Sprite gold;
        private bool transforming;
        private float start;

        public void Draw(int color, bool needed, bool armed, Sprite[] bodies,
            Sprite goldSprite = null, Sprite glint = null, bool newBoard = false, bool shuffled = false)
        {
            bool wasGold = gold != null;
            gold = goldSprite;
            if (!gold || shuffled) transforming = false;
            else if (!wasGold || newBoard)
            {
                transforming = true;
                start = Time.unscaledTime;
            }

            transform.localScale = Vector3.one;
            transform.localRotation = Quaternion.identity;
            body.sprite = gold && !transforming ? gold : bodies[color];
            opacity.alpha = gold || needed ? 1 : .82f;
            body.color = gold || needed ? Color.white : new Color(.92f, .92f, .92f);
            outline.gameObject.SetActive(armed && needed && !gold);

            if (gold && !sparkle && glint)
            {
                sparkle = new GameObject("Gold glint", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                sparkle.sprite = glint;
                sparkle.raycastTarget = false;
                var rect = sparkle.rectTransform;
                rect.SetParent(body.transform, false);
                rect.anchorMin = new Vector2(-.05f, .61f);
                rect.anchorMax = new Vector2(.39f, 1.05f);
                rect.offsetMin = rect.offsetMax = Vector2.zero;
            }
            if (sparkle) sparkle.enabled = gold && !transforming;
        }

        public void FinishTransformation()
        {
            if (!gold) return;
            transforming = false;
            body.sprite = gold;
            gold = null;
            if (sparkle) sparkle.enabled = false;
        }

        private void OnEnable()
        {
            if (transforming) start = Time.unscaledTime;
        }

        private void Update()
        {
            if (outline.gameObject.activeSelf)
                outline.color = new Color(1, 1, 1, .7f + .3f * Mathf.Sin(Time.unscaledTime * 7f));
            if (!gold) return;
            float t = Time.unscaledTime - start;
            if (transforming)
            {
                float scale = t < .1f ? Mathf.Lerp(1, 1.09f, t * 10) :
                    t < .2f ? Mathf.Lerp(1.09f, .45f, (t - .1f) * 10) :
                    t < .35f ? Mathf.Lerp(.45f, 1.1f, (t - .2f) / .15f) :
                    Mathf.Lerp(1.1f, 1f, (t - .35f) / .15f);
                transform.localScale = Vector3.one * scale;
                if (t >= .2f) body.sprite = gold;
                if (t >= .5f) transforming = false;
            }
            if (!sparkle) return;
            float pulse = t < .6f ? Mathf.Clamp01(1 - Mathf.Abs(t - .38f) / .18f) :
                Mathf.Pow(Mathf.Max(0, Mathf.Cos(t * 2.2f + transform.GetSiblingIndex())), 12);
            sparkle.enabled = pulse > .01f;
            sparkle.rectTransform.localScale = Vector3.one * pulse;
        }
    }
}

using System.Collections;
using UnityEngine;
using UnityEngine.UI;
namespace BytePop
{
    public sealed class ToastView : MonoBehaviour
    {
        public CanvasGroup opacity;public Text label;
        [Tooltip("Shown beside a normal message. Notices bring their own icon.")]
        public Sprite successIcon;
        private const float DefaultSeconds=1.9f;
        private Coroutine running;
        private Image icon;
        private void Awake()
        {
            opacity.alpha=0;
            var child=new GameObject("Icon",typeof(RectTransform),typeof(Image));
            child.transform.SetParent(transform,false);
            icon=child.GetComponent<Image>();
            icon.rectTransform.anchorMin=icon.rectTransform.anchorMax=new Vector2(0,.5f);
            // Sits slightly above the middle, because the panel artwork has a thick bottom edge.
            icon.rectTransform.anchoredPosition=new Vector2(34,3);
            icon.rectTransform.sizeDelta=new Vector2(28,28);
            icon.preserveAspect=true;
            icon.raycastTarget=false;
        }
        /// <param name="seconds">How long the message stays before it fades. Use more for text the player must read.</param>
        public void Show(string value, float seconds = DefaultSeconds)
            => ShowNotice(value, successIcon, seconds);
        public void ShowNotice(string value, Sprite sprite, float seconds = DefaultSeconds)
        {
            if(string.IsNullOrEmpty(value))return;
            icon.sprite=sprite;
            icon.enabled=sprite;
            if(running!=null)StopCoroutine(running);
            running=StartCoroutine(Animate(value,seconds));
        }
        public void Hide(){if(running!=null)StopCoroutine(running);opacity.alpha=0;}
        private IEnumerator Animate(string value,float seconds)
        {
            label.text=value;opacity.alpha=1;
            yield return new WaitForSecondsRealtime(seconds);
            float t=0;while(t<.25f){t+=Time.unscaledDeltaTime;opacity.alpha=1-t/.25f;yield return null;}
            opacity.alpha=0;running=null;
        }
    }
}

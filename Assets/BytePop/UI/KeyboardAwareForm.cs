using UnityEngine;
using UnityEngine.UI;
namespace BytePop
{
    /// <summary>Scroll tall forms and center their card in the unobscured safe area.</summary>
    public sealed class KeyboardAwareForm : MonoBehaviour
    {
        public RectTransform popup;
        public ScrollRect scroll;
        public LayoutElement viewportHeight;
        public float preferredHeight=240;
        public float verticalOffset;
        public bool sizeToContent;
        private TextInputView focusedField;
        private float previousKeyboardHeight;

        private void Awake()
        {
            // The viewport needs a raycast target so gaps between fields can start a scroll.
            if (scroll && scroll.viewport && !scroll.viewport.GetComponent<Graphic>())
                scroll.viewport.gameObject.AddComponent<Image>().color = Color.clear;
        }
#if UNITY_EDITOR
        [System.NonSerialized] public float previewKeyboardPixels;
#endif
        private void LateUpdate()
        {
            var canvas=GetComponentInParent<Canvas>();if(!canvas||!popup)return;
            float keyboard=TouchScreenKeyboard.visible?TouchScreenKeyboard.area.height:0;
#if UNITY_EDITOR
            keyboard=Mathf.Max(keyboard,previewKeyboardPixels);
#endif
            var layout=transform.root.GetComponentInChildren<PortraitLayout>(true);
            var safe=layout?layout.SafeAreaRect:Screen.safeArea;safe.yMin=Mathf.Min(safe.yMax-80,Mathf.Max(safe.yMin,keyboard));
            float available=safe.height/Mathf.Max(.01f,canvas.scaleFactor);
            float widthScale=safe.width/Mathf.Max(.01f,canvas.scaleFactor)/390f;
            float chrome=Mathf.Max(0,popup.rect.height-((RectTransform)scroll.transform).rect.height);
            viewportHeight.minHeight=76;
            float limit = sizeToContent
                ? Mathf.Clamp(LayoutUtility.GetPreferredHeight(scroll.content), 76, preferredHeight)
                : preferredHeight;
            viewportHeight.preferredHeight=Mathf.Clamp(available/Mathf.Max(.1f,widthScale)-chrome-24,76,limit);
            float scale=Mathf.Min(widthScale,available/Mathf.Max(1,popup.rect.height+20));
            popup.localScale=Vector3.one*Mathf.Max(.1f,scale)*canvas.transform.lossyScale.x/Mathf.Max(.001f,popup.parent.lossyScale.x);
            var target=safe.center;float halfHeight=popup.rect.height*scale*canvas.scaleFactor*.5f;
            target.y=Mathf.Clamp(target.y+(keyboard>0?0:verticalOffset*canvas.scaleFactor),safe.yMin+halfHeight,safe.yMax-halfHeight);
            if(RectTransformUtility.ScreenPointToWorldPointInRectangle((RectTransform)canvas.transform,target,canvas.worldCamera,out var center))popup.position=center;
            var selected = UnityEngine.EventSystems.EventSystem.current?.currentSelectedGameObject;
            var field = selected && selected.transform.IsChildOf(scroll.content) ? selected.GetComponentInParent<TextInputView>() : null;
            if (field && !field.input.isFocused) field = null;

            bool reveal = field && (field != focusedField || !Mathf.Approximately(keyboard, previousKeyboardHeight));
            focusedField = field;
            previousKeyboardHeight = keyboard;
            if (!reveal) return;

            LayoutRebuilder.ForceRebuildLayoutImmediate(popup);
            var view = scroll.viewport.rect;
            float overflow = scroll.content.rect.height - view.height;
            if (overflow <= 0) return;
            var inputBounds = RectTransformUtility.CalculateRelativeRectTransformBounds(scroll.viewport, field.input.transform);
            const float padding = 6;
            float shift = inputBounds.min.y < view.yMin + padding ? view.yMin + padding - inputBounds.min.y :
                Mathf.Min(0, view.yMax - padding - inputBounds.max.y);
            if (Mathf.Approximately(shift, 0)) return;
            scroll.StopMovement();
            scroll.verticalNormalizedPosition = Mathf.Clamp01(scroll.verticalNormalizedPosition - shift / overflow);
        }

        private void OnDisable() => focusedField = null;
    }
}

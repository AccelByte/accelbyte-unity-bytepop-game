using UnityEngine;
using UnityEngine.UI;
namespace BytePop
{
    public sealed class TextInputView : MonoBehaviour
    {
        public InputField input;
        public ButtonView visibility;
        public bool password;
        public Text hint;
        private Color? borderColor;
        public string Value=>input.text;
        private void Awake()
        {
            if(visibility)visibility.Clicked+=ToggleVisibility;
            input.onEndEdit.AddListener(_=>Mask());
        }
        private void ToggleVisibility()
        {
            input.inputType=input.inputType==InputField.InputType.Password?InputField.InputType.Standard:InputField.InputType.Password;
            input.ForceLabelUpdate();
        }
        public void SetHint(string text)
        {
            if(!hint)return;hint.text=text??"";hint.gameObject.SetActive(!string.IsNullOrEmpty(text));FitHint();
        }
        private void OnRectTransformDimensionsChange()=>FitHint();
        private void FitHint()
        {
            if(!hint)return;
            float height=hint.gameObject.activeSelf?Mathf.Ceil(hint.preferredHeight)+4:0;
            var r=hint.rectTransform;r.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,height);
            var layout=GetComponent<LayoutElement>();if(layout){layout.minHeight=layout.preferredHeight=72+height;}
        }
        public void SetError(bool error)
        {
            var outline=input.GetComponent<Outline>();if(!outline)return;
            if(!borderColor.HasValue)borderColor=outline.effectColor;
            outline.effectColor=error?new Color(.85f,.30f,.34f):borderColor.Value;
        }
        public void SetLabel(string text){var label=transform.Find("Label")?.GetComponent<Text>();if(label)label.text=text;}
        public void SetBusy(bool busy){input.interactable=!busy;if(visibility)visibility.button.interactable=!busy;}
        public void Clear(){input.text="";Mask();}
        public void Mask(){if(password){input.inputType=InputField.InputType.Password;input.ForceLabelUpdate();}}
        private void OnDisable(){if(password)Clear();}
    }
}

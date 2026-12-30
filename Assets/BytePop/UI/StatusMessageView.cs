using UnityEngine;
using UnityEngine.UI;
namespace BytePop
{
    public sealed class StatusMessageView : MonoBehaviour
    {
        public bool hideWhenEmpty,fitHeight;
        public Text label;public BytePopTheme theme;
        public void Set(string value,bool error=false)
        {if(hideWhenEmpty)gameObject.SetActive(!string.IsNullOrEmpty(value));label.text=value;if(theme)label.color=error?theme.error:theme.muted;Fit();}
        private void OnRectTransformDimensionsChange()=>Fit();
        private void Fit(){if(!fitHeight||!label)return;var le=GetComponent<UnityEngine.UI.LayoutElement>();if(le){float height=Mathf.Max(32,Mathf.Ceil(label.preferredHeight)+4);if(!Mathf.Approximately(le.preferredHeight,height))le.minHeight=le.preferredHeight=height;}}
    }
}

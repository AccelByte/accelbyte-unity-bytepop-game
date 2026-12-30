using UnityEngine;
using UnityEngine.UI;
namespace BytePop
{
    public sealed class ProgressBarView : MonoBehaviour
    {
        public Image fill;
        public void Set(float value)
        {
            value=Mathf.Clamp01(value);
            fill.rectTransform.anchorMax=new Vector2(value,1);
            fill.enabled=value>0;
        }
    }
}

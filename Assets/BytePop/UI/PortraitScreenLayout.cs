using UnityEngine;
namespace BytePop
{
    [ExecuteAlways] public sealed class PortraitScreenLayout : MonoBehaviour
    {
        public RectTransform design;
        private void OnEnable()=>Apply();
        private void LateUpdate()=>Apply();
        private void Apply()
        {
            if(!design)return;
            var rect=((RectTransform)transform).rect;
            design.localScale=Vector3.one*Mathf.Max(.1f,Mathf.Min(rect.width/390f,rect.height/844f));
        }
    }
}

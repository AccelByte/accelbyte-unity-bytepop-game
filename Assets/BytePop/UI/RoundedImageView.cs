using UnityEngine;
using UnityEngine.UI;
namespace BytePop
{
    /// <summary>Explicit per-component styling; independent of GameObject names.</summary>
    [ExecuteAlways,RequireComponent(typeof(Image))]
    public sealed class RoundedImageView : MonoBehaviour
    {
        public float sourceRadius=16,radius=12;
        public bool capsule;
        private void OnEnable()=>Apply();
        private void OnValidate()=>Apply();
        private void OnRectTransformDimensionsChange()=>Apply();
        public void Apply()
        {
            var image=GetComponent<Image>();
            if(!image||!image.sprite||sourceRadius<=0)return;
            var rect=image.rectTransform.rect;
            float target=capsule?rect.height*.5f:radius;
            if(rect.width>0&&rect.height>0)target=Mathf.Min(target,Mathf.Min(rect.width,rect.height)*.5f);
            if(target<=0)return;
            float reference=image.canvas?image.canvas.referencePixelsPerUnit:100f;
            image.type=Image.Type.Sliced;
            image.pixelsPerUnitMultiplier=sourceRadius/(target*(image.sprite.pixelsPerUnit/reference));
        }
    }
}

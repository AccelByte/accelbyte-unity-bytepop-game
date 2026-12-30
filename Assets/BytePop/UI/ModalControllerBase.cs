using UnityEngine;
namespace BytePop
{
    public abstract class ModalControllerBase : MonoBehaviour
    {
        public ModalFrameView frame;
        protected void Open(Sprite icon,string title,string body){gameObject.SetActive(true);frame.Set(icon,title,body);}
        public void Hide()=>gameObject.SetActive(false);
        public abstract void Initialize();
    }
}

using UnityEngine;

namespace BytePop
{
    public sealed class LoadingOverlayView : MonoBehaviour
    {
        public bool IsVisible => gameObject.activeSelf;

        public void Show()
        {
            transform.SetAsLastSibling();
            gameObject.SetActive(true);
        }

        public void Hide() => gameObject.SetActive(false);
    }
}

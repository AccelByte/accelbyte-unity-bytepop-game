using UnityEngine;
using UnityEngine.EventSystems;
namespace BytePop
{
    public sealed class PressFeedback : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        private bool pressed;
        private float restScale = 1;
        /// <summary>Scale while not pressed. Animations set it here so that a press still shows.</summary>
        public float RestScale { set { restScale = value; Apply(); } }
        public void OnPointerDown(PointerEventData data) => SetPressed(true);
        public void OnPointerUp(PointerEventData data) => SetPressed(false);
        public void OnPointerExit(PointerEventData data) => SetPressed(false);
        private void OnDisable() { restScale = 1; SetPressed(false); }
        private void SetPressed(bool value) { pressed = value; Apply(); }
        private void Apply() => transform.localScale = Vector3.one * (pressed ? .94f : restScale);
    }
}

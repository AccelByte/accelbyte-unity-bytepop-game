using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace BytePop
{
    public sealed class ScrollableInputField : InputField, IInitializePotentialDragHandler
    {
        private ScrollRect dragScroll;

        public void OnInitializePotentialDrag(PointerEventData eventData)
        {
            FindVerticalScroll()?.OnInitializePotentialDrag(eventData);
        }

        public override void OnBeginDrag(PointerEventData eventData)
        {
            var movement = eventData.position - eventData.pressPosition;
            dragScroll = eventData.button == PointerEventData.InputButton.Left &&
                Mathf.Abs(movement.y) > Mathf.Abs(movement.x) ? FindVerticalScroll() : null;
            if (dragScroll) dragScroll.OnBeginDrag(eventData);
            else base.OnBeginDrag(eventData);
        }

        public override void OnDrag(PointerEventData eventData)
        {
            if (dragScroll) dragScroll.OnDrag(eventData);
            else base.OnDrag(eventData);
        }

        public override void OnEndDrag(PointerEventData eventData)
        {
            if (dragScroll) dragScroll.OnEndDrag(eventData);
            else base.OnEndDrag(eventData);
            dragScroll = null;
        }

        private ScrollRect FindVerticalScroll()
        {
            var scroll = GetComponentInParent<ScrollRect>();
            return scroll && scroll.isActiveAndEnabled && scroll.vertical && scroll.content && scroll.viewport &&
                scroll.content.rect.height > scroll.viewport.rect.height ? scroll : null;
        }
    }
}

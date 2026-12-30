using UnityEngine;

namespace BytePop
{
    // The slot participates in vertical layout. The board keeps its original tile coordinates.
    public sealed class BoardSlot : MonoBehaviour
    {
        private RectTransform board;
        public void Bind(RectTransform value)
        {
            board = value;
            OnRectTransformDimensionsChange();
        }

        private void OnRectTransformDimensionsChange()
        {
            if (!board) return;
            var area = ((RectTransform)transform).rect;
            board.localScale = Vector3.one * Mathf.Max(0, Mathf.Min(area.width, area.height)) / board.rect.width;
        }
    }
}

using UnityEngine;
namespace BytePop
{
    [ExecuteAlways] public sealed class PortraitLayout : MonoBehaviour
    {
        public RectTransform safeArea, content, toastArea;
        public RectTransform[] popups = new RectTransform[0];
#if UNITY_EDITOR
        // Verification-only inset simulation; never serialized into player assets.
        [System.NonSerialized] public Rect? previewSafeArea;
#endif
        private Rect CurrentSafeArea
        {
            get
            {
#if UNITY_EDITOR
                if(previewSafeArea.HasValue)return previewSafeArea.Value;
#endif
                return Screen.safeArea;
            }
        }
        public Rect SafeAreaRect => CurrentSafeArea;
        private Rect lastSafe;
        private Vector2 lastSize, lastLogical;
        private void OnEnable() => Apply();
        private void Update()
        {
            if (lastSafe != CurrentSafeArea || lastSize != new Vector2(Screen.width, Screen.height) || lastLogical != safeArea.rect.size) Apply();
        }
        public void Apply()
        {
            if (!safeArea || !content || Screen.width == 0 || Screen.height == 0) return;
            lastSafe = CurrentSafeArea; lastSize = new Vector2(Screen.width, Screen.height);
            safeArea.anchorMin = new Vector2(lastSafe.xMin / Screen.width, lastSafe.yMin / Screen.height);
            safeArea.anchorMax = new Vector2(lastSafe.xMax / Screen.width, lastSafe.yMax / Screen.height);
            safeArea.offsetMin = safeArea.offsetMax = Vector2.zero;
            if(toastArea)
            {
                toastArea.anchorMin=safeArea.anchorMin;toastArea.anchorMax=safeArea.anchorMax;
                toastArea.offsetMin=toastArea.offsetMax=Vector2.zero;
            }
            Canvas.ForceUpdateCanvases();
            var size = safeArea.rect.size; lastLogical = size;
            float scale = Mathf.Max(.1f, size.x / 390f);
            content.sizeDelta = new Vector2(390, Mathf.Max(1, size.y - BottomNavigationView.SlotHeight) / scale);
            content.localScale = Vector3.one * Mathf.Max(.1f, scale);
            foreach (var popup in popups)
            {
                if (!popup) continue;
                popup.localScale = Vector3.one * Mathf.Min(size.x / 390f, size.y / 760f);
                // The dimmer fills the Canvas, but the popup stays centered in the safe area.
                popup.position = safeArea.TransformPoint(safeArea.rect.center);
            }
        }
    }
}

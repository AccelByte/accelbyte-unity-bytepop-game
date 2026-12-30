using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace BytePop
{
    [RequireComponent(typeof(CanvasGroup))]
    public sealed class BoardFeedback : MonoBehaviour
    {
        private CanvasGroup pill;
        private CanvasGroup hint;
        private Text label;

        public void Initialize(CanvasGroup boardHint, Text message)
        {
            hint = boardHint;
            label = message;
            pill = GetComponent<CanvasGroup>();
            pill.blocksRaycasts = false;
            pill.alpha = 0;
        }

        public void Show(string message)
        {
            if (!isActiveAndEnabled || string.IsNullOrEmpty(message)) return;
            StopAllCoroutines();
            label.text = message;
            hint.alpha = 0;
            pill.alpha = 1;
            StartCoroutine(Fade());
        }

        private IEnumerator Fade()
        {
            yield return new WaitForSecondsRealtime(1.9f);
            while (pill.alpha > 0)
            {
                pill.alpha = Mathf.MoveTowards(pill.alpha, 0, Time.unscaledDeltaTime / .25f);
                hint.alpha = 1 - pill.alpha;
                yield return null;
            }
        }

        private void OnDisable()
        {
            StopAllCoroutines();
            if (pill) pill.alpha = 0;
            if (hint) hint.alpha = 1;
        }
    }
}

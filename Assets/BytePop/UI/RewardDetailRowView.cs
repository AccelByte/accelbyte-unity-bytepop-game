using UnityEngine;
using UnityEngine.UI;

namespace BytePop
{
    public sealed class RewardDetailRowView : MonoBehaviour
    {
        public Text left, right;
        public BytePopTheme theme;
        public Image leftIcon, rightIcon;

        public void Set(string leftText, Sprite leftSprite, string rightText, Sprite rightSprite,
            bool rightIconLast = false, bool emphasizeLeft = true)
        {
            left.text = leftText;
            left.font = emphasizeLeft ? theme.displayFont : theme.font;
            left.gameObject.SetActive(!string.IsNullOrEmpty(leftText));
            SetIcon(leftIcon, leftSprite);
            right.text = rightText;
            right.gameObject.SetActive(!string.IsNullOrEmpty(rightText));
            SetIcon(rightIcon, rightSprite);
            if (rightIconLast) rightIcon.transform.SetAsLastSibling();
            else rightIcon.transform.SetAsFirstSibling();
            gameObject.SetActive(!string.IsNullOrEmpty(leftText) || !string.IsNullOrEmpty(rightText));
        }

        private static void SetIcon(Image image, Sprite sprite)
        {
            image.sprite = sprite;
            image.gameObject.SetActive(sprite != null);
        }
    }
}

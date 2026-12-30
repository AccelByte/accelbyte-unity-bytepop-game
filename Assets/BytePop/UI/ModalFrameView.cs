using UnityEngine;
using UnityEngine.UI;
namespace BytePop
{
    public sealed class ModalFrameView : MonoBehaviour
    {
        public Image hero;public Text title,body;public RectTransform content,actions;public BytePopTheme theme;
        public void Set(Sprite icon,string heading,string text)
        {hero.sprite=icon;title.text=heading;body.text=text;body.gameObject.SetActive(!string.IsNullOrEmpty(text));}
    }
}

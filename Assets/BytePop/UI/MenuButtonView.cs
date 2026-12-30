using UnityEngine;
using UnityEngine.UI;
namespace BytePop
{
    public sealed class MenuButtonView : MonoBehaviour
    {
        public ButtonView action;public Image icon;public Text label;
        public void SetSelected(bool selected) => label.color = selected
            ? new Color32(190, 75, 5, 255)
            : Color.white;
    }
}

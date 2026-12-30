using System;
using UnityEngine;
using UnityEngine.UI;
namespace BytePop
{
    public sealed class ButtonView : MonoBehaviour
    {
        public Button button;
        public Text label;
        public GameObject loading;
        public event Action Clicked;
        private void Awake()=>button.onClick.AddListener(Invoke);
        private void Invoke()
        {
            if (!button.IsInteractable()) return;
            var app = GetComponentInParent<ApplicationFlow>();
            Clicked?.Invoke();
            if (app && app.Sounds) app.Sounds.Play(SoundEffect.Click);
        }
        public void SetLabel(string value){if(label)label.text=value;}
        public void SetBusy(bool busy)
        {button.interactable=!busy;if(loading)loading.SetActive(busy);}
    }
}

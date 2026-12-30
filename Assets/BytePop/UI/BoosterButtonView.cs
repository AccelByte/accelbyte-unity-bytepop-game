using UnityEngine;
using UnityEngine.UI;
namespace BytePop
{
    public sealed class BoosterButtonView : MonoBehaviour
    {
        public ButtonView action;public Text caption;public Image icon;public bool shuffle;
        private bool pulsing;private float pulseStart;
        /// <param name="hammers">Owned hammers; ignored by the shuffle button.</param>
        public void Render(int hammers,bool enabled,bool armed,bool stuck)
        {
            caption.text=shuffle?"Shuffle · Free":"Hammer · "+hammers;
            action.button.interactable=shuffle||(enabled&&hammers>0);
            // A selected hammer is the active choice, so a stuck board only points to Shuffle without one.
            SetPulsing(shuffle?stuck&&!armed:armed);
        }
        private void SetPulsing(bool value)
        {
            if(pulsing==value)return;
            pulsing=value;pulseStart=Time.unscaledTime;Pose(0);
        }
        private void Update(){if(pulsing)Pose(Time.unscaledTime-pulseStart);}
        /// <summary>Once a second the button grows by 6% and its icon wiggles. At 0 both are at rest.</summary>
        private void Pose(float seconds)
        {
            float turn=seconds*2*Mathf.PI;
            GetComponent<PressFeedback>().RestScale=1+.03f*(1-Mathf.Cos(turn));
            icon.rectTransform.localRotation=Quaternion.Euler(0,0,9*Mathf.Sin(turn*2));
        }
    }
}

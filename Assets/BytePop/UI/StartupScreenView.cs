using UnityEngine;
using UnityEngine.UI;
namespace BytePop
{
    public sealed class StartupScreenView : MonoBehaviour
    {
        public ProgressBarView progress;public Text status;
        public void Set(float value,string text){progress.Set(value);status.text=text;}
    }
}

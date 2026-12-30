using UnityEngine;
using UnityEngine.UI;
namespace BytePop
{
    public class LabelPillView : MonoBehaviour
    {
        public Text label;
        public void Set(string value)=>label.text=value;
    }
}

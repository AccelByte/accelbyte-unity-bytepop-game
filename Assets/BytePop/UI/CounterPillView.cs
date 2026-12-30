using UnityEngine;
using UnityEngine.UI;
namespace BytePop
{
    public sealed class CounterPillView : MonoBehaviour
    {
        public Image icon;public Text value;
        public void Set(int count)=>value.text=count.ToString();
    }
}

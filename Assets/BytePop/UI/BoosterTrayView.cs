using UnityEngine;
using UnityEngine.UI;
namespace BytePop
{
    public sealed class BoosterTrayView : MonoBehaviour
    {
        public BoosterButtonView hammer,shuffle;public Text help;
        public void Render(int hammers,bool hammerEnabled,bool armed,bool stuck)
        {
            hammer.Render(hammers,hammerEnabled,armed,stuck);shuffle.Render(hammers,true,armed,stuck);
        }
    }
}

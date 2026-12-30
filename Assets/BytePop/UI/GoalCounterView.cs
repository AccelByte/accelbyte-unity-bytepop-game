using UnityEngine;
using UnityEngine.UI;
namespace BytePop
{
    public sealed class GoalCounterView : MonoBehaviour
    {
        public Image swatch;public Text label;public BytePopTheme theme;
        private Image done;
        public void SetTile(Sprite tile)
        {
            swatch.sprite = tile;
            swatch.type = Image.Type.Simple;
            swatch.color = Color.white;
            swatch.preserveAspect = true;
        }
        public void Set(int value,int target)
        {
            label.text=Mathf.Min(value,target)+"/"+target;
            bool complete=value>=target;
            // An image, because the game font has no check mark and phones would draw their own.
            if(complete&&!done)done=CreateCheck();
            if(done)done.gameObject.SetActive(complete);
            label.color=complete?new Color(.4f,.6f,.4f,.6f):theme.ink;
        }
        private Image CreateCheck()
        {
            var check=new GameObject("Done",typeof(RectTransform),typeof(Image)).GetComponent<Image>();
            check.transform.SetParent(swatch.transform,false);
            var rect=check.rectTransform;
            rect.anchorMin=rect.anchorMax=new Vector2(1,0);
            rect.anchoredPosition=new Vector2(-2,3);
            rect.sizeDelta=new Vector2(14,14);
            check.sprite=theme.accountVerified;
            check.preserveAspect=true;
            check.raycastTarget=false;
            return check;
        }
    }
}

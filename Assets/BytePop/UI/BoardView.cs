using System;
using System.Collections;
using UnityEngine;
namespace BytePop
{
    public sealed class BoardView : MonoBehaviour
    {
        public TileView[] tiles;
        public Sprite[] bodies;
        public Sprite goldBody, glint;
        private string attempt;
        private bool shuffled;
        public event Action<int> CellTapped;
        private Vector2[] positions;private Vector2 origin;private bool initialized;
        public void Initialize()
        {
            if(initialized)return;initialized=true;
            origin=((RectTransform)transform).anchoredPosition;positions=new Vector2[tiles.Length];
            for(int i=0;i<tiles.Length;i++)
            {
                int cell=i;positions[i]=((RectTransform)tiles[i].transform).anchoredPosition;
                tiles[i].button.onClick.AddListener(()=>CellTapped?.Invoke(cell));
            }
        }
        public void Draw(BytePopGame game,bool armed)
        {
            Initialize();StopAllCoroutines();RestorePositions();
            bool newBoard = attempt != game.State.attemptId;
            attempt = game.State.attemptId;
            for (int i = 0; i < tiles.Length; i++)
            {
                int color = game.State.grid[i];
                tiles[i].Draw(color, game.Needed(color), armed, bodies,
                    game.IsGold(i) ? goldBody : null, glint, newBoard, shuffled);
            }
            shuffled = false;
        }
        public void RestorePositions()
        {
            if(!initialized)return;
            ((RectTransform)transform).anchoredPosition=origin;
            for(int i=0;i<tiles.Length;i++)((RectTransform)tiles[i].transform).anchoredPosition=positions[i];
        }
        public void Invalid(int cell)=>StartCoroutine(InvalidAnimation(cell));
        private IEnumerator InvalidAnimation(int cell)
        {
            float t=0;var rect=(RectTransform)tiles[cell].transform;
            while(t<.23f)
            {
                t+=Time.unscaledDeltaTime;rect.anchoredPosition=positions[cell]+Vector2.right*Mathf.Sin(t/.23f*Mathf.PI*4)*3;
                yield return null;
            }
            rect.anchoredPosition=positions[cell];
        }
        public IEnumerator Pop(MoveResult result)
        {
            // A bonus collection animates like a pop but is excluded from the normal tile counter.
            var cells = result.GoldCell >= 0 ? new[] { result.GoldCell } : result.Cells;
            foreach (int i in cells) tiles[i].FinishTransformation();
            float t=0;
            while(t<.21f)
            {
                t+=Time.unscaledDeltaTime;float p=Mathf.Clamp01(t/.21f);
                foreach(int i in cells)
                {
                    tiles[i].transform.localScale=Vector3.one*Mathf.Lerp(1,.13f,p*p);
                    tiles[i].transform.localRotation=Quaternion.Euler(0,0,15*p);tiles[i].opacity.alpha=1-p;
                }
                yield return null;
            }
        }
        public IEnumerator Shuffle()
        {
            shuffled = true;
            float t=0;var rect=(RectTransform)transform;
            while(t<.28f){t+=Time.unscaledDeltaTime;rect.anchoredPosition=origin+Vector2.right*Mathf.Sin(t/.28f*Mathf.PI*4)*6;yield return null;}
            rect.anchoredPosition=origin;
        }
    }
}

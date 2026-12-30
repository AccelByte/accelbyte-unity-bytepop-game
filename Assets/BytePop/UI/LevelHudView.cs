using UnityEngine;
using UnityEngine.UI;
namespace BytePop
{
    public sealed class LevelHudView : MonoBehaviour
    {
        public Text level;public LabelPillView moves;public GoalCounterView yellow,pink;public ProgressBarView progress;
        public void Render(BytePopGame game)
        {
            var state=game.State;
            level.text="Level "+state.level;moves.Set("Moves "+state.moves);
            yellow.Set(state.yellow,game.YellowTarget);pink.Set(state.pink,game.PinkTarget);
            progress.Set((Mathf.Min(game.YellowTarget,state.yellow)+Mathf.Min(game.PinkTarget,state.pink))/(float)(game.YellowTarget+game.PinkTarget));
        }
    }
}

using System;
namespace BytePop
{
    public sealed class HowToPlayModalController : ModalControllerBase
    {
        public ButtonView back;public event Action BackRequested;
        public override void Initialize(){back.Clicked+=()=>BackRequested?.Invoke();}
        public void Display(BytePopGame game)=>Open(frame.theme.game,"How to Play",
            "<b>1.</b> Tap 2+ touching pink or yellow tiles. Tap a Gold Byte once to collect it for free.\n\n"+
            $"<b>2.</b> Collect {game.PinkTarget} pink and {game.YellowTarget} yellow tiles before you run out of moves.\n\n"+
            "<b>3.</b> Tap Shuffle when you have no matching goal-colour pairs. Shuffle is always free.\n\n"+
            "<b>4.</b> A hammer collects one isolated goal tile without using a move.\n\n"+
            "<b>5.</b> Check Events to see your current weekly goal and reward.");
    }
}

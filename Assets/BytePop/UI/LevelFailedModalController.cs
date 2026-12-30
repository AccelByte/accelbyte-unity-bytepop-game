using System;
namespace BytePop
{
    public sealed class LevelFailedModalController : ModalControllerBase
    {
        public ButtonView retry;public event Action RetryRequested;private bool initialized;
        public override void Initialize(){if(initialized)return;initialized=true;retry.Clicked+=()=>RetryRequested?.Invoke();}
        public void Display()=>Open(frame.theme.sun,"Almost there!","Out of moves. Give this level another try.");
    }
}

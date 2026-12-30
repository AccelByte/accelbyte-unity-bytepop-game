using System;

namespace BytePop
{
    public sealed class LevelCompleteModalController : ModalControllerBase
    {
        public RewardDetailRowView rewards;
        public ButtonView next;
        public event Action NextRequested;
        private bool initialized;

        public void Display(int coins)
        {
            string heading = coins > 0 ? $"Nice popping! You earned {coins} coins." : "Nice popping!";
            Open(frame.theme.celebration, "Level complete!", heading);
            rewards.Set(coins > 0 ? $"+{coins} coins" : null, coins > 0 ? frame.theme.coin : null, null, null);
        }

        public override void Initialize()
        {
            if (initialized) return;
            initialized = true;
            next.Clicked += () => NextRequested?.Invoke();
        }
    }
}

using System;
using System.Collections;
using UnityEngine;
namespace BytePop
{
    /// <summary>Drives the puzzle board, HUD and booster tray. Hammers and coins come from AGS through BytePopCommerce.</summary>
    public sealed class GameplayPresenter : MonoBehaviour
    {
        public RectTransform content;
        public GameplayHeaderView header;
        public LevelHudView hud;
        public StatusMessageView boardHelp;
        public BoardView board;
        public BoosterTrayView boosters;
        public BottomNavigationView navigation;

        public bool Busy { get; private set; }
        public bool Armed { get; private set; }
        public bool InputBlocked { get; set; }
        /// <summary>The board can be swapped without cutting off an animation or a hammer use.</summary>
        public bool Idle => !Busy && !InputBlocked && !pendingHammerCell.HasValue;
        public event Action<MoveResult> AttemptEnded;
        public event Action<string> Message;
        public event Action<SoundEffect> SoundRequested;

        private GameSession session;
        private BytePopCommerce commerce;
        // A hammer use whose AGS response was lost; it must be retried on the same tile.
        private int? pendingHammerCell;
        private bool initialized;

        public BytePopCommerce Commerce
        {
            get => commerce;
            set { commerce = value; pendingHammerCell = null; }
        }

        private int HammerCount => Commerce?.HammerCount ?? 0;

        public void Initialize(GameSession value)
        {
            session = value;
            if (initialized)
                return;
            initialized = true;
            board.Initialize();
            board.CellTapped += Tap;
            boosters.hammer.action.Clicked += ToggleHammer;
            boosters.shuffle.action.Clicked += Shuffle;
        }

        public void SetBoardVisible(bool visible)
        {
            hud.gameObject.SetActive(visible);
            boardHelp.gameObject.SetActive(visible);
            board.gameObject.SetActive(visible);
            boosters.gameObject.SetActive(visible);
        }

        public void Refresh()
        {
            if (session?.Game == null)
                return;
            var game = session.Game;
            bool stuck = game.CanPlay && !game.HasMatch();
            header.Render(Commerce?.Coins);
            hud.Render(game);
            if (!Busy)
                board.Draw(game, Armed);
            boosters.Render(HammerCount, Commerce?.Busy == false, Armed, stuck);
            boardHelp.Set(Armed ? "HAMMER READY: Tap one pink or yellow tile. Tap Hammer again to cancel." :
                stuck ? "No goal-colour matches left! Tap Shuffle for a free new board." :
                "Tap 2+ pink or yellow tiles together. Tap gold once for free.");
            boardHelp.label.color = Armed || stuck ? new Color(.6f, .33f, .08f) : new Color(.24f, .39f, .58f);
        }

        public void Tap(int cell)
        {
            if (Busy || InputBlocked || !session.Game.CanPlay)
                return;
            if (pendingHammerCell.HasValue && cell != pendingHammerCell.Value)
            {
                Message?.Invoke("Tap the same goal tile to finish the pending hammer use.");
                return;
            }
            // A Gold Byte is collected by any tap; the armed hammer is neither used nor disarmed.
            bool hammerTarget = Armed && Commerce != null && cell >= 0 && cell < BytePopGame.CellCount &&
                !session.Game.IsGold(cell) && session.Game.Needed(session.Game.State.grid[cell]);
            if (!hammerTarget)
            {
                ApplyTap(cell);
                return;
            }
            // Consume the hammer entitlement in AGS first; the tile pops only once AGS confirms.
            pendingHammerCell = cell;
            Busy = true;
            Commerce.UseHammer(ok =>
            {
                if (!this)
                    return;
                Busy = false;
                if (!Commerce.HammerUsePending)
                    pendingHammerCell = null;
                if (ok)
                    ApplyTap(cell);
                else
                {
                    Refresh();
                    Message?.Invoke("Hammer use could not be confirmed. Tap the same tile to retry.");
                }
            });
        }

        private void ApplyTap(int cell)
        {
            var game = session.Game;
            bool neededPink = game.State.pink < game.PinkTarget;
            bool neededYellow = game.State.yellow < game.YellowTarget;
            bool gold = game.IsGold(cell);
            var result = session.Tap(cell, Armed && !gold);
            if (!result.Accepted)
            {
                if (result.Message != null)
                {
                    Message?.Invoke(result.Message);
                    SoundRequested?.Invoke(SoundEffect.Invalid);
                    board.Invalid(cell);
                }
                return;
            }
            if (result.GoldCollected == 0)
                Armed = false;
            Busy = true;
            SoundRequested?.Invoke(result.GoldCollected > 0 ? SoundEffect.Coins : result.UsedHammer ? SoundEffect.Hammer :
                result.Cells.Length >= 5 ? SoundEffect.Cascade : SoundEffect.Pop);
            bool completedGoal = (neededPink && game.State.pink >= game.PinkTarget) ||
                (neededYellow && game.State.yellow >= game.YellowTarget);
            StartCoroutine(Pop(result, completedGoal));
        }

        private IEnumerator Pop(MoveResult result, bool completedGoal)
        {
            yield return board.Pop(result);
            Busy = false;
            Refresh();
            if (result.Won || result.Lost)
                AttemptEnded?.Invoke(result);
            else
            {
                if (completedGoal) SoundRequested?.Invoke(SoundEffect.Goal);
                Message?.Invoke(result.Message);
            }
        }

        public void ToggleHammer()
        {
            if (Busy || InputBlocked || pendingHammerCell.HasValue || !session.Game.CanPlay || HammerCount < 1 || Commerce.Busy)
                return;
            Armed = !Armed;
            SoundRequested?.Invoke(SoundEffect.Select);
            Refresh();
            Message?.Invoke(Armed ? "Hammer selected. Tap ONE pink or yellow tile." : "Hammer cancelled.");
        }

        public void Shuffle()
        {
            if (Busy || InputBlocked || pendingHammerCell.HasValue || !session.Shuffle())
                return;
            Armed = false;
            Refresh();
            Busy = true;
            SoundRequested?.Invoke(SoundEffect.Shuffle);
            StartCoroutine(ShuffleAnimation());
            Message?.Invoke("Board shuffled! No moves used.");
        }

        private IEnumerator ShuffleAnimation()
        {
            yield return board.Shuffle();
            Busy = false;
        }

        private void OnDisable()
        {
            StopAllCoroutines();
            Busy = false;
            Armed = false;
            if (board)
                board.RestorePositions();
        }
    }
}

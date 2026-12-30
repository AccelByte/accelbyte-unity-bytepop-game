using UnityEngine;
namespace BytePop
{
    public sealed class GameplayHeaderView : MonoBehaviour
    {
        public CounterPillView coins;

        /// <param name="balance">The AGS wallet balance, or null while it is unknown.</param>
        public void Render(int? balance)
        {
            coins.value.text = balance?.ToString("N0") ?? "–";
        }
    }
}

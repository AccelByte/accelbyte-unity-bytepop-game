using System;
using UnityEngine;
using UnityEngine.UI;

namespace BytePop
{
    /// <summary>The account menu opened from Profile.</summary>
    public sealed class ManageAccountModalController : ModalControllerBase
    {
        public ButtonView link, terms, privacy, delete, back;
        [Tooltip("Shows the player ID, which support needs to find a guest account.")]
        public GameObject playerIdRow;
        public Text playerId;
        public ButtonView copy;
        [Tooltip("Shown only for accounts that sign in with an email and password.")]
        public ButtonView changePassword, twoStep;

        public event Action LinkRequested, CopyRequested, ChangePasswordRequested, TwoStepRequested, TermsRequested, PrivacyRequested, DeleteRequested, BackRequested;

        public override void Initialize()
        {
            link.Clicked += () => LinkRequested?.Invoke();
            copy.Clicked += () => CopyRequested?.Invoke();
            changePassword.Clicked += () => ChangePasswordRequested?.Invoke();
            twoStep.Clicked += () => TwoStepRequested?.Invoke();
            terms.Clicked += () => TermsRequested?.Invoke();
            privacy.Clicked += () => PrivacyRequested?.Invoke();
            delete.Clicked += () => DeleteRequested?.Invoke();
            back.Clicked += () => BackRequested?.Invoke();
        }

        /// <param name="hasPassword">Whether the account signs in with an email and password.</param>
        /// <param name="twoStepAvailable">Whether AGS offers player two-step verification here (Private Cloud only).</param>
        public void Display(string id, bool hasPassword, bool twoStepAvailable)
        {
            changePassword.gameObject.SetActive(hasPassword);
            twoStep.gameObject.SetActive(hasPassword && twoStepAvailable);
            Open(frame.theme.accountPerson, "Manage Account", "");
            playerId.text = id;
            playerIdRow.SetActive(!string.IsNullOrEmpty(id));
        }
    }
}

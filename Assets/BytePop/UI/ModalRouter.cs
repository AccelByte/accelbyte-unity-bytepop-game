using UnityEngine;
namespace BytePop
{
    /// <summary>Shows at most one modal at a time over the gameplay pages.</summary>
    public sealed class ModalRouter : MonoBehaviour
    {
        public GameObject backdrop;
        public HowToPlayModalController howToPlay;
        public ManageAccountModalController manageAccount;
        public LinkAccountModalController linkAccount;
        public AccountFormModalController upgrade;
        public DeleteAccountModalController deleteAccount;
        public LegalModalController legal;
        public PasswordResetModalController passwordReset;
        public TwoStepModalController twoStep;
        public LevelCompleteModalController complete;
        public LevelFailedModalController failed;

        public ModalControllerBase Active { get; private set; }

        public void Initialize()
        {
            foreach (var modal in All())
                if (modal) modal.Initialize();
            HideAll();
        }

        public void Show(ModalControllerBase modal)
        {
            HideAll();
            backdrop.SetActive(true);
            Active = modal;
        }

        public void HideAll()
        {
            foreach (var modal in All())
                if (modal) modal.Hide();
            backdrop.SetActive(false);
            Active = null;
        }

        private ModalControllerBase[] All() => new ModalControllerBase[] { complete, failed, howToPlay, manageAccount, linkAccount, upgrade, deleteAccount, legal, passwordReset, twoStep };
    }
}

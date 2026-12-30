using System;
using System.Collections.Generic;
using BytePop.AGS.Access.Legal;
using UnityEngine;

namespace BytePop
{
    /// <summary>Asks the player to accept the required documents before playing. Each one opens in the browser.</summary>
    public sealed class LegalModalController : ModalControllerBase
    {
        [Tooltip("One copy is made for each document AGS returns.")]
        public ButtonView documentTemplate;
        public ButtonView agree, retry, logout;
        public StatusMessageView status;

        public event Action AgreeRequested, RetryRequested, LogoutRequested;
        public event Action<string> OpenRequested;

        private readonly List<ButtonView> buttons = new List<ButtonView>();
        private LegalDocument[] shown;

        public override void Initialize()
        {
            documentTemplate.gameObject.SetActive(false);
            agree.Clicked += () => AgreeRequested?.Invoke();
            retry.Clicked += () => RetryRequested?.Invoke();
            logout.Clicked += () => LogoutRequested?.Invoke();
        }

        public void Display(LoginController login)
        {
            var documents = login.LegalDocuments;
            bool ready = documents.Length > 0;
            Open(frame.theme.accountBook, "Before you play", ready
                ? "By tapping I agree, you confirm that you have read and accept:"
                : "You need to accept our documents to play.");
            if (shown != documents) ShowDocuments(documents);
            agree.gameObject.SetActive(ready);
            retry.gameObject.SetActive(!ready);
            // While AGS is busy, the full-screen spinner covers this window, so the buttons show no spinner of their own.
            foreach (var button in new[] { agree, retry, logout })
                button.button.interactable = !login.AccountBusy;
            status.Set(login.AccountBusy ? "" : login.Status, !login.AccountBusy && login.LoginFailed);
        }

        private void ShowDocuments(LegalDocument[] documents)
        {
            shown = documents;
            foreach (var old in buttons)
            {
                old.gameObject.SetActive(false);
                if (Application.isPlaying) Destroy(old.gameObject);
                else DestroyImmediate(old.gameObject);
            }
            buttons.Clear();
            foreach (var document in documents)
            {
                var button = Instantiate(documentTemplate, documentTemplate.transform.parent);
                // Keep them in order, right after the template.
                button.transform.SetSiblingIndex(documentTemplate.transform.GetSiblingIndex() + buttons.Count + 1);
                button.name = document.Name;
                button.SetLabel(document.Name);
                button.Clicked += () => OpenRequested?.Invoke(document.Url);
                button.gameObject.SetActive(true);
                buttons.Add(button);
            }
        }
    }
}

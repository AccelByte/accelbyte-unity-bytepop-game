using System;
using UnityEngine;
using UnityEngine.UI;

namespace BytePop
{
    /// <summary>Sets up, shows and turns off two-step verification for the signed-in player.</summary>
    public sealed class TwoStepModalController : ModalControllerBase
    {
        [Tooltip("The setup key row, shown while adding the game to an authenticator app.")]
        public GameObject keyRow;
        public Text key;
        public ButtonView copyKey;
        public TextInputView code;
        [Tooltip("The backup code list.")]
        public GameObject codesBox;
        public Text codes;
        public ButtonView primary, copyCodes, showCodes, turnOff, retry, back;
        public StatusMessageView status;

        public event Action CopyKeyRequested, CopyCodesRequested, SetupRequested, DoneRequested,
            ShowCodesRequested, TurnOffRequested, RetryRequested, BackRequested;
        public event Action<string> EnableRequested;

        private TwoStepStage stage;
        private bool confirmingOff;
        // What was rendered last, so the key and backup codes can be shown again when the player comes back.
        private TwoStepController shown;

        public override void Initialize()
        {
            copyKey.Clicked += () => CopyKeyRequested?.Invoke();
            copyCodes.Clicked += () => CopyCodesRequested?.Invoke();
            showCodes.Clicked += () => ShowCodesRequested?.Invoke();
            retry.Clicked += () => RetryRequested?.Invoke();
            back.Clicked += () => BackRequested?.Invoke();
            primary.Clicked += () =>
            {
                if (stage == TwoStepStage.Off) SetupRequested?.Invoke();
                else if (stage == TwoStepStage.Setup) EnableRequested?.Invoke(code.Value);
                else if (stage == TwoStepStage.BackupCodes) DoneRequested?.Invoke();
            };
            // Turning protection off takes a second tap.
            turnOff.Clicked += () =>
            {
                if (confirmingOff) { confirmingOff = false; TurnOffRequested?.Invoke(); return; }
                confirmingOff = true;
                turnOff.SetLabel("Tap again to turn off");
                status.Set("Without it, anyone with your password can sign in.", true);
            };
            code.input.onValidateInput += (text, index, value) => char.IsDigit(value) ? value : '\0';
        }

        public void Display(TwoStepController twoStep)
        {
            Open(frame.theme.accountVerified, "Two-Step Verification", "");
            code.Clear();
            Render(twoStep);
        }

        public void Render(TwoStepController twoStep)
        {
            if (stage != twoStep.Stage)
            {
                code.Clear();
                confirmingOff = false;
            }
            shown = twoStep;
            stage = twoStep.Stage;
            bool busy = twoStep.Busy;
            frame.body.text = Body(twoStep);
            frame.body.gameObject.SetActive(frame.body.text.Length > 0);

            bool setup = stage == TwoStepStage.Setup, list = stage == TwoStepStage.BackupCodes, on = stage == TwoStepStage.On;
            keyRow.SetActive(setup && twoStep.Setup != null);
            key.text = twoStep.Setup?.Key ?? "";
            code.gameObject.SetActive(setup);
            codesBox.SetActive(list && twoStep.BackupCodes.Length > 0);
            codes.text = Columns(twoStep.BackupCodes);
            copyCodes.gameObject.SetActive(list && twoStep.BackupCodes.Length > 0);
            primary.gameObject.SetActive(stage == TwoStepStage.Off || setup || list);
            primary.SetLabel(stage == TwoStepStage.Off ? "Set Up" : setup ? "Turn On" : "I've Saved My Codes");
            showCodes.gameObject.SetActive(on);
            turnOff.gameObject.SetActive(on);
            if (!confirmingOff) turnOff.SetLabel("Turn Off");
            retry.gameObject.SetActive(stage == TwoStepStage.Failed);
            back.gameObject.SetActive(!list);

            foreach (var button in new[] { primary, copyCodes, showCodes, turnOff, retry, back, copyKey })
                button.SetBusy(busy);
            code.SetBusy(busy);
            if (!confirmingOff || busy)
                status.Set(busy ? "Working…" : twoStep.Message, !busy && twoStep.MessageIsError);
        }

        private static string Body(TwoStepController twoStep)
        {
            switch (twoStep.Stage)
            {
                case TwoStepStage.Off:
                    return "Off. Add a code from an authenticator app, such as Google Authenticator or Microsoft Authenticator, to every login.";
                case TwoStepStage.Setup:
                    return "Add this key to your authenticator app, then enter the 6-digit code it shows.";
                case TwoStepStage.On:
                    return "On. Each login asks for a code from your authenticator app.";
                default:
                    return "";
            }
        }

        private static string Columns(string[] list)
        {
            var lines = new System.Text.StringBuilder();
            for (int i = 0; i < list.Length; i += 2)
            {
                if (i > 0) lines.Append('\n');
                lines.Append(list[i]);
                if (i + 1 < list.Length) lines.Append("      ").Append(list[i + 1]);
            }
            return lines.ToString();
        }

        private void OnDisable()
        {
            ClearSecrets();
            confirmingOff = false;
            shown = null;
        }

        private void ClearSecrets()
        {
            code.Clear();
            key.text = "";
            codes.text = "";
        }

        private void OnApplicationPause(bool paused) => Paused(paused);

        /// <summary>Clears every secret on screen while the game is in the background, like the other account windows.</summary>
        /// <remarks>The key and backup codes stay in <see cref="TwoStepController"/> and come back when the player returns:
        /// setup needs the player to leave the game to add the key to an authenticator app or to save the codes.</remarks>
        internal void Paused(bool paused)
        {
            if (paused)
                ClearSecrets();
            else if (shown != null && isActiveAndEnabled)
            {
                Render(shown);
            }
        }
    }
}

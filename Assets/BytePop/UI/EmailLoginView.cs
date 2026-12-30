using System;
using UnityEngine;
namespace BytePop
{
    /// <summary>Email and password login, then the two-step code when the account has one.</summary>
    public sealed class EmailLoginView : MonoBehaviour
    {
        public TextInputView email,password;
        public ButtonView submit,back;
        public StatusMessageView message;
        [Header("Forgot password and two-step code")]
        public ButtonView forgot;
        public TextInputView code;
        public ButtonView switchCode;
        public event Action Submitted,BackRequested,ForgotRequested,CancelCodeRequested;
        /// <summary>Gives the code and whether it is a backup code.</summary>
        public event Action<string,bool> CodeSubmitted;
        private ModalFrameView frame;
        private bool codeMode,backupCode;
        public bool CodeMode=>codeMode;
        public void Initialize()
        {
            frame=GetComponent<ModalFrameView>();
            submit.Clicked+=()=>{if(codeMode)CodeSubmitted?.Invoke(code.Value,backupCode);else Submitted?.Invoke();};
            back.Clicked+=()=>{if(codeMode)CancelCodeRequested?.Invoke();else BackRequested?.Invoke();};
            forgot.Clicked+=()=>ForgotRequested?.Invoke();
            switchCode.Clicked+=()=>{backupCode=!backupCode;code.Clear();ShowCode();};
            code.input.onValidateInput+=(text,index,value)=>char.IsWhiteSpace(value)?'\0':value;
        }
        public void Render(LoginController login)
        {
            var state=login.State;
            // Keep the code step while the code is being checked.
            if(state==AuthenticationState.VerificationRequired){if(!codeMode)EnterCodeMode(login);}
            else if(state!=AuthenticationState.SigningIn&&codeMode)LeaveCodeMode();
            bool busy=state==AuthenticationState.SigningIn;
            email.SetBusy(busy);password.SetBusy(busy);code.SetBusy(busy);submit.SetBusy(busy);back.SetBusy(busy);forgot.SetBusy(busy);switchCode.SetBusy(busy);
            switchCode.gameObject.SetActive(codeMode&&login.CanUseAuthenticator&&login.CanUseBackupCode);
            submit.SetLabel(codeMode?(busy?"Checking…":"Verify"):busy?"Logging in…":"Log in");
            back.SetLabel(codeMode?"Cancel":"Back");
            message.Set(login.Status,login.LoginFailed);
        }
        private void EnterCodeMode(LoginController login)
        {
            codeMode=true;backupCode=!login.CanUseAuthenticator;code.Clear();ClearSecrets();ShowCode();
        }
        private void LeaveCodeMode()
        {
            codeMode=false;code.Clear();
            email.gameObject.SetActive(true);password.gameObject.SetActive(true);forgot.gameObject.SetActive(true);code.gameObject.SetActive(false);
            if(frame)frame.Set(frame.theme.device,"Login with AGS","Already have an account? Sign in here.");
        }
        private void ShowCode()
        {
            email.gameObject.SetActive(false);password.gameObject.SetActive(false);forgot.gameObject.SetActive(false);code.gameObject.SetActive(true);
            code.SetLabel(backupCode?"Backup code":"Authenticator code");
            code.input.characterLimit=backupCode?16:6;
            code.input.keyboardType=TouchScreenKeyboardType.NumberPad;
            switchCode.SetLabel(backupCode?"Use your authenticator app instead":"Use a backup code instead");
            if(frame)frame.Set(frame.theme.accountVerified,"Two-Step Verification",backupCode
                ?"Enter one of the backup codes you saved. Each code works once."
                :"Open your authenticator app and enter the 6-digit code for Byte Pop.");
        }
        /// <summary>Leaves the code step without telling the login controller. Used when the form is hidden.</summary>
        public void Reset(){if(codeMode)LeaveCodeMode();}
        public void ClearSecrets(){password.Clear();code.Clear();}
        private void OnApplicationPause(bool paused){if(paused)ClearSecrets();}
    }
}

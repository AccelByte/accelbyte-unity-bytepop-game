using System;
using UnityEngine;
using BytePop.AGS.Access.Authentication;
namespace BytePop
{
    public sealed class AccountFormModalController : ModalControllerBase
    {
        public TextInputView username,email,password,confirmation,code;
        public ButtonView submit,back,sendCode;
        public StatusMessageView status;
        public event Action Submitted,BackRequested,SendCodeRequested;
        public override void Initialize()
        {
            submit.Clicked+=()=>Submitted?.Invoke();back.Clicked+=()=>BackRequested?.Invoke();
            sendCode.Clicked+=()=>SendCodeRequested?.Invoke();
            email.input.onValueChanged.AddListener(_=>code.Clear());
            code.input.onValidateInput+=(text,index,value)=>char.IsWhiteSpace(value)?'\0':value;
        }
        public void Display(AccountController account)
        {Open(frame.theme.accountEmail,"Upgrade AGS Account","Add email and password to your guest account.");Render(account);}
        public void Render(AccountController account)
        {
            var rules=account.Summary?.Requirements;
            username.SetHint(rules?.Hint(AccountField.Username)??"English letters and numbers only; no spaces or symbols. Used for username and both display names. Reopen Link Account to load length limits.");
            email.SetHint(rules?.Hint(AccountField.Email)??"Use a valid email address.");
            password.SetHint(rules?.Hint(AccountField.Password)??"Requirements unavailable; the server will validate this password.");
            username.SetError(account.ErrorField==AccountField.Username);email.SetError(account.ErrorField==AccountField.Email);
            password.SetError(account.ErrorField==AccountField.Password);confirmation.SetError(account.ErrorField==AccountField.Confirmation);code.SetError(account.ErrorField==AccountField.Code);
            foreach(var field in new[]{username,email,password,confirmation,code})field.SetBusy(account.Busy);
            submit.SetBusy(account.Busy);back.SetBusy(account.Busy);sendCode.SetBusy(account.Busy);
            status.Set(account.Busy?"Working…":account.Message,!account.Busy&&account.MessageIsError);
        }
        public void ClearSecrets(){password.Clear();confirmation.Clear();code.Clear();}
        private void OnDisable()=>ClearSecrets();
        private void OnApplicationPause(bool paused){if(paused)ClearSecrets();}
    }
}

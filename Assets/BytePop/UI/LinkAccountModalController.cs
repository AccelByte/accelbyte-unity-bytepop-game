using System;
using UnityEngine;
using BytePop.AGS.Access.Authentication;
namespace BytePop
{
    public sealed class LinkAccountModalController : ModalControllerBase
    {
        public ButtonView google,apple,upgrade,retry,back;
        public StatusMessageView status;
        public event Action<LoginMethod> LinkRequested,UnlinkRequested;
        public event Action UpgradeRequested,RetryRequested,BackRequested;
        private AccountController account;
        // The provider waiting for a second tap to confirm unlinking.
        private LoginMethod? confirming;
        public override void Initialize()
        {
            google.Clicked+=()=>ProviderClicked(LoginMethod.Google);apple.Clicked+=()=>ProviderClicked(LoginMethod.Apple);
            upgrade.Clicked+=()=>UpgradeRequested?.Invoke();retry.Clicked+=()=>RetryRequested?.Invoke();back.Clicked+=BackClicked;
        }
        private void ProviderClicked(LoginMethod method)
        {
            if(account?.Summary==null||account.Busy)return;
            if(!account.Summary.IsLinked(method)){LinkRequested?.Invoke(method);return;}
            // A blocked unlink goes straight to the controller, which explains why.
            if(confirming==method||account.CheckUnlink(method)==UnlinkSafety.Blocked)
            {confirming=null;UnlinkRequested?.Invoke(method);return;}
            confirming=method;Render(account);
        }
        private void BackClicked()
        {
            if(confirming==null){BackRequested?.Invoke();return;}
            confirming=null;Render(account);
        }
        public void Display(AccountController account)
        {confirming=null;Open(frame.theme.accountLink,"Link Account","Add or remove a sign-in method.");Render(account);}
        public void Render(AccountController value)
        {
            account=value;
            var s=account.Summary;bool ready=s!=null&&!account.Busy;
            if(!ready)confirming=null;
            RenderProvider(google,LoginMethod.Google,ready);RenderProvider(apple,LoginMethod.Apple,ready);
            upgrade.SetBusy(!ready||!s.CanUpgrade||confirming!=null);upgrade.SetLabel(s!=null&&!s.CanUpgrade?"AGS email already added":"Upgrade AGS Account");
            retry.gameObject.SetActive(!account.Busy&&s==null);back.SetBusy(account.Busy);
            if(confirming is LoginMethod method){status.Set(ConfirmText(method),true);return;}
            status.Set(account.Busy?"Working…":!string.IsNullOrEmpty(account.Message)?account.Message:
                s==null?"Could not load account details.":s.CanUpgrade?"Guest account · No AGS email added":"AGS account · "+s.Email,!string.IsNullOrEmpty(account.Message));
        }
        // Linking needs the native provider on this platform; unlinking only needs the AGS session.
        private void RenderProvider(ButtonView button,LoginMethod method,bool ready)
        {
            bool linked=account.Summary?.IsLinked(method)==true;
            button.gameObject.SetActive(linked||account.login.IsProviderVisible(method,Application.platform));
            button.SetLabel(confirming==method?"Confirm unlink "+method:linked?"Unlink "+method:"Link to "+method);
            button.SetBusy(!ready||(confirming!=null&&confirming!=method)||(!linked&&!account.login.Provider(method).Available));
        }
        private string ConfirmText(LoginMethod method)=>
            (account.CheckUnlink(method)==UnlinkSafety.AllowedThisDeviceOnly?"This device will be your only way to sign in. ":$"You can no longer sign in with {method}. ")+
            $"You can't link a different {method} account later.";
    }
}

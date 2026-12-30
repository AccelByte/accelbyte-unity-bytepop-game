using System;
using UnityEngine;
using UnityEngine.UI;
using BytePop.AGS.Access.Authentication;
namespace BytePop
{
    public sealed class LoginScreenView : MonoBehaviour
    {
        public Text title;public StatusMessageView message;public Image hero;
        public ButtonView login,quit,ags,google,apple;public BytePopTheme theme;
        public GameObject menu;public EmailLoginView emailForm;
        public event Action LoginRequested,QuitRequested,ForgotPasswordRequested,CancelCodeRequested;
        public event Action<string,bool> CodeSubmitted;
        public event Action<string,string> EmailLoginRequested;
        public event Action<LoginMethod> ProviderLoginRequested;
        private bool initialized,emailMode;private LoginController current;
        public void Initialize()
        {
            if(initialized)return;initialized=true;
            MascotBurst.Behind(hero, theme.loginMascot, theme.mascotBurst, 270, .32f, peek: true);
            login.Clicked+=()=>LoginRequested?.Invoke();quit.Clicked+=()=>QuitRequested?.Invoke();
            ags.Clicked+=ShowEmail;
            google.Clicked+=()=>ProviderLoginRequested?.Invoke(LoginMethod.Google);
            apple.Clicked+=()=>ProviderLoginRequested?.Invoke(LoginMethod.Apple);
            emailForm.Initialize();emailForm.BackRequested+=ShowMenu;
            emailForm.ForgotRequested+=()=>ForgotPasswordRequested?.Invoke();
            emailForm.CancelCodeRequested+=()=>CancelCodeRequested?.Invoke();
            emailForm.CodeSubmitted+=(code,backup)=>{CodeSubmitted?.Invoke(code,backup);emailForm.code.Clear();};
            emailForm.Submitted+=()=>
            {
                string secret=emailForm.password.Value;
                EmailLoginRequested?.Invoke(emailForm.email.Value,secret);emailForm.ClearSecrets();
            };
            quit.gameObject.SetActive(Application.platform!=RuntimePlatform.IPhonePlayer);
            google.gameObject.SetActive(false);
            apple.gameObject.SetActive(false);
            ShowMenu();
        }
        public void ShowEmail()
        {
            emailMode=true;menu.SetActive(false);emailForm.gameObject.SetActive(true);
            // The form is not rendered while hidden, so it may still be locked from the previous login.
            if(current)emailForm.Render(current);
            emailForm.message.Set("");
        }
        public void ShowMenu(){emailMode=false;emailForm.ClearSecrets();emailForm.Reset();emailForm.gameObject.SetActive(false);menu.SetActive(true);}
        public void ClearSecrets(){emailForm.ClearSecrets();}
        public void Render(LoginController authentication)
        {
            current=authentication;var state=current.State;
            google.gameObject.SetActive(current.IsProviderVisible(LoginMethod.Google,Application.platform));
            apple.gameObject.SetActive(current.IsProviderVisible(LoginMethod.Apple,Application.platform));
            bool busy=state==AuthenticationState.SigningIn||state==AuthenticationState.LegalRequired||state==AuthenticationState.DeletionScheduled||state==AuthenticationState.SigningOut;
            if(state==AuthenticationState.SigningOut)ShowMenu();
            // A Google or Apple login can also ask for a two-step code, which the email form shows.
            if(state==AuthenticationState.VerificationRequired&&!emailMode)ShowEmail();
            // Cancelling the code returns to the menu the player came from.
            if(emailMode&&emailForm.CodeMode&&state==AuthenticationState.SignedOut&&!current.LoginFailed&&current.Method!=LoginMethod.Ags)ShowMenu();
            if(emailMode){emailForm.Render(current);return;}
            title.text=state==AuthenticationState.SigningOut?"Signing out…":state==AuthenticationState.SigningIn?"Connecting…":"Welcome to Byte Pop!";
            hero.sprite=current.LoginFailed?theme.warning:theme.loginMascot;
            message.Set(string.IsNullOrEmpty(current.Status)?"Choose how to play.":current.Status,current.LoginFailed);
            login.SetLabel(busy&&current.Method==LoginMethod.DeviceId?"Logging in…":current.LoginFailed&&current.Method==LoginMethod.DeviceId?"Retry login":"Login with Device ID");
            login.SetBusy(busy);ags.SetBusy(busy);
            google.SetBusy(busy||!current.Provider(LoginMethod.Google).Available);apple.SetBusy(busy||!current.Provider(LoginMethod.Apple).Available);
        }
        private void OnApplicationPause(bool paused){if(paused)ClearSecrets();}
    }
}

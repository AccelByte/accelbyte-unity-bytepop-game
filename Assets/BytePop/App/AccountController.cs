using System;
using BytePop.AGS.Access.AccountLinking;
using BytePop.AGS.Access.Authentication;
using UnityEngine;
namespace BytePop
{
    public sealed class AccountController : MonoBehaviour
    {
        public LoginController login;
        public AccountLinkingWrapper accounts;
        public AccountSummary Summary { get; private set; }
        public bool Busy { get; private set; }
        public string Message { get; private set; }="";
        public bool MessageIsError { get; private set; }
        public AccountField ErrorField { get; private set; }
        [NonSerialized] private string verificationEmail;
        private int operation;
        private bool configured;
        public event Action Changed,Upgraded;
        public event Action<LoginMethod> Unlinked;
        /// <summary>AGS accepted the deletion of this player and the session has ended. Gives the player ID and the deletion date, or null when the date is unknown.</summary>
        public event Action<string, DateTime?> Deleted;
        public void Configure(LoginController value)
        {
            if(login)login.Changed-=SessionChanged;
            login=value;login.Changed+=SessionChanged;configured=false;Reset();
        }
        private void SessionChanged(){if(login.State!=AuthenticationState.SignedIn)Reset();}
        private bool Begin()
        {
            if(Busy||!login.TryBeginAccountOperation())return false;
            if(!configured){accounts.Initialize(login.client);configured=true;}
            Busy=true;Message="";MessageIsError=false;ErrorField=AccountField.None;operation++;Changed?.Invoke();return true;
        }
        private bool Current(int current)=>current==operation&&login.State==AuthenticationState.SignedIn;
        private void Finish(int current,AccountActionResult result)
        {
            if(!Current(current))return;
            Busy=false;Message=result.Message;ErrorField=result.Field;MessageIsError=!result.Success&&!result.Cancelled;login.EndAccountOperation();Changed?.Invoke();
        }
        public void Refresh()
        {
            if(!Begin())return;int current=operation;Summary=null;
            accounts.Refresh((result,summary)=>
            {
                if(!Current(current)||!Busy)return;
                if(result.Success&&summary?.PlayerId==login.PlayerId)Summary=summary;
                else if(result.Success)result=AccountActionResult.Fail("Account identity changed. Please retry.");
                Finish(current,result);
            });
        }
        public void Link(LoginMethod method)
        {
            if(Summary==null||Summary.IsLinked(method)||!Begin())return;
            int current=operation;string playerId=login.PlayerId;var provider=login.Provider(method);
            if(provider==null){Finish(current,AccountActionResult.Fail("Provider unavailable on this platform."));return;}
            provider.Request(credential=>
            {
                if(!Current(current)||!Busy)return;
                if(!credential.Result.Success){Finish(current,credential.Result);return;}
                accounts.Link(method,credential.Token,result=>
                {
                    if(!Current(current)||!Busy)return;
                    if(login.PlayerId!=playerId){Finish(current,AccountActionResult.Fail("Account identity changed. Please sign out."));return;}
                    Finish(current,result);
                    if(result.Success){login.RefreshIdentity();Refresh();}
                });
            });
        }
        public UnlinkSafety CheckUnlink(LoginMethod method)=>Summary?.CheckUnlink(method,login.Method)??UnlinkSafety.Blocked;
        public void Unlink(LoginMethod method)
        {
            if(Busy||Summary==null||!Summary.IsLinked(method))return;
            if(CheckUnlink(method)==UnlinkSafety.Blocked)
            {
                ValidationError((Summary.CanUpgrade?"Upgrade to an AGS account first. ":"Verify your AGS email first. ")+
                    $"Without {method}, you could lose access to this account.");
                return;
            }
            if(!Begin())return;
            int current=operation;string playerId=login.PlayerId;
            accounts.Unlink(method,result=>
            {
                if(!Current(current)||!Busy)return;
                if(login.PlayerId!=playerId){Finish(current,AccountActionResult.Fail("Account identity changed. Please sign out."));return;}
                Finish(current,result);
                if(result.Success){Refresh();Unlinked?.Invoke(method);}
            });
        }
        /// <summary>Requests the deletion of this account, then ends the session.</summary>
        /// <param name="password">Only used by accounts that have an email and password.</param>
        public void Delete(string password)
        {
            if (Busy || Summary == null) return;
            if (!login.deletion) { ValidationError("Account deletion is not available."); return; }
            bool hasPassword = !Summary.CanUpgrade;
            if (hasPassword && string.IsNullOrEmpty(password))
            {
                ValidationError("Password: enter your password.", AccountField.Password);
                return;
            }
            if (!Begin()) return;
            int current = operation;
            string playerId = login.PlayerId;
            void Submitted(AccountActionResult result, DateTime? date)
            {
                if (!Current(current) || !Busy) return;
                if (!result.Success) { Finish(current, result); return; }
                login.EndDeletedSession();
                Deleted?.Invoke(playerId, date);
            }

            if (hasPassword) { login.deletion.SubmitWithPassword(password, Submitted); return; }
            var method = login.Method;
            if (method == LoginMethod.DeviceId) { login.deletion.SubmitWithPlatform(method, null, Submitted); return; }
            var provider = login.Provider(method);
            if (provider == null) { Finish(current, AccountActionResult.Fail("Log out, sign in again, then retry.")); return; }
            // The session continues after its own provider is unlinked, but AGS can no longer confirm the owner with it.
            if (!Summary.IsLinked(method))
            {
                Finish(current, AccountActionResult.Fail($"This account is no longer linked to {method}. Log out, then sign in another way to delete it."));
                return;
            }
            provider.Request(credential =>
            {
                if (!Current(current) || !Busy) return;
                if (!credential.Result.Success) { Finish(current, credential.Result); return; }
                login.deletion.SubmitWithPlatform(method, credential.Token, Submitted);
            });
        }
        private void ValidationError(string message,AccountField field=AccountField.None)
        {ErrorField=field;Message=message;MessageIsError=true;Changed?.Invoke();}
        private bool ValidateRule(AccountField field,string value)
        {
            string message=(Summary?.Requirements??(field==AccountField.Username?new UpgradeRequirements():null))?.Validate(field,value);
            if(string.IsNullOrEmpty(message))return true;
            ValidationError(message,field);return false;
        }
        private bool ValidateEmail(string email)
        {
            if(string.IsNullOrEmpty(email)||!System.Text.RegularExpressions.Regex.IsMatch(email,@"^[^@\s]+@[^@\s]+\.[^@\s]+$"))
            {ValidationError("Email: enter a valid address, such as name@example.com.",AccountField.Email);return false;}
            return ValidateRule(AccountField.Email,email);
        }
        public void SendCode(string email)
        {
            if(Busy||Summary==null||!Summary.CanUpgrade)return;
            email=(email??"").Trim();
            if(!ValidateEmail(email))return;
            if(!Begin())return;int current=operation;
            accounts.SendCode(email,result=>
            {
                if(!Current(current)||!Busy)return;
                if(result.Success){verificationEmail=email;result=AccountActionResult.Ok("Code sent to "+email+". Check your email.");}
                Finish(current,result);
            });
        }
        public void Upgrade(string name,string email,string secret,string confirmation,string code)
        {
            if(Busy||Summary==null||!Summary.CanUpgrade)return;
            name=(name??"").Trim();email=(email??"").Trim();code=code??"";
            if(string.IsNullOrEmpty(name)){ValidationError("Username: enter a username.",AccountField.Username);return;}
            if(!ValidateRule(AccountField.Username,name)||!ValidateEmail(email))return;
            if(string.IsNullOrEmpty(secret)){ValidationError("Password: enter a password.",AccountField.Password);return;}
            if(!ValidateRule(AccountField.Password,secret))return;
            if(secret!=confirmation){ValidationError("Confirm password: your passwords do not match.",AccountField.Confirmation);return;}
            if(!string.Equals(email,verificationEmail,StringComparison.OrdinalIgnoreCase))
            {ValidationError("Code: use Send Code for this email address first.",AccountField.Code);return;}
            if(string.IsNullOrEmpty(code)||Array.Exists(code.ToCharArray(),char.IsWhiteSpace))
            {ValidationError("Code: enter the verification code without whitespace.",AccountField.Code);return;}
            if(!Begin())return;int current=operation;string playerId=login.PlayerId;
            accounts.Upgrade(name,email,secret,code,result=>
            {
                if(!Current(current)||!Busy)return;
                if(login.PlayerId!=playerId){Finish(current,AccountActionResult.Fail("Account identity changed. Please sign out."));return;}
                Finish(current,result);
                if(result.Success){ClearSecrets();login.RefreshIdentity();Refresh();Upgraded?.Invoke();}
            });
        }
        public void ClearSecrets(){verificationEmail=null;}
        public void Close()
        {
            if(Busy)return;ClearSecrets();Message="";MessageIsError=false;ErrorField=AccountField.None;Changed?.Invoke();
        }
        private void Reset()
        {
            operation++;Busy=false;Summary=null;Message="";MessageIsError=false;ErrorField=AccountField.None;ClearSecrets();accounts?.Clear();
        }
        private void OnDestroy(){if(login)login.Changed-=SessionChanged;ClearSecrets();accounts?.Clear();}
    }
}

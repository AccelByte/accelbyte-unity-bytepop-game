using System;
using NUnit.Framework;
using UnityEngine;
using BytePop.AGS.Access.AccountLinking;
using BytePop.AGS.Access.Authentication;
namespace BytePop.Tests
{
    public sealed class AccountUpgradeTests
    {
        public class FakeAccounts : AccountLinkingWrapper
        {
            public int sends,upgrades,unlinks;public AccountSummary Next;public Action<AccountActionResult> unlinked;public string sentEmail,submittedName,submittedEmail,submittedPassword,submittedCode;
            public Action<AccountActionResult> sent,upgraded;public UpgradeRequirements Requirements;
            public override void Initialize(AGS.AgsClient client){}
            public override void Refresh(Action<AccountActionResult,AccountSummary> done)=>done(AccountActionResult.Ok(),Next??new AccountSummary{PlayerId="test-player",Requirements=Requirements});
            public override void Unlink(LoginMethod method,Action<AccountActionResult> done){unlinks++;unlinked=done;}
            public override void SendCode(string email,Action<AccountActionResult> done){sends++;sentEmail=email;sent=done;}
            public override void Upgrade(string username,string email,string password,string code,Action<AccountActionResult> done){upgrades++;submittedName=username;submittedEmail=email;submittedPassword=password;submittedCode=code;upgraded=done;}
        }
        GameObject root;LoginController login;AccountController account;FakeAccounts api;AuthenticationTests.FakeAuth auth;
        [SetUp]public void Setup()
        {
            root=new GameObject("Combined upgrade tests");login=root.AddComponent<LoginController>();
            login.client=root.AddComponent<AuthenticationTests.FakeClient>();auth=root.AddComponent<AuthenticationTests.FakeAuth>();login.auth=auth;
            login.lobby=root.AddComponent<AuthenticationTests.FakeLobby>();login.profile=root.AddComponent<AuthenticationTests.FakeProfile>();
            login.Login();auth.login(true);api=root.AddComponent<FakeAccounts>();account=root.AddComponent<AccountController>();account.accounts=api;account.Configure(login);account.Refresh();
        }
        [TearDown]public void Teardown()=>UnityEngine.Object.DestroyImmediate(root);
        void Send(){account.SendCode(" player@example.com ");api.sent(AccountActionResult.Ok());}
        [Test]public void CodeRequestUsesEmailOnlyAndReportsInlineSuccess()
        {Send();Assert.That(api.sentEmail,Is.EqualTo("player@example.com"));Assert.That(account.Message,Does.Contain("Code sent"));Assert.That(account.MessageIsError,Is.False);Assert.That(api.upgrades,Is.Zero);}
        [Test]public void FailedSendCanRetryWithoutLeavingForm()
        {account.SendCode("player@example.com");api.sent(AccountActionResult.Fail("Please retry"));Assert.That(account.MessageIsError,Is.True);account.SendCode("player@example.com");Assert.That(api.sends,Is.EqualTo(2));}
        [Test]public void BusyRequestBlocksDuplicatesAndLogoutUntilSettled()
        {account.SendCode("player@example.com");account.SendCode("player@example.com");account.Upgrade("name","player@example.com","password","password","123456");login.Logout();Assert.That(api.sends,Is.EqualTo(1));Assert.That(api.upgrades,Is.Zero);Assert.That(auth.logouts,Is.Zero);api.sent(AccountActionResult.Fail("retry"));Assert.That(login.AccountBusy,Is.False);}
        [Test]public void UpgradeReadsCurrentCorrectedFieldsAfterServerFailure()
        {Send();account.Upgrade("oldname","player@example.com","first-password","first-password","123456");api.upgraded(AccountActionResult.Fail("Invalid code"));Assert.That(account.Message,Is.EqualTo("Invalid code"));Assert.That(account.MessageIsError,Is.True);account.Upgrade("newname","player@example.com","new-password","new-password","654321");Assert.That(api.submittedName,Is.EqualTo("newname"));Assert.That(api.submittedPassword,Is.EqualTo("new-password"));Assert.That(api.submittedCode,Is.EqualTo("654321"));}
        [Test]public void ChangingEmailRequiresItsOwnCode()
        {Send();account.Upgrade("name","other@example.com","password","password","123456");Assert.That(api.upgrades,Is.Zero);Assert.That(account.Message,Does.Contain("this email"));}
        [Test]public void InvalidFormAndCodeNeverSubmit()
        {account.SendCode("");Assert.That(api.sends,Is.Zero);Send();account.Upgrade("name","player@example.com","password","different","123456");account.Upgrade("name","player@example.com","password","password","");Assert.That(api.upgrades,Is.Zero);}
        [TestCase("AbC-12_XyZ!")][TestCase("xy")]
        public void CodeAcceptsTextAndPreservesCaseWithoutLengthRestriction(string code)
        {Send();account.Upgrade("name","player@example.com","password","password",code);Assert.That(api.submittedCode,Is.EqualTo(code));}
        [TestCase("ab cd")][TestCase("\tcode")][TestCase("code\n")][TestCase("code\u00a0text")]
        public void CodeRejectsWhitespace(string code)
        {Send();account.Upgrade("name","player@example.com","password","password",code);Assert.That(api.upgrades,Is.Zero);Assert.That(account.MessageIsError,Is.True);}
        [Test]public void NamespaceRulesIdentifyInvalidUsernameAndPasswordBeforeSubmitting()
        {api.Requirements=AccountRequirementTests.ExampleRules();account.Refresh();Send();account.Upgrade("xy","player@example.com","short","short","TextCode");Assert.That(account.ErrorField,Is.EqualTo(AccountField.Username));Assert.That(account.Message,Does.Contain("3"));account.Upgrade("ValidName","player@example.com","short","short","TextCode");Assert.That(account.ErrorField,Is.EqualTo(AccountField.Password));Assert.That(account.Message,Does.Contain("8"));account.Upgrade("ValidName","player@example.com","lowercaseonly","lowercaseonly","TextCode");Assert.That(account.Message,Does.Contain("uppercase"));Assert.That(api.upgrades,Is.Zero);account.Upgrade("ValidName","player@example.com","Strong-Password1","Strong-Password1","TextCode");Assert.That(api.upgrades,Is.EqualTo(1));}
        [Test]public void SymbolsInSharedUsernameAreRejectedBeforeSdkRequest()
        {Send();account.Upgrade("Player_Name","player@example.com","Strong-Password1","Strong-Password1","TextCode");Assert.That(api.upgrades,Is.Zero);Assert.That(account.ErrorField,Is.EqualTo(AccountField.Username));Assert.That(account.Message,Does.Contain("both display names"));}
        [Test]public void SuccessfulUpgradeKeepsIdentityAndLobbyConnection()
        {Send();int connected=((AuthenticationTests.FakeLobby)login.lobby).connects;bool finished=false;account.Upgraded+=()=>finished=true;account.Upgrade("name","player@example.com","password","password","123456");api.upgraded(AccountActionResult.Ok());Assert.That(finished,Is.True);Assert.That(auth.PlayerId,Is.EqualTo("test-player"));Assert.That(((AuthenticationTests.FakeLobby)login.lobby).connects,Is.EqualTo(connected));}
        static AccountSummary Linked(LoginMethod method,bool other=false,bool device=false,string email=null,bool verified=false)=>new AccountSummary
        {PlayerId="test-player",GoogleLinked=method==LoginMethod.Google||other,AppleLinked=method==LoginMethod.Apple||other,DeviceLinked=device,Email=email,EmailVerified=verified};
        [Test]public void UnlinkNeedsAnotherWorkingSignInMethod([Values(LoginMethod.Google,LoginMethod.Apple)]LoginMethod method)
        {
            Assert.That(Linked(method).CheckUnlink(method,method),Is.EqualTo(UnlinkSafety.Blocked));
            Assert.That(Linked(method,device:true).CheckUnlink(method,method),Is.EqualTo(UnlinkSafety.Blocked));
            Assert.That(Linked(method,device:true).CheckUnlink(method,LoginMethod.DeviceId),Is.EqualTo(UnlinkSafety.AllowedThisDeviceOnly));
            Assert.That(Linked(method,email:"player@example.com").CheckUnlink(method,method),Is.EqualTo(UnlinkSafety.Blocked));
            Assert.That(Linked(method,email:"player@example.com",verified:true).CheckUnlink(method,method),Is.EqualTo(UnlinkSafety.Allowed));
            Assert.That(Linked(method,other:true).CheckUnlink(method,method),Is.EqualTo(UnlinkSafety.Allowed));
            Assert.That(new AccountSummary{DeviceLinked=true}.CheckUnlink(method,LoginMethod.DeviceId),Is.EqualTo(UnlinkSafety.Blocked));
        }
        [Test]public void BlockedUnlinkExplainsAndNeverReachesAgs()
        {api.Next=Linked(LoginMethod.Google);account.Refresh();account.Unlink(LoginMethod.Google);Assert.That(api.unlinks,Is.Zero);Assert.That(account.MessageIsError,Is.True);Assert.That(account.Message,Does.Contain("Upgrade"));Assert.That(login.AccountBusy,Is.False);}
        [Test]public void FailedUnlinkKeepsLinkAndCanRetry()
        {api.Next=Linked(LoginMethod.Google,device:true);account.Refresh();account.Unlink(LoginMethod.Google);api.unlinked(AccountActionResult.Fail("retry"));Assert.That(account.Summary.GoogleLinked,Is.True);Assert.That(account.MessageIsError,Is.True);account.Unlink(LoginMethod.Google);Assert.That(api.unlinks,Is.EqualTo(2));}
        [Test]public void UnlinkRunsOnceBlocksLogoutThenRefreshes()
        {
            LoginMethod? removed=null;account.Unlinked+=method=>removed=method;
            api.Next=Linked(LoginMethod.Google,device:true);account.Refresh();account.Unlink(LoginMethod.Google);account.Unlink(LoginMethod.Google);login.Logout();
            Assert.That(api.unlinks,Is.EqualTo(1));Assert.That(auth.logouts,Is.Zero);
            api.Next=null;api.unlinked(AccountActionResult.Ok());
            Assert.That(removed,Is.EqualTo(LoginMethod.Google));Assert.That(account.Summary.GoogleLinked,Is.False);Assert.That(login.AccountBusy,Is.False);Assert.That(auth.PlayerId,Is.EqualTo("test-player"));
        }
        [Test]public void ModalAsksForConfirmationAndBackCancels()
        {
            var prefab=UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/BytePop/Prefabs/Modals/LinkAccountModal.prefab");
            var modal=UnityEngine.Object.Instantiate(prefab,root.transform).GetComponent<LinkAccountModalController>();
            int requests=0,backs=0;modal.Initialize();modal.UnlinkRequested+=_=>requests++;modal.BackRequested+=()=>backs++;
            void Click(ButtonView view)=>typeof(ButtonView).GetMethod("Invoke",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic,null,Type.EmptyTypes,null).Invoke(view,null);
            api.Next=Linked(LoginMethod.Google,device:true);account.Refresh();modal.Display(account);
            Assert.That(modal.google.label.text,Is.EqualTo("Unlink Google"));
            Click(modal.google);Assert.That(requests,Is.Zero);Assert.That(modal.google.label.text,Is.EqualTo("Confirm unlink Google"));Assert.That(modal.status.label.text,Does.Contain("only way"));
            Click(modal.back);Assert.That(backs,Is.Zero);Assert.That(modal.google.label.text,Is.EqualTo("Unlink Google"));
            Click(modal.google);Click(modal.google);Assert.That(requests,Is.EqualTo(1));
            Click(modal.back);Assert.That(backs,Is.EqualTo(1));
        }
        [Test]public void ClosingFormDiscardsCodeRequestContextAndOldCallbackIsIgnored()
        {account.SendCode("player@example.com");var old=api.sent;old(AccountActionResult.Ok());account.Close();account.SendCode("player@example.com");old(AccountActionResult.Fail("obsolete"));Assert.That(account.Busy,Is.True);api.sent(AccountActionResult.Ok());Assert.That(account.MessageIsError,Is.False);}
    }
}

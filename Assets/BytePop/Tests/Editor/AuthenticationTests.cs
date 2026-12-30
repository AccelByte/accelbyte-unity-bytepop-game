using System;
using NUnit.Framework;
using UnityEngine;
using BytePop.AGS;
using BytePop.AGS.Access.Authentication;
using BytePop.AGS.Access.Lobby;
using BytePop.AGS.Access.PlayerProfile;
namespace BytePop.Tests
{
    public sealed class AuthenticationTests
    {
        public class FakeClient:AgsClient
        {public bool configured=true;public override bool Initialize()=>configured;}
        public class FakeAuth:AuthWrapper
        {
            public int logins,logouts,clears;public bool cancelled;public Action queued;public Action<bool> login,logout;
            public override void Initialize(AgsClient client){ClearLocalSession();}
            public override void LoginWithDeviceId(Action queue,Action<AccountActionResult> done)
            {logins++;cancelled=false;queued=queue;login=ok=>{if(cancelled)ok=false;if(ok)PlayerId="test-player";else ClearLocalSession();done(ok?AccountActionResult.Ok():AccountActionResult.Fail(""));};}
            public override void LoginWithEmail(string email,string password,Action queue,Action<AccountActionResult> done)=>LoginWithDeviceId(queue,done);
            public override void Logout(Action<bool> done){logouts++;bool settled=false;logout=ok=>{if(settled)return;settled=true;ClearLocalSession();done(ok);};}
            public override void CancelPending(){cancelled=true;}
            public override void ClearLocalSession(){clears++;PlayerId="";}
        }
        public class FakeLobby:LobbyWrapper
        {
            public int connects,disconnects;
            public override void Initialize(AgsClient client){}
            public override void Connect(){if(State==LobbyState.Connected||State==LobbyState.Connecting)return;connects++;SetState(LobbyState.Connecting);}
            public void Finish(bool ok)=>SetState(ok?LobbyState.Connected:LobbyState.Failed);
            public override void Disconnect(){disconnects++;SetState(LobbyState.Disconnected);}
        }
        public class FakeProfile:ProfileWrapper
        {
            public int loads,clears;
            public override void Initialize(AgsClient client){}
            public override void Load(){if(State==ProfileState.Loading||State==ProfileState.Ready)return;loads++;SetState(ProfileState.Loading);}
            public void Finish(bool ok)=>SetState(ok?ProfileState.Ready:ProfileState.Failed,ok?"Test player":"");
            public override void Clear(){clears++;SetState(ProfileState.NotLoaded,"");}
        }
        GameObject root;LoginController controller;FakeAuth auth;FakeLobby lobby;FakeProfile profile;FakeClient client;
        [SetUp]public void Setup()
        {
            root=new GameObject("Login tests");controller=root.AddComponent<LoginController>();
            client=root.AddComponent<FakeClient>();auth=root.AddComponent<FakeAuth>();lobby=root.AddComponent<FakeLobby>();profile=root.AddComponent<FakeProfile>();
            controller.client=client;controller.auth=auth;controller.lobby=lobby;controller.profile=profile;
        }
        [TearDown]public void TearDown(){UnityEngine.Object.DestroyImmediate(root);}
        [Test]public void StartupDoesNotRequestAuthenticationOrServices(){controller.Initialize();controller.Initialize();Assert.That(auth.logins+lobby.connects+profile.loads,Is.Zero);Assert.That(controller.State,Is.EqualTo(AuthenticationState.SignedOut));Assert.That(auth.clears,Is.EqualTo(1));}
        [Test]public void DuplicateLoginStartsOneRequestAndStartsPostLoginServices(){controller.Login();controller.Login();Assert.That(auth.logins,Is.EqualTo(1));Assert.That(lobby.connects+profile.loads,Is.Zero);auth.login(true);controller.Login();Assert.That(auth.logins,Is.EqualTo(1));Assert.That(controller.State,Is.EqualTo(AuthenticationState.SignedIn));Assert.That(lobby.connects,Is.EqualTo(1));Assert.That(profile.loads,Is.EqualTo(1));}
        [Test]public void LoginFailureDoesNotStartServicesAndCanRetry(){controller.Login();auth.login(false);Assert.That(controller.LoginFailed,Is.True);Assert.That(lobby.connects+profile.loads,Is.Zero);controller.Login();auth.login(true);Assert.That(controller.LoginFailed,Is.False);Assert.That(auth.logins,Is.EqualTo(2));}
        [Test]public void QueuedCancellationBlocksNewRequestsUntilSettlement(){controller.Login();auth.queued();Assert.That(controller.Status,Does.Contain("queue"));controller.CancelPending();controller.Login();Assert.That(auth.cancelled,Is.True);Assert.That(controller.State,Is.EqualTo(AuthenticationState.SigningIn));Assert.That(auth.logins,Is.EqualTo(1));auth.login(true);Assert.That(controller.State,Is.EqualTo(AuthenticationState.SignedOut));Assert.That(lobby.connects+profile.loads,Is.Zero);controller.Login();Assert.That(auth.logins,Is.EqualTo(2));}
        [Test]public void ObsoleteCallbacksCannotChangeNewSession(){controller.Login();var old=auth.login;var queue=auth.queued;old(false);controller.Login();auth.login(true);old(false);queue();Assert.That(controller.State,Is.EqualTo(AuthenticationState.SignedIn));Assert.That(lobby.connects,Is.EqualTo(1));}
        [TestCase(true)][TestCase(false)]public void LogoutBlocksLoginClearsIdentityAndIgnoresOldCompletion(bool success)
        {
            controller.Login();auth.login(true);profile.Finish(true);controller.Logout();controller.Logout();controller.Login();
            Assert.That(controller.State,Is.EqualTo(AuthenticationState.SigningOut));Assert.That(auth.logouts,Is.EqualTo(1));Assert.That(auth.logins,Is.EqualTo(1));
            Assert.That(lobby.State,Is.EqualTo(LobbyState.Disconnected));Assert.That(profile.DisplayName,Is.Empty);
            var old=auth.logout;old(success);Assert.That(auth.PlayerId,Is.Empty);Assert.That(controller.State,Is.EqualTo(AuthenticationState.SignedOut));Assert.That(controller.Status.Length>0,Is.EqualTo(!success));
            controller.Login();auth.login(true);old(false);Assert.That(controller.State,Is.EqualTo(AuthenticationState.SignedIn));
        }
        [Test]public void OptionalFailuresDoNotInvalidateAuthenticationAndCanRetryIndependently()
        {
            controller.Login();auth.login(true);lobby.Finish(false);profile.Finish(true);Assert.That(controller.State,Is.EqualTo(AuthenticationState.SignedIn));
            controller.RetryOnlineServices();Assert.That(auth.logins,Is.EqualTo(1));Assert.That(lobby.connects,Is.EqualTo(2));Assert.That(profile.loads,Is.EqualTo(1));
            lobby.Finish(true);profile.Finish(false);controller.RetryOnlineServices();Assert.That(lobby.connects,Is.EqualTo(2));Assert.That(profile.loads,Is.EqualTo(2));
        }
        [Test]public void EmailFormCanBeUsedAgainAfterLogout()
        {
            var prefab=UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/BytePop/Prefabs/Screens/LoginScreen.prefab");
            var view=UnityEngine.Object.Instantiate(prefab).GetComponent<LoginScreenView>();
            try
            {
                var form=view.emailForm;
                view.Initialize();view.Render(controller);view.ShowEmail();
                controller.LoginWithEmail("player@example.com","test");view.Render(controller);
                Assert.That(form.submit.button.interactable,Is.False);
                // ApplicationFlow leaves the login screen on success and only renders it again for the logout.
                auth.login(true);view.ShowMenu();
                controller.Logout();view.Render(controller);
                auth.logout(true);view.Render(controller);
                view.ShowEmail();
                Assert.That(form.email.input.interactable&&form.password.input.interactable,Is.True);
                Assert.That(form.submit.button.interactable&&form.back.button.interactable,Is.True);
                Assert.That(form.submit.label.text,Is.EqualTo("Log in"));
            }
            finally{UnityEngine.Object.DestroyImmediate(view.gameObject);}
        }
        [Test]public void MissingConfigurationDoesNotIssueRequests(){client.configured=false;controller.Login();Assert.That(auth.logins,Is.Zero);Assert.That(controller.LoginFailed,Is.True);}
    }
}

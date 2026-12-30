using System;
using AccelByte.Core;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.TestTools;
using BytePop.AGS;
using BytePop.AGS.Access.Authentication;

namespace BytePop.Tests
{
    public sealed class AccountDeletionTests
    {
        private sealed class FakeDeletion : AccountDeletionWrapper
        {
            public int Requests, Cancels;
            public string Password, Token;
            public LoginMethod? Platform;
            public Action<AccountActionResult, DateTime?> Submitted;
            public Action<AccountActionResult> Cancelled;
            public Action<DateTime?> Schedule;

            public override void Initialize(AgsClient client) { }
            public override void SubmitWithPassword(string password, Action<AccountActionResult, DateTime?> done)
            { Requests++; Password = password; Submitted = done; }
            public override void SubmitWithPlatform(LoginMethod method, string token, Action<AccountActionResult, DateTime?> done)
            { Requests++; Platform = method; Token = token; Submitted = done; }
            public override void ReadSchedule(Action<DateTime?> done) => Schedule = done;
            public override void Cancel(Action<AccountActionResult> done) { Cancels++; Cancelled = done; }
            /// <summary>Runs the real handling of an AGS answer.</summary>
            public Action SessionEnded;
            protected override void EndSession(Action done) => SessionEnded = done;
            /// <summary>Runs the real logout.</summary>
            public void EndRealSession(Action done) => base.EndSession(done);
            public void Answer(Error error, Action<AccountActionResult, DateTime?> done) => Complete(error, "", AccountField.None, done);
        }

        private static readonly DateTime Date = new DateTime(2027, 1, 13, 12, 0, 0, DateTimeKind.Utc);

        private GameObject root;
        private LoginController login;
        private AccountController account;
        private AccountUpgradeTests.FakeAccounts accounts;
        private AuthenticationTests.FakeAuth auth;
        private AuthenticationTests.FakeLobby lobby;
        private FakeDeletion deletion;
        private string deletedPlayer;
        private DateTime? deletionDate;

        [SetUp]
        public void SetUp()
        {
            deletedPlayer = null;
            deletionDate = default;
            root = new GameObject("Account deletion tests");
            login = root.AddComponent<LoginController>();
            login.client = root.AddComponent<AuthenticationTests.FakeClient>();
            login.auth = auth = root.AddComponent<AuthenticationTests.FakeAuth>();
            login.lobby = lobby = root.AddComponent<AuthenticationTests.FakeLobby>();
            login.profile = root.AddComponent<AuthenticationTests.FakeProfile>();
            login.deletion = deletion = root.AddComponent<FakeDeletion>();
            accounts = root.AddComponent<AccountUpgradeTests.FakeAccounts>();
            account = root.AddComponent<AccountController>();
            account.accounts = accounts;
            account.Configure(login);
            account.Deleted += (id, date) => { deletedPlayer = id; deletionDate = date; };
        }

        [TearDown]
        public void TearDown()
        {
            ProviderAuth.Unregister(LoginMethod.Apple);
            ProviderAuth.Unregister(LoginMethod.Google);
            UnityEngine.Object.DestroyImmediate(root);
        }

        private void SignIn(string email = null, LoginMethod? linked = null)
        {
            login.Login();
            auth.login(true);
            deletion.Schedule(null);
            accounts.Next = new AccountSummary { PlayerId = "test-player", Email = email, AppleLinked = linked == LoginMethod.Apple, GoogleLinked = linked == LoginMethod.Google };
            account.Refresh();
        }

        [Test]
        public void DeviceGuestDeletesWithoutAPasswordAndEndsTheSessionLocally()
        {
            SignIn();
            account.Delete("");
            account.Delete("");
            Assert.That((deletion.Requests, deletion.Platform), Is.EqualTo((1, (LoginMethod?)LoginMethod.DeviceId)));
            deletion.Submitted(AccountActionResult.Ok(), Date);
            Assert.That(deletedPlayer, Is.EqualTo("test-player"));
            Assert.That(login.State, Is.EqualTo(AuthenticationState.SignedOut));
            Assert.That(deletionDate, Is.EqualTo(Date));
            Assert.That(login.Status, Is.Empty, "The date is shown as a toast, not on the login screen.");
            Assert.That(login.LoginFailed || login.AccountBusy || account.Busy, Is.False);
            Assert.That(auth.logouts, Is.Zero);
            Assert.That(auth.PlayerId, Is.Empty);
        }

        [Test]
        public void FullAccountNeedsItsPassword()
        {
            SignIn("player@example.com");
            account.Delete("");
            Assert.That(deletion.Requests, Is.Zero);
            Assert.That(account.ErrorField, Is.EqualTo(AccountField.Password));
            account.Delete("secret");
            Assert.That((deletion.Password, deletion.Platform), Is.EqualTo(("secret", (LoginMethod?)null)));
        }

        [TestCase(LoginMethod.Apple)]
        [TestCase(LoginMethod.Google)]
        public void ProviderGuestConfirmsWithAFreshToken(LoginMethod method)
        {
            Action<ProviderCredential> answer = null;
            ProviderAuth.Register(method, done => answer = done);
            SignIn(linked: method);
            typeof(LoginController).GetProperty(nameof(LoginController.Method)).SetValue(login, method);

            account.Delete("");
            answer(new ProviderCredential(AccountActionResult.Cancel()));
            login.Provider(method).DeliverCompletions();
            Assert.That(deletion.Requests, Is.Zero);
            Assert.That((login.State, account.Busy), Is.EqualTo((AuthenticationState.SignedIn, false)));

            account.Delete("");
            answer(new ProviderCredential(AccountActionResult.Ok(), "fresh-token"));
            login.Provider(method).DeliverCompletions();
            Assert.That((deletion.Platform, deletion.Token), Is.EqualTo(((LoginMethod?)method, "fresh-token")));
        }

        [Test]
        public void GuestCannotConfirmWithAnUnlinkedProvider()
        {
            int requests = 0;
            ProviderAuth.Register(LoginMethod.Apple, done => requests++);
            SignIn();
            typeof(LoginController).GetProperty(nameof(LoginController.Method)).SetValue(login, LoginMethod.Apple);

            account.Delete("");
            Assert.That((requests, deletion.Requests), Is.EqualTo((0, 0)));
            Assert.That((login.State, account.Busy, login.AccountBusy), Is.EqualTo((AuthenticationState.SignedIn, false, false)));
            Assert.That(account.MessageIsError, Is.True);
            Assert.That(account.Message, Does.Contain("no longer linked to Apple"));
        }

        [Test]
        public void NewRequestUsesTheWaitingPeriodAndAnEarlierOneUsesItsOwnDate()
        {
            AccountActionResult result = default;
            DateTime? date = null;
            void Done(AccountActionResult value, DateTime? when) { result = value; date = when; }

            deletion.Answer(null, Done);
            Assert.That(result.Success, Is.True);
            Assert.That(date.Value, Is.EqualTo(DateTime.UtcNow.AddDays(28)).Within(TimeSpan.FromMinutes(1)));
            Assert.That((deletion.Schedule, deletion.SessionEnded), Is.EqualTo(((Action<DateTime?>)null, (Action)null)),
                "AGS has ended the session, so nothing is read and no logout is sent.");

            var alreadyRequested = new Error((ErrorCode)13270);
            result = default;
            deletion.Answer(alreadyRequested, Done);
            Assert.That(deletion.SessionEnded, Is.Null, "The date is read before the logout.");
            deletion.Schedule(Date);
            Assert.That(result.Success, Is.False, "The logout must finish before the player can sign in again.");
            deletion.SessionEnded();
            Assert.That((result.Success, date), Is.EqualTo((true, (DateTime?)Date)));

            deletion.Answer(alreadyRequested, Done);
            deletion.Schedule(null);
            deletion.SessionEnded();
            Assert.That((result.Success, date), Is.EqualTo((true, (DateTime?)null)), "An unknown date is never guessed.");
        }

        [Test]
        public void RejectedRequestKeepsThePlayerSignedIn()
        {
            SignIn();
            account.Delete("");
            deletion.Submitted(AccountActionResult.Fail("retry"), null);
            Assert.That(deletedPlayer, Is.Null);
            Assert.That(login.State, Is.EqualTo(AuthenticationState.SignedIn));
            Assert.That((account.Message, account.MessageIsError, login.AccountBusy), Is.EqualTo(("retry", true, false)));
            account.Delete("");
            Assert.That(deletion.Requests, Is.EqualTo(2));
        }

        [Test]
        public void ScheduledDeletionAsksBeforeAnythingLoads()
        {
            login.Login();
            auth.login(true);
            Assert.That(login.State, Is.EqualTo(AuthenticationState.SigningIn));
            deletion.Schedule(Date);
            Assert.That((login.State, login.DeletionDate), Is.EqualTo((AuthenticationState.DeletionScheduled, Date)));
            Assert.That(lobby.connects, Is.Zero);

            login.KeepAccount();
            login.KeepAccount();
            login.Logout();
            Assert.That((deletion.Cancels, auth.logouts), Is.EqualTo((1, 0)));
            deletion.Cancelled(AccountActionResult.Fail("offline"));
            Assert.That((login.State, login.Status), Is.EqualTo((AuthenticationState.DeletionScheduled, "offline")));
            login.KeepAccount();
            deletion.Cancelled(AccountActionResult.Ok());
            Assert.That(login.State, Is.EqualTo(AuthenticationState.SignedIn));
            Assert.That(lobby.connects, Is.EqualTo(1));
        }

        [Test]
        public void LoggingOutLeavesTheDeletionScheduled()
        {
            login.Login();
            auth.login(true);
            deletion.Schedule(Date);
            login.Logout();
            auth.logout(true);
            Assert.That(login.State, Is.EqualTo(AuthenticationState.SignedOut));
            Assert.That(deletion.Cancels, Is.Zero);
        }

        [Test]
        public void CancellingDuringTheCheckSignsOutAndClearsTheSession()
        {
            login.Login();
            auth.login(true);
            login.CancelPending();
            deletion.Schedule(null);
            Assert.That(login.State, Is.EqualTo(AuthenticationState.SignedOut));
            Assert.That(auth.PlayerId, Is.Empty);
        }

        [Test]
        public void DeletionWithoutItsComponentExplainsInsteadOfLockingTheAccount()
        {
            SignIn();
            login.deletion = null;
            account.Delete("");
            Assert.That((account.Message, account.MessageIsError), Is.EqualTo(("Account deletion is not available.", true)));
            Assert.That(account.Busy || login.AccountBusy, Is.False);
        }

        [Test]
        public void UnexpectedErrorsAreLoggedAndReported()
        {
            // Without a client, every call fails before it reaches AGS.
            var broken = root.AddComponent<AccountDeletionWrapper>();
            for (int i = 0; i < 5; i++)
                LogAssert.Expect(LogType.Exception, new Regex("NullReferenceException"));
            var results = new List<bool>();
            broken.SubmitWithPassword("secret", (result, _) => results.Add(result.Success));
            broken.SubmitWithPlatform(LoginMethod.Apple, "token", (result, _) => results.Add(result.Success));
            broken.Cancel(result => results.Add(result.Success));
            broken.ReadSchedule(date => results.Add(date.HasValue));
            Assert.That(results, Is.EqualTo(new[] { false, false, false, false }));

            bool ended = false;
            root.AddComponent<FakeDeletion>().EndRealSession(() => ended = true);
            Assert.That(ended, Is.True, "A failed logout must not keep the player waiting.");
        }

        [Test]
        public void DeletionClearsOnlyThatPlayersDataAndKeepsAnotherPlayersOldSave()
        {
            string directory = Path.Combine(Application.temporaryCachePath, Guid.NewGuid().ToString("N"));
            string path = Path.Combine(directory, "test.json");
            string deleted = Guid.NewGuid().ToString("N"), other = Guid.NewGuid().ToString("N");
            string[] prefixes = { "BytePop.Settings.", "BytePop.PendingShopOrder." };
            try
            {
                var shared = new LocalSave(path);
                var session = root.AddComponent<GameSession>();
                session.Initialize(shared, 42);
                session.RestorePlayer(deleted, true, new CloudProgress { Level = 5 });
                session.Game.State.legacyOwner = other;
                shared.Write(session.Game.State);
                foreach (var prefix in prefixes)
                {
                    PlayerPrefs.SetString(prefix + deleted, "value");
                    PlayerPrefs.SetString(prefix + other, "value");
                }

                ApplicationFlow.ForgetPlayer(session, deleted);
                Assert.That(shared.Load().legacyOwner, Is.EqualTo(other));
                foreach (var prefix in prefixes)
                    Assert.That((PlayerPrefs.HasKey(prefix + deleted), PlayerPrefs.HasKey(prefix + other)), Is.EqualTo((false, true)), prefix);
            }
            finally
            {
                foreach (var prefix in prefixes)
                {
                    PlayerPrefs.DeleteKey(prefix + deleted);
                    PlayerPrefs.DeleteKey(prefix + other);
                }
                if (Directory.Exists(directory)) Directory.Delete(directory, true);
            }
        }

        [Test]
        public void ForgettingAPlayerDeletesOnlyTheirSavesAndNeverWritesThemAgain()
        {
            string directory = Path.Combine(Application.temporaryCachePath, Guid.NewGuid().ToString("N"));
            string path = Path.Combine(directory, "test.json");
            try
            {
                var shared = new LocalSave(path);
                var session = root.AddComponent<GameSession>();
                session.Initialize(shared, 42);
                session.RestorePlayer("other", true, new CloudProgress { Level = 3 });
                session.RestorePlayer("deleted", true, new CloudProgress { Level = 5 });
                session.Save();
                session.Game.State.legacyOwner = "deleted";
                shared.Write(session.Game.State);
                Assert.That(Directory.GetFiles(directory, "test.json.deleted*"), Is.Not.Empty);

                session.ForgetPlayer("deleted");
                Assert.That(session.Save(), Is.True);
                Assert.That(Directory.GetFiles(directory, "test.json.deleted*"), Is.Empty);
                Assert.That(File.Exists(path), Is.False);
                Assert.That(new LocalSave(path + ".other").Load().level, Is.EqualTo(3));
                session.RestorePlayer("deleted", true, null);
                Assert.That(session.Game.State.level, Is.EqualTo(1));
            }
            finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
        }

        [Test]
        public void WindowShowsThePasswordOnlyToFullAccountsAndOffersToKeepAScheduledOne()
        {
            var app = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/BytePop/Prefabs/App/AppRoot.prefab"), root.transform).GetComponent<ApplicationFlow>();
            Assert.That(app.loginController.deletion, Is.Not.Null);
            var modal = app.modals.deleteAccount;
            modal.Initialize();
            SignIn();
            modal.Display(account);
            Assert.That((modal.form.activeSelf, modal.delete.gameObject.activeSelf, modal.keep.gameObject.activeSelf),
                Is.EqualTo((false, true, false)));
            accounts.Next = new AccountSummary { PlayerId = "test-player", Email = "player@example.com", AppleLinked = true };
            account.Refresh();
            modal.Render(account);
            Assert.That(modal.form.activeSelf, Is.True);
            Assert.That(modal.status.label.text, Does.Contain("28 days").And.Contain("Sign in with Apple"));

            modal.DisplayScheduled(login);
            Assert.That((modal.form.activeSelf, modal.delete.gameObject.activeSelf, modal.keep.gameObject.activeSelf),
                Is.EqualTo((false, false, true)));
            Assert.That(modal.back.label.text, Is.EqualTo("Log out"));
        }

        [Test]
        public void ManageAccountOffersEveryAction()
        {
            var app = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/BytePop/Prefabs/App/AppRoot.prefab"), root.transform).GetComponent<ApplicationFlow>();
            var modal = app.modals.manageAccount;
            modal.Initialize();
            modal.Display("7483f5440aed43b0a66fbd264dad0c61", true, true);
            Assert.That(new[] { modal.link.label.text, modal.changePassword.label.text, modal.twoStep.label.text,
                    modal.terms.label.text, modal.privacy.label.text, modal.delete.label.text },
                Is.EqualTo(new[] { "Link Account", "Change Password", "Two-Step Verification", "Terms of Use", "Privacy Policy", "Delete Account" }));
            Assert.That((modal.changePassword.gameObject.activeSelf, modal.twoStep.gameObject.activeSelf), Is.EqualTo((true, true)));
            Assert.That((modal.playerIdRow.activeSelf, modal.playerId.text, modal.copy.label.text),
                Is.EqualTo((true, "7483f5440aed43b0a66fbd264dad0c61", "Copy")));
            Assert.That(modal.playerIdRow.transform.parent, Is.SameAs(modal.frame.content));
            // Best fit on a one-line height keeps the whole ID on one line.
            Assert.That((modal.playerId.resizeTextForBestFit, modal.playerId.GetComponent<LayoutElement>().preferredHeight), Is.EqualTo((true, 18f)));
            modal.Display("", false, true);
            Assert.That(modal.playerIdRow.activeSelf, Is.False);
            // Guests, Google and Apple accounts have no password to change or protect.
            Assert.That((modal.changePassword.gameObject.activeSelf, modal.twoStep.gameObject.activeSelf), Is.EqualTo((false, false)));
            // Public Cloud has no player two-step verification, so only Change Password shows.
            modal.Display("id", true, false);
            Assert.That((modal.changePassword.gameObject.activeSelf, modal.twoStep.gameObject.activeSelf), Is.EqualTo((true, false)));
            Assert.That(BytePopDeployment.Current.playerTwoStepEnabled, Is.False);
            var deployment = BytePopDeployment.Current;
            Assert.That((deployment.termsTag, deployment.privacyPolicyTag), Is.EqualTo(("terms", "privacy")));
            foreach (var window in new ModalControllerBase[] { modal, app.modals.deleteAccount, app.modals.passwordReset, app.modals.twoStep })
                Assert.That(app.GetComponentInChildren<PortraitLayout>(true).popups, Does.Contain((RectTransform)window.transform));
        }

        [TestCase(null, false)]
        [TestCase("", false)]
        [TestCase("http://example.com/privacy", false)]
        [TestCase("javascript:alert(1)", false)]
        [TestCase("https://example.com/privacy", true)]
        public void PrivacyPolicyMustBeASecureWebPage(string url, bool shown) =>
            Assert.That(new BytePopDeployment { privacyPolicyUrl = url }.PrivacyPolicy != null, Is.EqualTo(shown));
    }
}

using System;
using System.Linq;
using AccelByte.Models;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using BytePop.AGS;
using BytePop.AGS.Access.Authentication;
using BytePop.AGS.Access.Legal;

namespace BytePop.Tests
{
    public sealed class LegalTests
    {
        private sealed class FakeLegal : LegalWrapper
        {
            public bool Compliant = true;
            public int Reads;
            public LegalDocument[] Sent;
            public Action<LegalDocument[]> Read;
            public Action<AccountActionResult> Answer;

            public override void Initialize(AgsClient client) { }
            public override bool Complies => Compliant;
            public override void ReadPending(Action<LegalDocument[]> done) { Reads++; Read = done; }
            public override void Accept(LegalDocument[] documents, Action<AccountActionResult> done) { Sent = documents; Answer = done; }
        }

        private sealed class FakeDeletion : AccountDeletionWrapper
        {
            public Action<DateTime?> Schedule;
            public override void Initialize(AgsClient client) { }
            public override void ReadSchedule(Action<DateTime?> done) => Schedule = done;
        }

        private static readonly LegalDocument[] Documents =
        {
            new LegalDocument { Name = "Terms of Use", Url = "https://example.com/terms" },
            new LegalDocument { Name = "Privacy Policy", Url = "https://example.com/privacy" }
        };

        private GameObject root;
        private LoginController login;
        private AuthenticationTests.FakeAuth auth;
        private AuthenticationTests.FakeLobby lobby;
        private FakeLegal legal;
        private FakeDeletion deletion;

        [SetUp]
        public void SetUp()
        {
            root = new GameObject("Legal tests");
            login = root.AddComponent<LoginController>();
            login.client = root.AddComponent<AuthenticationTests.FakeClient>();
            login.auth = auth = root.AddComponent<AuthenticationTests.FakeAuth>();
            login.lobby = lobby = root.AddComponent<AuthenticationTests.FakeLobby>();
            login.profile = root.AddComponent<AuthenticationTests.FakeProfile>();
            login.legal = legal = root.AddComponent<FakeLegal>();
            login.deletion = deletion = root.AddComponent<FakeDeletion>();
        }

        [TearDown]
        public void TearDown() => UnityEngine.Object.DestroyImmediate(root);

        private void SignIn(LegalDocument[] documents)
        {
            login.Login();
            auth.login(true);
            legal.Read(documents);
        }

        [Test]
        public void PlayersWhoAcceptedGoStraightOn()
        {
            SignIn(Array.Empty<LegalDocument>());
            Assert.That(legal.Sent, Is.Null);
            deletion.Schedule(null);
            Assert.That(login.State, Is.EqualTo(AuthenticationState.SignedIn));
        }

        [Test]
        public void DocumentsAreAskedEvenWhenTheTokenSaysThePlayerComplies([Values] bool compliant)
        {
            legal.Compliant = compliant;
            SignIn(Documents);
            Assert.That(login.State, Is.EqualTo(AuthenticationState.LegalRequired));
        }

        [Test]
        public void AcceptingComesBeforeTheDeletionCheckAndOnlineServices()
        {
            SignIn(Documents);
            Assert.That(login.State, Is.EqualTo(AuthenticationState.LegalRequired));
            Assert.That(login.LegalDocuments, Is.SameAs(Documents));
            Assert.That((deletion.Schedule, lobby.connects), Is.EqualTo(((Action<DateTime?>)null, 0)));

            login.AcceptLegal();
            Assert.That(legal.Sent, Is.SameAs(Documents));
            Assert.That(login.AccountBusy, Is.True);
            legal.Answer(AccountActionResult.Ok());
            Assert.That(login.State, Is.EqualTo(AuthenticationState.SigningIn));
            deletion.Schedule(null);
            Assert.That((login.State, login.AccountBusy, lobby.connects), Is.EqualTo((AuthenticationState.SignedIn, false, 1)));
        }

        [Test]
        public void AScheduledDeletionIsStillOfferedAfterAccepting()
        {
            SignIn(Documents);
            login.AcceptLegal();
            legal.Answer(AccountActionResult.Ok());
            deletion.Schedule(DateTime.UtcNow.AddDays(3));
            Assert.That(login.State, Is.EqualTo(AuthenticationState.DeletionScheduled));
        }

        [Test]
        public void DocumentsThatCannotBeReadKeepThePlayerOutUntilRetryWorks()
        {
            SignIn(null);
            Assert.That((login.State, login.LoginFailed), Is.EqualTo((AuthenticationState.LegalRequired, true)));
            login.AcceptLegal();
            Assert.That(legal.Sent, Is.Null, "There is nothing to accept yet.");

            login.RetryLegal();
            login.RetryLegal();
            Assert.That((legal.Reads, login.AccountBusy), Is.EqualTo((2, true)));
            legal.Read(Documents);
            Assert.That((login.LegalDocuments.Length, login.LoginFailed, login.AccountBusy), Is.EqualTo((2, false, false)));
        }

        [Test]
        public void AfterAFailedAcceptanceRetryOnlyRenewsTheTokenWhenAgsHasIt()
        {
            legal.Compliant = false;
            SignIn(Documents);
            login.AcceptLegal();
            legal.Answer(AccountActionResult.Fail("Not saved."));
            Assert.That((login.State, login.LoginFailed, login.Status),
                Is.EqualTo((AuthenticationState.LegalRequired, true, "Not saved.")));

            login.RetryLegal();
            legal.Read(Array.Empty<LegalDocument>());
            Assert.That(legal.Sent, Is.Empty);
            legal.Answer(AccountActionResult.Ok());
            deletion.Schedule(null);
            Assert.That(login.State, Is.EqualTo(AuthenticationState.SignedIn));
        }

        [Test]
        public void LoggingOutInsteadOfAcceptingIgnoresOldAnswers()
        {
            SignIn(Documents);
            var oldRead = legal.Read;
            login.Logout();
            auth.logout(true);
            Assert.That((login.State, auth.PlayerId), Is.EqualTo((AuthenticationState.SignedOut, "")));
            oldRead(Documents);
            Assert.That(login.State, Is.EqualTo(AuthenticationState.SignedOut));
            Assert.That(legal.Sent, Is.Null);
        }

        [Test]
        public void CancellingWhileTheDocumentsLoadSignsOut()
        {
            login.Login();
            auth.login(true);
            login.CancelPending();
            legal.Read(Documents);
            Assert.That((login.State, login.LoginFailed, auth.PlayerId), Is.EqualTo((AuthenticationState.SignedOut, false, "")));
        }

        private static RetrieveUserEligibilitiesResponse Policy(string name, bool mandatory, bool accepted,
            params LocalizedPolicyVersionObject[] texts) => new RetrieveUserEligibilitiesResponse
        {
            policyName = name, policyId = name + "-policy", isMandatory = mandatory, isAccepted = accepted,
            policyVersions = new[]
            {
                new PolicyVersionWithLocalizedVersionObject { id = name + "-old" },
                new PolicyVersionWithLocalizedVersionObject { id = name + "-live", isInEffect = true, localizedPolicyVersions = texts }
            }
        };

        private static LocalizedPolicyVersionObject Text(string locale, string url, bool isDefault = false) =>
            new LocalizedPolicyVersionObject { id = locale, localeCode = locale, attachmentLocation = url, isDefaultSelection = isDefault };

        [TestCase("de", "de")]
        [TestCase("en", "en-US")]
        [TestCase("ja", "en-US")]
        public void OnlyRequiredUnacceptedDocumentsAreAskedInThePlayersLanguage(string language, string expected)
        {
            var texts = new[] { Text("de", "https://example.com/de"), Text("en-US", "https://example.com/en", true) };
            var pending = LegalWrapper.Pending(new[]
            {
                Policy("Terms", true, false, texts), Policy("Accepted", true, true, texts), Policy("Optional", false, false, texts)
            }, language);
            Assert.That(pending.Select(d => (d.Name, d.PolicyId, d.VersionId, d.TextId)),
                Is.EqualTo(new[] { ("Terms", "Terms-policy", "Terms-live", expected) }));
        }

        private static PublicPolicy Public(params LocalizedPolicyVersionObject[] texts) => new PublicPolicy
        {
            policyVersions = new[]
            {
                new PolicyVersionWithLocalizedVersionObject { localizedPolicyVersions = new[] { Text("en", "https://example.com/old") } },
                new PolicyVersionWithLocalizedVersionObject { isInEffect = true, localizedPolicyVersions = texts }
            }
        };

        [TestCase("de", "https://example.com/de")]
        [TestCase("en", "https://example.com/en")]
        [TestCase("ja", "https://example.com/en")]
        public void ManageAccountOpensTheLiveDocumentInThePlayersLanguage(string language, string expected)
        {
            var policy = Public(Text("de", "https://example.com/de"), Text("en-US", "https://example.com/en", true));
            Assert.That(LegalWrapper.DocumentUrl(new[] { policy }, language), Is.EqualTo(expected));
        }

        [Test]
        public void ManageAccountSkipsADocumentWithoutASafeFile()
        {
            var policies = new[]
            {
                Public(Text("en", "http://example.com/plain")), Public(Text("en", null)), Public(),
                Public(Text("en", "https://example.com/terms"))
            };
            Assert.That(LegalWrapper.DocumentUrl(policies, "en"), Is.EqualTo("https://example.com/terms"));
        }

        [Test]
        public void ManageAccountHasNoDocumentWhenAgsListsNone()
        {
            Assert.That(LegalWrapper.DocumentUrl(null, "en"), Is.Null);
            Assert.That(LegalWrapper.DocumentUrl(Array.Empty<PublicPolicy>(), "en"), Is.Null);
            Assert.That(LegalWrapper.DocumentUrl(new[] { new PublicPolicy() }, "en"), Is.Null);
        }

        [TestCase("https://cdn.example.com/", "legal/terms", "https://cdn.example.com/legal/terms")]
        [TestCase("https://cdn.example.com/", "https://other.example.com/terms", "https://other.example.com/terms")]
        [TestCase("https://cdn.example.com/", "", null)]
        [TestCase("https://cdn.example.com/", null, null)]
        [TestCase("https://cdn.example.com/", "javascript:alert(1)", null)]
        [TestCase("http://cdn.example.com/", "legal/terms", null)]
        public void APathIsJoinedToTheHostFromAgs(string host, string path, string expected)
        {
            var policy = Policy("Terms", true, false, Text("en", path));
            policy.baseUrls = new[] { host };
            Assert.That(LegalWrapper.Pending(new[] { policy }, "en")?[0].Url, Is.EqualTo(expected));
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("legal/terms")]
        [TestCase("http://example.com/terms")]
        [TestCase("https://example.com/")]
        [TestCase("javascript:alert(1)")]
        public void ADocumentThatCannotBeOpenedSafelyIsNeverOffered(string url)
        {
            var pending = LegalWrapper.Pending(new[]
            {
                Policy("Privacy", true, false, Text("en", "https://example.com/privacy")), Policy("Terms", true, false, Text("en", url))
            }, "en");
            Assert.That(pending[1].Url, Is.Null);

            SignIn(pending);
            Assert.That((login.State, login.LoginFailed, login.LegalDocuments.Length), Is.EqualTo((AuthenticationState.LegalRequired, true, 0)));
            Assert.That(login.Status, Does.Not.Contain("connection"), "Retrying the connection can't fix a missing page.");
            login.AcceptLegal();
            Assert.That(legal.Sent, Is.Null);
        }

        [Test]
        public void APolicyWithoutALiveVersionStillKeepsThePlayerOut()
        {
            var policy = Policy("Terms", true, false);
            policy.policyVersions = null;
            SignIn(LegalWrapper.Pending(new[] { policy }, "en"));
            Assert.That((login.State, login.LoginFailed), Is.EqualTo((AuthenticationState.LegalRequired, true)));
        }

        [Test]
        public void WindowListsEveryDocumentAndOffersRetryWithoutThem()
        {
            var app = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/BytePop/Prefabs/App/AppRoot.prefab"), root.transform).GetComponent<ApplicationFlow>();
            Assert.That(app.loginController.legal, Is.Not.Null);
            var modal = app.modals.legal;
            Assert.That(app.GetComponentInChildren<PortraitLayout>(true).popups, Does.Contain((RectTransform)modal.transform));
            modal.Initialize();
            string[] Names() => modal.documentTemplate.transform.parent.GetComponentsInChildren<ButtonView>().Select(b => b.label.text).ToArray();

            SignIn(Documents);
            modal.Display(login);
            modal.Display(login);
            Assert.That(Names(), Is.EqualTo(Documents.Select(d => d.Name)));
            Assert.That((modal.agree.gameObject.activeSelf, modal.retry.gameObject.activeSelf), Is.EqualTo((true, false)));
            Assert.That((modal.agree.label.text, modal.logout.label.text), Is.EqualTo(("I agree", "Log out")));

            login.AcceptLegal();
            modal.Display(login);
            Assert.That(modal.agree.button.interactable || modal.logout.button.interactable, Is.False);
            Assert.That(modal.status.label.text, Is.Empty);
            legal.Answer(AccountActionResult.Fail("Not saved."));
            modal.Display(login);
            Assert.That(Names(), Is.Empty);
            Assert.That((modal.agree.gameObject.activeSelf, modal.retry.gameObject.activeSelf), Is.EqualTo((false, true)));
            Assert.That(modal.status.label.text, Is.EqualTo("Not saved."));
        }
    }
}

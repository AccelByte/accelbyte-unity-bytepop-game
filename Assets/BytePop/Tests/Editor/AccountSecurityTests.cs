using System;
using NUnit.Framework;
using BytePop.AGS;
using BytePop.AGS.Access.Authentication;
using UnityEditor;
using UnityEngine;

namespace BytePop.Tests
{
    /// <summary>Forgot and change password, and the two-step code at login and in Manage Account.</summary>
    public sealed class AccountSecurityTests
    {
        /// <summary>An email login that AGS pauses for a two-step code.</summary>
        public class ChallengeAuth : AuthenticationTests.FakeAuth
        {
            public bool needsCode = true, backupOnly;
            public int verifies;
            public bool verifiedBackup;
            public string verifiedCode;
            public Action<AccountActionResult> verified;

            public override void LoginWithEmail(string email, string password, Action queue, Action<AccountActionResult> done)
            {
                base.LoginWithEmail(email, password, queue, done);
                if (!needsCode) return;
                Challenge = new LoginChallenge { Token = "mfa-token", Authenticator = !backupOnly, BackupCode = true };
                ClearLocalSession();
                done(AccountActionResult.Fail("Enter the code from your authenticator app."));
            }

            public override void Verify(bool backupCode, string code, Action<AccountActionResult> done)
            {
                verifies++;
                verifiedBackup = backupCode;
                verifiedCode = code;
                verified = result =>
                {
                    if (result.Success) { Challenge = null; PlayerId = "test-player"; }
                    done(result);
                };
            }

            public void Expire() => Challenge = null;
        }

        public class FakeSecurity : SecurityWrapper
        {
            public UpgradeRequirements rules;
            public int sends, resets, reads, keys, enables, disables, codeReads, codeCreates, codeDisables;
            public string sentEmail, resetEmail, resetCode, resetPassword, enabledCode;
            public Action<AccountActionResult> sent, reset, enabled, disabled;
            public TwoStepStatus status = new TwoStepStatus();
            public string[] backupCodes = { "11112222", "33334444" };

            public override void Initialize(AgsClient client) { }
            public override void ReadRules(Action<UpgradeRequirements> done) { reads++; done(rules); }
            public override void SendResetCode(string email, Action<AccountActionResult> done) { sends++; sentEmail = email; sent = done; }
            public override void ResetPassword(string email, string code, string password, Action<AccountActionResult> done)
            { resets++; resetEmail = email; resetCode = code; resetPassword = password; reset = done; }
            public override void ReadTwoStep(Action<AccountActionResult, TwoStepStatus> done) { reads++; done(AccountActionResult.Ok(), status); }
            public override void CreateAuthenticatorKey(Action<AccountActionResult, AuthenticatorSetup> done)
            { keys++; done(AccountActionResult.Ok(), new AuthenticatorSetup { Key = "KEY" }); }
            public override void EnableAuthenticator(string code, Action<AccountActionResult> done) { enables++; enabledCode = code; enabled = done; }
            public override void DisableAuthenticator(Action<AccountActionResult> done) { disables++; disabled = done; }
            public override void EnableBackupCodes(Action<AccountActionResult, string[]> done) { codeCreates++; status.BackupCodes = true; done(AccountActionResult.Ok(), backupCodes); }
            public override void ReadBackupCodes(Action<AccountActionResult, string[]> done) { codeReads++; done(AccountActionResult.Ok(), backupCodes); }
            public AccountActionResult codeDisableResult = AccountActionResult.Ok();
            public override void DisableBackupCodes(Action<AccountActionResult> done)
            { codeDisables++; if (codeDisableResult.Success) status.BackupCodes = false; done(codeDisableResult); }
        }

        GameObject root;
        LoginController login;
        ChallengeAuth auth;
        AuthenticationTests.FakeLobby lobby;
        FakeSecurity security;

        [SetUp]
        public void Setup()
        {
            root = new GameObject("Account security tests");
            login = root.AddComponent<LoginController>();
            login.client = root.AddComponent<AuthenticationTests.FakeClient>();
            auth = root.AddComponent<ChallengeAuth>();
            login.auth = auth;
            lobby = root.AddComponent<AuthenticationTests.FakeLobby>();
            login.lobby = lobby;
            login.profile = root.AddComponent<AuthenticationTests.FakeProfile>();
            security = root.AddComponent<FakeSecurity>();
        }

        [TearDown]
        public void Teardown() => UnityEngine.Object.DestroyImmediate(root);

        // Edit-mode objects don't get Awake, so the Button listener is missing. This is what it calls.
        static void Click(ButtonView button) => typeof(ButtonView).GetMethod("Invoke",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(button, null);

        void AskForCode() => login.LoginWithEmail("player@example.com", "password");

        [Test]
        public void TwoStepAccountAsksForCodeInsteadOfFailing()
        {
            AskForCode();
            Assert.That(login.State, Is.EqualTo(AuthenticationState.VerificationRequired));
            Assert.That((login.LoginFailed, login.CanUseAuthenticator, login.CanUseBackupCode), Is.EqualTo((false, true, true)));
            Assert.That(login.Status, Does.Contain("authenticator"));
            Assert.That(lobby.connects, Is.Zero);
        }

        [Test]
        public void WrongCodeCanBeEnteredAgain()
        {
            AskForCode();
            login.SubmitCode(" 123456 ", false);
            Assert.That((login.State, auth.verifiedCode, auth.verifiedBackup), Is.EqualTo((AuthenticationState.SigningIn, "123456", false)));
            auth.verified(AccountActionResult.Fail("That code didn't work. Check it and try again."));
            Assert.That((login.State, login.LoginFailed), Is.EqualTo((AuthenticationState.VerificationRequired, true)));
            Assert.That(login.Status, Does.Contain("didn't work"));
            login.SubmitCode("11112222", true);
            Assert.That((auth.verifies, auth.verifiedBackup), Is.EqualTo((2, true)));
        }

        [Test]
        public void RightCodeFinishesTheLogin()
        {
            AskForCode();
            login.SubmitCode("123456", false);
            auth.verified(AccountActionResult.Ok());
            Assert.That(login.State, Is.EqualTo(AuthenticationState.SignedIn));
            Assert.That((login.PlayerId, lobby.connects), Is.EqualTo(("test-player", 1)));
            Assert.That(auth.Challenge, Is.Null);
        }

        [Test]
        public void EmptyCodeIsNotSent()
        {
            AskForCode();
            login.SubmitCode("  ", false);
            Assert.That((auth.verifies, login.State, login.LoginFailed), Is.EqualTo((0, AuthenticationState.VerificationRequired, true)));
        }

        [Test]
        public void CancelReturnsToSignedOutAndForgetsTheChallenge()
        {
            AskForCode();
            login.CancelVerification();
            Assert.That((login.State, login.LoginFailed, login.Status), Is.EqualTo((AuthenticationState.SignedOut, false, "")));
            Assert.That(auth.Challenge, Is.Null);
            auth.needsCode = false;
            login.LoginWithEmail("player@example.com", "password");
            Assert.That(login.State, Is.EqualTo(AuthenticationState.SigningIn));
        }

        [Test]
        public void ExpiredChallengeSignsOutWithAMessage()
        {
            AskForCode();
            login.SubmitCode("123456", false);
            auth.Expire();
            auth.verified(AccountActionResult.Fail("This sign-in has expired. Log in again."));
            Assert.That((login.State, login.LoginFailed), Is.EqualTo((AuthenticationState.SignedOut, true)));
            Assert.That(login.Status, Does.Contain("expired"));
        }

        [Test]
        public void WrongResetCodePointsAtTheCode()
        {
            // What AGS answered for a wrong code in the live test.
            var result = BytePop.AGS.Access.AccountLinking.AccountErrorMessages.Format(
                new AccelByte.Core.Error(AccelByte.Core.ErrorCode.BadRequest, "unable to reset password: code not match"), null, "fallback");
            Assert.That(result.Field, Is.EqualTo(AccountField.Code));
            Assert.That(result.Message, Does.Contain("Send Code"));
        }

        [TestCase("country code not set, wrong password")]
        [TestCase("error code 12: passwords do not match")]
        public void OtherErrorsThatMentionACodeDoNotBlameTheCode(string message)
        {
            var result = BytePop.AGS.Access.AccountLinking.AccountErrorMessages.Format(
                new AccelByte.Core.Error(AccelByte.Core.ErrorCode.BadRequest, message), null, "fallback");
            Assert.That(result.Field, Is.EqualTo(AccountField.Password));
        }

        static AccelByte.Core.Result AgsError(AccelByte.Core.ErrorCode code, string message) =>
            AccelByte.Core.Result.CreateError(code, message);

        [Test]
        public void ResetDoesNotRevealWhichEmailsHaveAccounts()
        {
            var unknown = AgsError(AccelByte.Core.ErrorCode.UserNotFound, "unable to forgot password: user not found, userID: undefined");
            Assert.That(SecurityWrapper.HideUnknownEmail(unknown, AccelByte.Core.Result.CreateOk()).IsError, Is.False);

            string Shown(AccelByte.Core.Result r) =>
                BytePop.AGS.Access.AccountLinking.AccountErrorMessages.Format(r.Error, null, "fallback").Message;
            var realAccount = AgsError(AccelByte.Core.ErrorCode.BadRequest,
                "unable to reset password: code not match, userID: 0123456789abcdef0123456789abcdef");
            Assert.That(Shown(SecurityWrapper.HideUnknownEmail(unknown, SecurityWrapper.WrongResetCode)), Is.EqualTo(Shown(realAccount)));
        }

        [Test]
        public void OtherResetErrorsAreStillReported()
        {
            var network = AgsError(AccelByte.Core.ErrorCode.NetworkError, "offline");
            Assert.That(SecurityWrapper.HideUnknownEmail(network, AccelByte.Core.Result.CreateOk()), Is.SameAs(network));
        }

        // The answers come from a live test on AGS Private Cloud.
        static AccelByte.Models.OAuthError LoginAnswer(string error, string description) =>
            new AccelByte.Models.OAuthError { error = error, error_description = description };

        [TestCase("invalid_code", "Invalid Code", false, "didn't work")]
        [TestCase("invalid_factor", "Invalid Factor", false, "didn't work")]
        [TestCase("invalid_mfa_token", "Invalid MFA Token", true, "expired")]
        [TestCase("network_error", "Request timeout", false, "connection")]
        public void OnlyAnInvalidTokenEndsTheTwoStepSignIn(string error, string description, bool expired, string message)
        {
            var answer = LoginAnswer(error, description);
            Assert.That(AuthWrapper.Expired(answer), Is.EqualTo(expired));
            Assert.That(AuthWrapper.CodeError(answer), Does.Contain(message));
        }

        [TestCase("authenticator", true, false)]
        [TestCase("backupCode", false, true)]
        [TestCase("backupCode,authenticator", true, true)]
        [TestCase("", true, false)]
        public void TheChallengeOffersTheFactorsFromAgs(string factors, bool authenticator, bool backupCode)
        {
            var answer = LoginAnswer("mfa_required", "MFA Required");
            answer.mfa_token = "token";
            answer.factors = factors.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            var challenge = AuthWrapper.ToChallenge(answer);
            Assert.That((challenge.Token, challenge.Authenticator, challenge.BackupCode), Is.EqualTo(("token", authenticator, backupCode)));
        }

        PasswordResetController Reset(string lockedEmail = "", UpgradeRequirements rules = null)
        {
            var reset = root.AddComponent<PasswordResetController>();
            reset.login = login;
            reset.security = security;
            reset.Open(lockedEmail, rules);
            return reset;
        }

        [Test]
        public void ForgotPasswordSendsCodeThenResets()
        {
            var reset = Reset();
            string completed = null;
            reset.Completed += email => completed = email;
            reset.SendCode(" player@example.com ");
            Assert.That((security.sentEmail, reset.Busy), Is.EqualTo(("player@example.com", true)));
            security.sent(AccountActionResult.Ok());
            Assert.That((reset.Busy, reset.MessageIsError), Is.EqualTo((false, false)));
            Assert.That(reset.Message, Does.Contain("player@example.com"));
            reset.Reset("player@example.com", " 654321 ", "NewPassword1", "NewPassword1");
            Assert.That((security.resetEmail, security.resetCode, security.resetPassword), Is.EqualTo(("player@example.com", "654321", "NewPassword1")));
            security.reset(AccountActionResult.Ok());
            Assert.That(completed, Is.EqualTo("player@example.com"));
        }

        [Test]
        public void ResetNeedsACodeForThatEmail()
        {
            var reset = Reset();
            reset.Reset("player@example.com", "654321", "NewPassword1", "NewPassword1");
            Assert.That((security.resets, reset.ErrorField), Is.EqualTo((0, AccountField.Code)));
            reset.SendCode("player@example.com");
            security.sent(AccountActionResult.Ok());
            reset.Reset("other@example.com", "654321", "NewPassword1", "NewPassword1");
            Assert.That((security.resets, reset.ErrorField), Is.EqualTo((0, AccountField.Code)));
        }

        [Test]
        public void ResetChecksTheNewPasswordFirst()
        {
            var rules = new UpgradeRequirements { Password = new AccountFieldRule { MinLength = 8, Hint = "At least 8 characters." } };
            var reset = Reset("", rules);
            reset.SendCode("player@example.com");
            security.sent(AccountActionResult.Ok());
            reset.Reset("player@example.com", "654321", "short", "short");
            Assert.That((security.resets, reset.ErrorField), Is.EqualTo((0, AccountField.Password)));
            Assert.That(reset.Message, Does.StartWith("New password:"));
            reset.Reset("player@example.com", "654321", "LongEnough1", "Different1");
            Assert.That((security.resets, reset.ErrorField), Is.EqualTo((0, AccountField.Confirmation)));
            reset.Reset("player@example.com", "", "LongEnough1", "LongEnough1");
            Assert.That((security.resets, reset.ErrorField), Is.EqualTo((0, AccountField.Code)));
        }

        [Test]
        public void ForgotPasswordLoadsTheRulesWhenSignedOut()
        {
            security.rules = new UpgradeRequirements { Password = new AccountFieldRule { MinLength = 8 } };
            var reset = Reset();
            Assert.That((security.reads, reset.Requirements), Is.EqualTo((1, security.rules)));
        }

        [Test]
        public void ChangePasswordAlwaysUsesTheAccountEmail()
        {
            var reset = Reset("me@example.com", new UpgradeRequirements());
            Assert.That((reset.Changing, security.reads), Is.EqualTo((true, 0)));
            reset.SendCode("someone@example.com");
            Assert.That(security.sentEmail, Is.EqualTo("me@example.com"));
            security.sent(AccountActionResult.Ok());
            reset.Reset("someone@example.com", "654321", "NewPassword1", "NewPassword1");
            Assert.That(security.resetEmail, Is.EqualTo("me@example.com"));
        }

        [Test]
        public void ClosingIgnoresALateAnswer()
        {
            var reset = Reset();
            reset.SendCode("player@example.com");
            reset.Close();
            security.sent(AccountActionResult.Ok());
            Assert.That((reset.Busy, reset.Message), Is.EqualTo((false, "")));
            reset.Reset("player@example.com", "654321", "NewPassword1", "NewPassword1");
            Assert.That(security.resets, Is.Zero);
        }

        TwoStepController TwoStep()
        {
            auth.needsCode = false;
            login.Login();
            auth.login(true);
            var twoStep = root.AddComponent<TwoStepController>();
            twoStep.security = security;
            twoStep.Configure(login);
            twoStep.Open("me@example.com");
            return twoStep;
        }

        [Test]
        public void TurningOnShowsKeyThenBackupCodes()
        {
            var twoStep = TwoStep();
            Assert.That(twoStep.Stage, Is.EqualTo(TwoStepStage.Off));
            twoStep.StartSetup();
            Assert.That((twoStep.Stage, twoStep.Setup.Key), Is.EqualTo((TwoStepStage.Setup, "KEY")));
            twoStep.Enable("12 34");
            Assert.That((security.enables, twoStep.MessageIsError), Is.EqualTo((0, true)));
            twoStep.Enable("123 456");
            Assert.That((security.enabledCode, twoStep.Busy, login.AccountBusy), Is.EqualTo(("123456", true, true)));
            security.enabled(AccountActionResult.Ok());
            Assert.That((twoStep.Stage, twoStep.BackupCodes.Length, twoStep.Setup), Is.EqualTo((TwoStepStage.BackupCodes, 2, (AuthenticatorSetup)null)));
            Assert.That(twoStep.Message, Does.Contain("Save these"));
            Assert.That(login.AccountBusy, Is.False);
            twoStep.DoneWithCodes();
            Assert.That((twoStep.Stage, twoStep.BackupCodes.Length), Is.EqualTo((TwoStepStage.On, 0)));
        }

        [Test]
        public void EmailedBackupCodesSaySo()
        {
            security.backupCodes = new string[0];
            var twoStep = TwoStep();
            twoStep.StartSetup();
            twoStep.Enable("123456");
            security.enabled(AccountActionResult.Ok());
            Assert.That(twoStep.Message, Does.Contain("emailed to me@example.com"));
        }

        [Test]
        public void WrongSetupCodeKeepsTheKey()
        {
            var twoStep = TwoStep();
            twoStep.StartSetup();
            twoStep.Enable("123456");
            security.enabled(AccountActionResult.Fail("That code didn't work."));
            Assert.That((twoStep.Stage, twoStep.Setup.Key, twoStep.MessageIsError), Is.EqualTo((TwoStepStage.Setup, "KEY", true)));
        }

        [Test]
        public void AFailedBackupCodeTurnOffIsReported()
        {
            security.status = new TwoStepStatus { Authenticator = true, BackupCodes = true };
            var twoStep = TwoStep();
            security.codeDisableResult = AccountActionResult.Fail("Backup codes could not be turned off.");
            twoStep.Disable();
            security.disabled(AccountActionResult.Ok());
            Assert.That(twoStep.Stage, Is.EqualTo(TwoStepStage.On));
            Assert.That((twoStep.Message, twoStep.MessageIsError), Is.EqualTo(("Backup codes could not be turned off.", true)));
        }

        [Test]
        public void AnAccountWithoutBackupCodesStillTurnsOff()
        {
            security.status = new TwoStepStatus { Authenticator = true };
            var twoStep = TwoStep();
            security.codeDisableResult = AccountActionResult.Fail("Not enabled.");
            security.status = new TwoStepStatus();
            twoStep.Disable();
            security.disabled(AccountActionResult.Ok());
            Assert.That((twoStep.Stage, twoStep.Message), Is.EqualTo((TwoStepStage.Off, "Two-step verification is off.")));
        }

        [TestCase("player@example.com", LoginMethod.DeviceId, true)]
        [TestCase("", LoginMethod.Google, false)]
        [TestCase("", LoginMethod.Apple, false)]
        [TestCase("", LoginMethod.DeviceId, false)]
        public void OnlyPasswordAccountsGetSecurityOptions(string email, LoginMethod method, bool expected) =>
            Assert.That(ApplicationFlow.SignsInWithPassword(new AccountSummary { PlayerId = "p", Email = email }, method), Is.EqualTo(expected));

        [TestCase(LoginMethod.Ags, true)]
        [TestCase(LoginMethod.Google, false)]
        [TestCase(LoginMethod.DeviceId, false)]
        public void BeforeTheAccountIsReadOnlyEmailLoginsCount(LoginMethod method, bool expected) =>
            Assert.That(ApplicationFlow.SignsInWithPassword(null, method), Is.EqualTo(expected));

        [Test]
        public void TwoStepIsOffInTheShippedDeployment()
        {
            var json = System.IO.File.ReadAllText("Assets/Resources/BytePopDeployment.json");
            Assert.That(JsonUtility.FromJson<BytePopDeployment>(json).playerTwoStepEnabled, Is.False,
                "Player two-step verification only works on AGS Private Cloud.");
        }

        [Test]
        public void TurningOffRemovesBothFactors()
        {
            security.status = new TwoStepStatus { Authenticator = true, BackupCodes = true };
            var twoStep = TwoStep();
            Assert.That(twoStep.Stage, Is.EqualTo(TwoStepStage.On));
            twoStep.ShowBackupCodes();
            Assert.That((security.codeReads, twoStep.Stage), Is.EqualTo((1, TwoStepStage.BackupCodes)));
            twoStep.DoneWithCodes();
            security.status = new TwoStepStatus();
            twoStep.Disable();
            security.disabled(AccountActionResult.Ok());
            Assert.That((security.codeDisables, twoStep.Stage), Is.EqualTo((1, TwoStepStage.Off)));
            Assert.That(twoStep.Message, Does.Contain("off"));
        }

        [Test]
        public void SigningOutForgetsTheKey()
        {
            var twoStep = TwoStep();
            twoStep.StartSetup();
            login.Logout();
            Assert.That((twoStep.Setup, twoStep.Stage), Is.EqualTo(((AuthenticatorSetup)null, TwoStepStage.Loading)));
        }

        [Test]
        public void ScreensAreWired()
        {
            var app = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/BytePop/Prefabs/App/AppRoot.prefab"), root.transform).GetComponent<ApplicationFlow>();
            Assert.That(app.passwordReset.security, Is.Not.Null);
            Assert.That(app.twoStep.security, Is.SameAs(app.passwordReset.security));
            var reset = app.modals.passwordReset;
            foreach (var field in new UnityEngine.Object[] { reset.email, reset.code, reset.password, reset.confirmation, reset.sendCode, reset.submit, reset.back, reset.status })
                Assert.That(field, Is.Not.Null);
            var window = app.modals.twoStep;
            foreach (var field in new UnityEngine.Object[] { window.keyRow, window.key, window.copyKey, window.code, window.codesBox, window.codes,
                         window.primary, window.copyCodes, window.showCodes, window.turnOff, window.retry, window.back, window.status })
                Assert.That(field, Is.Not.Null);
            var form = app.login.emailForm;
            Assert.That((form.forgot.label.text, form.code.gameObject.activeSelf, form.switchCode.gameObject.activeSelf),
                Is.EqualTo(("Forgot password?", false, false)));
        }

        [Test]
        public void BackgroundingHidesTheKeyAndBackupCodesUntilThePlayerReturns()
        {
            var app = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/BytePop/Prefabs/App/AppRoot.prefab"), root.transform).GetComponent<ApplicationFlow>();
            var window = app.modals.twoStep;
            var twoStep = TwoStep();
            twoStep.StartSetup();
            window.Display(twoStep);
            window.code.input.text = "123";
            Assert.That(window.key.text, Is.EqualTo("KEY"));

            window.Paused(true);
            Assert.That((window.key.text, window.code.Value), Is.EqualTo(("", "")));
            window.Paused(false);
            Assert.That((window.key.text, twoStep.Stage), Is.EqualTo(("KEY", TwoStepStage.Setup)),
                "Setup needs the key after the player comes back from the authenticator app.");

            twoStep.Enable("123456");
            security.enabled(AccountActionResult.Ok());
            window.Render(twoStep);
            string codes = window.codes.text;
            Assert.That(codes, Does.Contain("11112222"));
            window.Paused(true);
            Assert.That(window.codes.text, Is.Empty);
            window.Paused(false);
            Assert.That(window.codes.text, Is.EqualTo(codes));

            window.Paused(true);
            window.Hide();
            window.Paused(false);
            Assert.That(window.codes.text, Is.Empty, "A closed window shows nothing again.");
        }

        [Test]
        public void EmailFormSwitchesToTheCodeStepAndBack()
        {
            var view = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/BytePop/Prefabs/Screens/LoginScreen.prefab"), root.transform).GetComponent<LoginScreenView>();
            view.Initialize();
            string code = null;
            bool backup = false;
            view.CodeSubmitted += (value, isBackup) => { code = value; backup = isBackup; };
            view.ShowEmail();
            AskForCode();
            view.Render(login);
            var form = view.emailForm;
            Assert.That((form.email.gameObject.activeSelf, form.code.gameObject.activeSelf, form.switchCode.gameObject.activeSelf),
                Is.EqualTo((false, true, true)));
            Assert.That((form.submit.label.text, form.back.label.text), Is.EqualTo(("Verify", "Cancel")));
            Click(form.switchCode);
            form.code.input.text = "11112222";
            Click(form.submit);
            Assert.That((code, backup), Is.EqualTo(("11112222", true)));
            login.CancelVerification();
            view.Render(login);
            Assert.That((form.email.gameObject.activeSelf, form.code.gameObject.activeSelf, form.forgot.gameObject.activeSelf),
                Is.EqualTo((true, false, true)));
            Assert.That(form.submit.label.text, Is.EqualTo("Log in"));
        }
    }
}

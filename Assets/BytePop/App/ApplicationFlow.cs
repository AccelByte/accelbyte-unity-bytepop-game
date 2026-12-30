using System.Collections;
using BytePop.AGS.Storage;
using BytePop.AGS.Monetization;
using UnityEngine;

namespace BytePop
{
    public enum AppScreen { Startup, Login, Gameplay }

    /// <summary>
    /// Composition root: Startup → Login → Gameplay. After login it creates the per-player AGS services
    /// (commerce, progress sync, native IAP) and routes page and modal events to them.
    /// </summary>
    public sealed class ApplicationFlow : MonoBehaviour
    {
        public LoginController loginController;
        public AccountController account;
        public PasswordResetController passwordReset;
        public TwoStepController twoStep;
        public GameSession session;
        public BytePopTheme theme;
        public StartupScreenView startup;
        public LoginScreenView login;
        public GameplayPresenter gameplay;
        public ModalRouter modals;
        public ToastView toast;
        public LoadingOverlayView loadingOverlay;

        [Header("Page templates")]
        public ButtonView primaryButtonTemplate;
        public ButtonView logoutButtonTemplate;
        public ShopItemRowView shopItemTemplate;

        private SettingsController settings;
        public AudioController Sounds { get; private set; }
        private bool freshWin;
        private MobilePages pages;
        // Per-player services, created after login and disposed on logout.
        private BytePopCommerce commerce;
        private BytePopProgressController progress;
        private NativeCoinPurchase native;
        private INativeBundlePurchase bundles;
        private Coroutine rewardReveal;
        private int skippedRewardLevel;
        private bool initialized, loggingOut, openingDocument, legalSpinner;
        private readonly RefreshSchedule schedule = new RefreshSchedule();

        public AppScreen CurrentScreen { get; private set; }
        private BytePopTab CurrentTab => pages?.Current ?? BytePopTab.Home;

        private IEnumerator Start()
        {
            Screen.orientation = ScreenOrientation.Portrait;
            Application.runInBackground = true;
            CurrentScreen = AppScreen.Startup;
            startup.gameObject.SetActive(true);
            login.gameObject.SetActive(false);
            gameplay.gameObject.SetActive(false);
            modals.HideAll();
            startup.Set(0, "Loading game…");
            // Loading blocks the main thread, so it waits for the video.
            yield return IntroVideo.Play(AudioController.EffectsSetting);
            session.Initialize();
            startup.Set(.4f, "Loading saved progress…");
            yield return null;
            Bind();
            loginController.Changed += AuthenticationChanged;
            loginController.lobby.RefreshRequested += RefreshNow;
            loginController.Initialize();
            startup.Set(1, "Ready!");
            yield return null;
            initialized = true;
            ShowLogin();
        }

        private void Bind()
        {
            Sounds = Instantiate(Resources.Load<AudioController>("BytePopAudio"), transform);
            modals.Initialize();
            login.Initialize();
            pages = new MobilePages(gameplay, theme, primaryButtonTemplate, logoutButtonTemplate, shopItemTemplate, Sounds);
            gameplay.Initialize(session);

            pages.Navigate += ShowTab;
            pages.ManageAccount += ShowManageAccount;
            pages.Logout += Logout;
            pages.HowToPlay += ShowHowToPlay;
            pages.Claim += () => { if (CurrentTab == BytePopTab.Events) progress?.ClaimSprint(); };
            pages.RefreshEvent += () => progress?.RefreshSprint();
            pages.RetryOnline += loginController.RetryOnlineServices;
            pages.BuyOffer += offer =>
            {
                if (CurrentTab != BytePopTab.Shop || commerce == null || commerce.Busy) return;
                if (bundles?.Sells(offer.Sku) == true) bundles.Buy(offer.Sku);
                else commerce.Buy(offer);
            };
            pages.BuyNative += () => { if (CurrentTab == BytePopTab.Shop) native?.Buy(); };

            session.SaveFailed += () => toast.ShowNotice("Progress could not be saved. Check device storage.", theme.warning);
            login.LoginRequested += loginController.Login;
            login.EmailLoginRequested += loginController.LoginWithEmail;
            login.ProviderLoginRequested += loginController.LoginWithProvider;
            login.QuitRequested += Quit;
            gameplay.SoundRequested += Sounds.Play;
            gameplay.AttemptEnded += result =>
            {
                freshWin = result.Won;
                if (result.Lost) Sounds.Play(SoundEffect.Lose);
                ShowResult();
            };

            modals.howToPlay.BackRequested += CloseModal;
            modals.complete.NextRequested += () =>
            {
                session.NextLevel();
                progress?.PublishCurrentLevel();
                CloseModal();
                RefreshPages();
            };
            modals.failed.RetryRequested += () =>
            {
                session.RetryLevel();
                CloseModal();
                RefreshPages();
            };
            BindAccountModals();
            BindSecurity();
        }

        private void BindAccountModals()
        {
            account.Configure(loginController);
            modals.manageAccount.LinkRequested += ShowLinkAccount;
            modals.manageAccount.ChangePasswordRequested += ShowChangePassword;
            modals.manageAccount.TwoStepRequested += ShowTwoStep;
            var deployment = BytePop.AGS.BytePopDeployment.Current;
            modals.manageAccount.CopyRequested += () =>
            {
                if (string.IsNullOrEmpty(loginController.PlayerId)) return;
                GUIUtility.systemCopyBuffer = loginController.PlayerId;
                toast.Show("Player ID copied.");
            };
            modals.manageAccount.TermsRequested += () => OpenDocument(deployment.termsTag);
            modals.manageAccount.PrivacyRequested += () => OpenDocument(deployment.privacyPolicyTag, deployment.PrivacyPolicy);
            modals.manageAccount.DeleteRequested += ShowDeleteAccount;
            modals.manageAccount.BackRequested += CloseModal;
            modals.linkAccount.BackRequested += BackToManageAccount;
            modals.linkAccount.RetryRequested += account.Refresh;
            modals.linkAccount.LinkRequested += account.Link;
            modals.linkAccount.UnlinkRequested += account.Unlink;
            modals.linkAccount.UpgradeRequested += () =>
            {
                if (account.Summary?.CanUpgrade != true || account.Busy) return;
                OpenModal(modals.upgrade);
                modals.upgrade.Display(account);
            };
            modals.upgrade.BackRequested += () =>
            {
                if (account.Busy) return;
                account.Close();
                ShowLinkAccount();
            };
            modals.upgrade.SendCodeRequested += () => account.SendCode(modals.upgrade.email.Value);
            modals.upgrade.Submitted += () => account.Upgrade(modals.upgrade.username.Value, modals.upgrade.email.Value,
                modals.upgrade.password.Value, modals.upgrade.confirmation.Value, modals.upgrade.code.Value);
            account.Unlinked += method => toast.Show($"{method} unlinked. Your progress is unchanged.");
            account.Upgraded += () =>
            {
                OpenModal(modals.linkAccount);
                modals.linkAccount.Display(account);
                toast.Show("Account upgraded. Your progress is unchanged.");
            };
            modals.deleteAccount.BackRequested += BackToManageAccount;
            modals.deleteAccount.RetryRequested += account.Refresh;
            modals.deleteAccount.DeleteRequested += () => account.Delete(modals.deleteAccount.password.Value);
            modals.deleteAccount.KeepRequested += loginController.KeepAccount;
            modals.deleteAccount.LogoutRequested += loginController.Logout;
            modals.legal.OpenRequested += Application.OpenURL;
            modals.legal.AgreeRequested += loginController.AcceptLegal;
            modals.legal.RetryRequested += loginController.RetryLegal;
            modals.legal.LogoutRequested += loginController.Logout;
            account.Deleted += (playerId, date) =>
            {
                ForgetPlayer(session, playerId);
                // The login screen is already open here. Opening it hides any toast, so this must come after.
                toast.Show(date.HasValue
                    ? $"Your account will be deleted on {DeleteAccountModalController.FormatDate(date.Value)}."
                    : "Your account is already scheduled for deletion.", 5);
            };
            account.Changed += () =>
            {
                if (modals.Active == modals.deleteAccount) modals.deleteAccount.Render(account);
                if (modals.Active == modals.linkAccount) modals.linkAccount.Render(account);
                if (modals.Active == modals.upgrade) modals.upgrade.Render(account);
                if (modals.Active == modals.manageAccount) modals.manageAccount.Display(loginController.PlayerId, HasPassword, TwoStepAvailable);
            };
        }

        /// <summary>Deletes everything this device keeps for a deleted player.</summary>
        internal static void ForgetPlayer(GameSession session, string playerId)
        {
            session.ForgetPlayer(playerId);
            SettingsController.Forget(playerId);
            BytePopCommerce.Forget(playerId);
            PlayerPrefs.Save();
        }

        // Forgot password on the login screen, Change Password and Two-Step Verification in Manage Account.
        private void BindSecurity()
        {
            twoStep.Configure(loginController);
            login.ForgotPasswordRequested += () =>
            {
                if (CurrentScreen != AppScreen.Login || loginController.Busy || modals.Active != null) return;
                passwordReset.Open("", null);
                Sounds.Play(SoundEffect.Open);
                modals.Show(modals.passwordReset);
                modals.passwordReset.Display(passwordReset, login.emailForm.email.Value);
            };
            login.CodeSubmitted += loginController.SubmitCode;
            login.CancelCodeRequested += loginController.CancelVerification;

            var reset = modals.passwordReset;
            reset.SendCodeRequested += () => passwordReset.SendCode(reset.email.Value);
            reset.Submitted += () => passwordReset.Reset(reset.email.Value, reset.code.Value, reset.password.Value, reset.confirmation.Value);
            reset.BackRequested += () =>
            {
                if (passwordReset.Busy) return;
                bool changing = passwordReset.Changing;
                passwordReset.Close();
                if (changing) BackToManageAccount();
                else { Sounds.Play(SoundEffect.Close); modals.HideAll(); }
            };
            passwordReset.Changed += () => { if (modals.Active == reset) reset.Render(passwordReset); };
            passwordReset.Completed += email =>
            {
                bool changing = passwordReset.Changing;
                passwordReset.Close();
                if (changing)
                {
                    BackToManageAccount();
                    toast.Show("Password changed.");
                    return;
                }
                modals.HideAll();
                login.ShowEmail();
                login.emailForm.email.input.text = email;
                toast.Show("Password reset. Log in with your new password.");
            };

            var window = modals.twoStep;
            window.CopyKeyRequested += () =>
            {
                if (string.IsNullOrEmpty(twoStep.Setup?.Key)) return;
                GUIUtility.systemCopyBuffer = twoStep.Setup.Key;
                toast.Show("Setup key copied.");
            };
            window.CopyCodesRequested += () =>
            {
                if (twoStep.BackupCodes.Length == 0) return;
                GUIUtility.systemCopyBuffer = string.Join("\n", twoStep.BackupCodes);
                toast.Show("Backup codes copied.");
            };
            window.SetupRequested += twoStep.StartSetup;
            window.EnableRequested += twoStep.Enable;
            window.DoneRequested += twoStep.DoneWithCodes;
            window.ShowCodesRequested += twoStep.ShowBackupCodes;
            window.TurnOffRequested += twoStep.Disable;
            window.RetryRequested += twoStep.Retry;
            window.BackRequested += () =>
            {
                if (twoStep.Busy) return;
                twoStep.Close();
                BackToManageAccount();
            };
            twoStep.Changed += () => { if (modals.Active == window) window.Render(twoStep); };
        }

        // Whether this account signs in with an email and password. Before the account is read, an email login says so.
        private bool HasPassword => SignsInWithPassword(account.Summary, loginController.Method);

        internal static bool SignsInWithPassword(BytePop.AGS.Access.Authentication.AccountSummary summary,
            BytePop.AGS.Access.Authentication.LoginMethod method) =>
            summary != null ? !summary.CanUpgrade : method == BytePop.AGS.Access.Authentication.LoginMethod.Ags;

        private static bool TwoStepAvailable => BytePop.AGS.BytePopDeployment.Current.playerTwoStepEnabled;

        private void ShowChangePassword()
        {
            if (!CanOpenModal() || account.Busy || !HasPassword || string.IsNullOrEmpty(account.Summary?.Email))
                return;
            passwordReset.Open(account.Summary.Email, account.Summary.Requirements);
            OpenModal(modals.passwordReset);
            modals.passwordReset.Display(passwordReset);
        }

        private void ShowTwoStep()
        {
            if (!CanOpenModal() || account.Busy || !HasPassword || !TwoStepAvailable)
                return;
            OpenModal(modals.twoStep);
            twoStep.Open(account.Summary?.Email);
            modals.twoStep.Display(twoStep);
        }

        private void AuthenticationChanged()
        {
            if (!initialized)
                return;
            ShowLegalSpinner();
            if (loginController.State == AuthenticationState.LegalRequired)
            {
                if (modals.Active != modals.legal)
                {
                    ShowLogin();
                    modals.Show(modals.legal);
                }
                modals.legal.Display(loginController);
                return;
            }
            if (loginController.State == AuthenticationState.DeletionScheduled)
            {
                if (modals.Active != modals.deleteAccount)
                {
                    ShowLogin();
                    modals.Show(modals.deleteAccount);
                }
                modals.deleteAccount.DisplayScheduled(loginController);
                return;
            }
            if (loginController.State != AuthenticationState.SignedIn)
            {
                // Forgot password stays open on the login screen.
                if (CurrentScreen == AppScreen.Login && modals.Active == modals.passwordReset)
                {
                    login.Render(loginController);
                    return;
                }
                ShowLogin();
                return;
            }
            if (CurrentScreen != AppScreen.Gameplay && progress == null)
                ShowGameplay();
            if (CurrentScreen == AppScreen.Gameplay)
                RefreshPages();
        }

        private void EditSettings(BytePopSettings value) => settings.Change(value, Time.realtimeSinceStartup);

        private void ShowLogin()
        {
            CancelRewardReveal();
            freshWin = false;
            settings?.Dispose();
            settings = null;
            Sounds.Edited -= EditSettings;
            skippedRewardLevel = 0;
            loggingOut = false;
            schedule.Reset();
            progress?.Dispose();
            progress = null;
            native?.Dispose();
            native = null;
            bundles?.Dispose();
            bundles = null;
            commerce = gameplay.Commerce = null;
            CurrentScreen = AppScreen.Login;
            modals.HideAll();
            toast.Hide();
            gameplay.InputBlocked = true;
            gameplay.gameObject.SetActive(false);
            startup.gameObject.SetActive(false);
            login.gameObject.SetActive(true);
            login.Render(loginController);
        }

        /// <summary>Creates the signed-in player's services, then restores their progress before showing the board.</summary>
        private void ShowGameplay()
        {
            // A player who kept their account still has that window open.
            modals.HideAll();
            login.ClearSecrets();
            login.ShowMenu();
            login.gameObject.SetActive(false);
            var api = loginController.Api;
            string playerId = loginController.PlayerId;

            // Only the first player inherits pre-cloud device preferences.
            const string migrated = "BytePop.Settings.Migrated";
            var initial = PlayerPrefs.HasKey(migrated) ? BytePopSettings.Defaults : Sounds.Current;
            PlayerPrefs.SetInt(migrated, 1);
            settings = new SettingsController(playerId, new CloudSaveWrapper(api), Sounds.Apply, initial);
            Sounds.Edited += EditSettings;

            var shop = new BytePopCommerce(this, api, playerId);
            commerce = gameplay.Commerce = shop;
            shop.Changed += () => { if (commerce == shop) RefreshPages(); };
            shop.Notice += (notice, succeeded) =>
            {
                if (commerce != shop || CurrentScreen != AppScreen.Gameplay || CurrentTab != BytePopTab.Shop) return;
                Sounds.Play(succeeded ? SoundEffect.Purchase : SoundEffect.Error);
                if (succeeded) toast.Show(notice);
                else toast.ShowNotice(notice, theme.warning);
            };
            shop.RefreshAssets();

            native = NativeCoinPurchase.Create(api, playerId);
            if (native != null)
            {
                var purchase = native;
                purchase.Changed += () => { if (native == purchase && CurrentScreen == AppScreen.Gameplay) RefreshPages(); };
                purchase.Notice += notice => { if (native == purchase) toast.ShowNotice(notice, theme.warning); };
                purchase.Fulfilled += () =>
                {
                    if (native != purchase) return;
                    shop.RefreshAssets();
                    Sounds.Play(SoundEffect.Purchase);
                    toast.Show("Purchase complete! " + purchase.Quantity);
                };
            }

            bundles = NativeApplePurchase.Create(api, playerId) ?? (INativeBundlePurchase)NativeGooglePurchase.Create(api, playerId);
            if (bundles != null)
            {
                var purchase = bundles;
                purchase.Changed += () => { if (bundles == purchase && CurrentScreen == AppScreen.Gameplay) RefreshPages(); };
                purchase.Notice += notice => { if (bundles == purchase) toast.ShowNotice(notice, theme.warning); };
                purchase.Fulfilled += _ =>
                {
                    if (bundles != purchase) return;
                    shop.RefreshAssets();
                    Sounds.Play(SoundEffect.Purchase);
                    toast.Show("Purchase complete!");
                };
            }

            CurrentScreen = AppScreen.Startup;
            startup.gameObject.SetActive(true);
            startup.Set(.75f, "Restoring progress…");
            progress = new BytePopProgressController(this, session, shop, api, playerId);
            shop.PrepareTargeting = progress.PublishCurrentLevel;
            progress.Changed += RenderProgress;
            progress.ClaimConfirmed += () => Sounds.Play(SoundEffect.Claim);
            progress.CanReplaceBoard = () => CurrentScreen == AppScreen.Gameplay && gameplay.Idle && modals.Active == null &&
                rewardReveal == null && commerce?.Busy != true;
            progress.BoardReplaced += ShowContinuedBoard;
            progress.Restore(AdmitGameplay);
        }

        private void AdmitGameplay()
        {
            CurrentScreen = AppScreen.Gameplay;
            startup.gameObject.SetActive(false);
            gameplay.gameObject.SetActive(true);
            gameplay.InputBlocked = false;
            // Sign-in has just requested these.
            foreach (var data in new[] { BackendData.Sprint, BackendData.Assets, BackendData.Profile, BackendData.Progress })
                schedule.Mark(data, Time.realtimeSinceStartup);
            pages.Show(session.Game.State.completed ? BytePopTab.Play : BytePopTab.Home);
            RefreshPages();
            if (session.Game.State.completed)
                ShowResult();
        }

        private void ShowContinuedBoard()
        {
            toast.Show("Continued from your other device.");
            if (session.Game.State.completed)
                pages.Show(BytePopTab.Play);
            RefreshPages();
            if (session.Game.State.completed)
                ShowResult();
        }

        private void RenderProgress()
        {
            if (CurrentScreen == AppScreen.Gameplay && progress != null)
                RefreshPages();
        }

        private void RefreshPages()
        {
            gameplay.Refresh();
            pages.RenderPlayer(session.Game, loginController);
            pages.RenderChallenge(progress);
            bool loadingShop = CurrentScreen == AppScreen.Gameplay && CurrentTab == BytePopTab.Shop &&
                (commerce?.LoadingCatalog == true || (native?.LoadingProduct == true && native.Price == null) ||
                 (bundles?.LoadingProducts == true && !bundles.HasPrices));
            pages.SetShopLoading(loadingShop);
            bool buying = commerce?.Buying == true || native?.Busy == true || bundles?.Busy == true;
            bool showLoading = loadingShop || buying || rewardReveal != null || loggingOut || AcceptingLegal;
            if (loadingOverlay.IsVisible != showLoading)
            {
                if (showLoading) loadingOverlay.Show();
                else loadingOverlay.Hide();
            }
            if (!loadingShop)
                pages.RenderShop(commerce, native, bundles);
        }

        // Reading or accepting the legal documents, which can take a moment.
        private bool AcceptingLegal => loginController.State == AuthenticationState.LegalRequired && loginController.AccountBusy;

        // Hides only the spinner it showed, because the overlay is shared.
        private void ShowLegalSpinner()
        {
            if (AcceptingLegal == legalSpinner) return;
            legalSpinner = AcceptingLegal;
            if (legalSpinner) loadingOverlay.Show();
            else loadingOverlay.Hide();
        }

        private bool CanOpenModal() => CurrentScreen == AppScreen.Gameplay && !gameplay.Busy && rewardReveal == null;

        private void OpenModal(ModalControllerBase modal)
        {
            if (modal != modals.complete && modal != modals.failed) Sounds.Play(SoundEffect.Open);
            modals.Show(modal);
            gameplay.InputBlocked = true;
        }

        private void CloseModal()
        {
            if (rewardReveal != null)
                return;
            Sounds.Play(SoundEffect.Close);
            modals.HideAll();
            gameplay.InputBlocked = false;
            if (CurrentScreen == AppScreen.Gameplay && session.Game.State.completed)
                ShowResult();
        }

        private void ShowTab(BytePopTab tab)
        {
            if (!CanOpenModal() || modals.Active != null)
                return;
            if (tab != CurrentTab) Sounds.Play(SoundEffect.Tab);
            pages.Show(tab);
            // Offers depend on the player's level, so never show the previous ones first.
            if (tab == BytePopTab.Shop)
                OpenShopOffers();
            RefreshPages();
            // The event page shows what Home already loaded.
            if (tab != BytePopTab.Events || progress?.Sprint == null)
                RefreshTab(tab, RefreshSchedule.MinimumAge);
        }

        /// <summary>Quietly re-reads what a tab shows from AGS, skipping anything requested less than minAge seconds ago.</summary>
        private void RefreshTab(BytePopTab tab, float minAge)
        {
            bool Due(BackendData data) => schedule.TryStart(data, Time.realtimeSinceStartup, minAge);
            if ((tab == BytePopTab.Home || tab == BytePopTab.Events) && progress != null && Due(BackendData.Sprint))
                progress.RefreshSprint();
            // Home shows the level and Play shows the board.
            if ((tab == BytePopTab.Home || tab == BytePopTab.Play) && progress != null && Due(BackendData.Progress))
                progress.CheckCloud();
            if (tab == BytePopTab.Profile && Due(BackendData.Profile))
                loginController.RefreshProfile();
            if (tab == BytePopTab.Events || commerce == null || commerce.Busy)
                return;
            if (Due(BackendData.Assets))
                commerce.RefreshAssets();
            if (tab == BytePopTab.Shop && Due(BackendData.Offers))
                commerce.RefreshOffers();
        }

        // Returning to the game, or a Lobby notification: refresh however recent the data is.
        private void RefreshNow()
        {
            if (CurrentScreen == AppScreen.Gameplay)
                RefreshTab(CurrentTab, 0);
        }

        // The player is already looking at the offers, so reload them fully only when needed.
        private void ResumeShop()
        {
            if (commerce?.NeedsOpen == true)
                OpenShopOffers();
            else
            {
                native?.Open();
                bundles?.Open();
            }
        }

        private void OpenShopOffers()
        {
            native?.Open();
            bundles?.Open();
            commerce?.Open();
            schedule.Mark(BackendData.Assets, Time.realtimeSinceStartup);
            schedule.Mark(BackendData.Offers, Time.realtimeSinceStartup);
        }

        private void ShowHowToPlay()
        {
            if (!CanOpenModal())
                return;
            OpenModal(modals.howToPlay);
            modals.howToPlay.Display(session.Game);
        }

        private void ShowManageAccount()
        {
            if (!CanOpenModal() || account.Busy)
                return;
            OpenModal(modals.manageAccount);
            modals.manageAccount.Display(loginController.PlayerId, HasPassword, TwoStepAvailable);
            // Change Password and Two-Step need the account's email, and a guest may have added one since login.
            if (account.Summary == null)
                account.Refresh();
        }

        private void BackToManageAccount()
        {
            if (account.Busy) return;
            account.Close();
            ShowManageAccount();
        }

        private void ShowLinkAccount()
        {
            if (!CanOpenModal() || account.Busy)
                return;
            OpenModal(modals.linkAccount);
            modals.linkAccount.Display(account);
            account.Refresh();
        }

        private void ShowDeleteAccount()
        {
            if (!CanOpenModal() || PlayerBusy || loggingOut)
                return;
            OpenModal(modals.deleteAccount);
            modals.deleteAccount.Display(account);
            account.Refresh();
        }

        // Opens the same text the player accepts. The fixed page, if there is one, is used when AGS can't give one.
        private void OpenDocument(string tag, string fixedPage = null)
        {
            if (openingDocument) return;
            openingDocument = true;
            loginController.legal.FindDocument(tag, found =>
            {
                openingDocument = false;
                string url = found ?? fixedPage;
                if (url != null) Application.OpenURL(url);
                else toast.ShowNotice("The document could not be opened. Please try again later.", theme.warning);
            });
        }

        // A win waits briefly for AGS to confirm the level reward, so the result can show the coins earned.
        private void ShowResult()
        {
            if (!session.Game.Won)
            {
                OpenModal(modals.failed);
                modals.failed.Display();
                return;
            }
            int level = session.Game.State.level;
            if (progress != null && progress.IsLevelRewardPending(level) && skippedRewardLevel != level)
            {
                if (rewardReveal != null)
                    return;
                modals.HideAll();
                toast.Hide();
                gameplay.InputBlocked = true;
                loadingOverlay.Show();
                rewardReveal = StartCoroutine(RevealLevelResult(level));
                return;
            }
            ShowLevelComplete(level);
        }

        private IEnumerator RevealLevelResult(int level)
        {
            float deadline = Time.realtimeSinceStartup + session.Rules.rewardRevealSeconds;
            yield return new WaitUntil(() => !progress.IsLevelRewardPending(level) || Time.realtimeSinceStartup >= deadline);
            rewardReveal = null;
            loadingOverlay.Hide();
            if (progress.RewardLevel != level)
                skippedRewardLevel = level;
            ShowLevelComplete(level);
        }

        private void ShowLevelComplete(int level)
        {
            OpenModal(modals.complete);
            int coins = progress?.RewardLevel == level ? progress.RewardAmount : 0;
            modals.complete.Display(coins);
            if (!freshWin) return;
            freshWin = false;
            Sounds.Play(SoundEffect.Win);
            if (coins > 0) Sounds.Play(SoundEffect.Coins);
        }

        private void CancelRewardReveal()
        {
            if (rewardReveal != null)
                StopCoroutine(rewardReveal);
            rewardReveal = null;
            loadingOverlay.Hide();
        }

        /// <summary>A purchase, claim or other player action is still running, so the session must not end yet.</summary>
        private bool PlayerBusy => gameplay.Busy || loginController.AccountBusy || commerce?.Busy == true ||
            commerce?.HammerUsePending == true || native?.Busy == true || bundles?.Busy == true || progress?.Claiming == true || rewardReveal != null;

        private void Logout()
        {
            if (CurrentScreen != AppScreen.Gameplay || PlayerBusy || loggingOut)
                return;
            session.Save();
            gameplay.InputBlocked = true;
            modals.HideAll();
            toast.Hide();
            StartCoroutine(UploadThenLogout());
        }

        // Gives the last moves a moment to reach Cloud Save. They stay on this device if that fails.
        private IEnumerator UploadThenLogout()
        {
            loggingOut = true;
            settings?.Tick(float.MaxValue);
            loadingOverlay.Show();
            progress?.RequestSync();
            float deadline = Time.realtimeSinceStartup + 3;
            yield return new WaitUntil(() => ((progress == null || progress.CloudUpToDate) && settings?.Pending != true) || Time.realtimeSinceStartup >= deadline);
            loggingOut = false;
            loadingOverlay.Hide();
            if (CurrentScreen == AppScreen.Gameplay)
                loginController.Logout();
        }

        private void Quit()
        {
            loginController.CancelPending();
            session.Save();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#elif UNITY_ANDROID
            using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                activity.Call<bool>("moveTaskToBack", true);
#elif !UNITY_IOS
            Application.Quit();
#endif
        }

        private void Update()
        {
            settings?.Tick(Time.realtimeSinceStartup);
            if (CurrentScreen != AppScreen.Gameplay)
                return;
            progress?.RefreshExpiredSprint();
            if (CurrentTab == BytePopTab.Shop && commerce?.HasExpiredOffer == true && !commerce.Busy)
                OpenShopOffers();
            // Read the setting every time, so editing BytePopRules during play applies at once.
            if (RefreshSchedule.Interval(session.Rules.refreshSeconds) is float interval)
                RefreshTab(CurrentTab, interval);
        }

        private void OnApplicationPause(bool paused)
        {
            if (CurrentScreen != AppScreen.Gameplay)
                return;
            if (paused)
            {
                settings?.Tick(float.MaxValue);
                // Best effort: the system may suspend the game before the upload finishes.
                if (progress?.CloudUpToDate == false)
                    progress.RequestSync();
                return;
            }
            if (CurrentTab == BytePopTab.Shop)
                ResumeShop();
            settings?.Refresh();
            RefreshNow();
        }

        private void OnDestroy()
        {
            settings?.Dispose();
            native?.Dispose();
            bundles?.Dispose();
            progress?.Dispose();
            if (loginController == null)
                return;
            loginController.Changed -= AuthenticationChanged;
            if (loginController.lobby)
                loginController.lobby.RefreshRequested -= RefreshNow;
            loginController.CancelPending();
        }
    }
}

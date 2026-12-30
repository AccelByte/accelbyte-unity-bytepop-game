using System;
using BytePop.AGS.Access.Authentication;
using BytePop.AGS.Engagement;
using BytePop.AGS.Monetization;
using UnityEngine;
using UnityEngine.UI;

namespace BytePop
{
    public enum BytePopTab { Home, Play, Shop, Profile, Events }

    /// <summary>Builds the Home, Play, Shop, Profile and Events pages below the shared header, in code, from theme art and prefab templates.</summary>
    public sealed class MobilePages
    {
        private readonly GameplayPresenter game;
        private readonly BytePopTheme theme;
        private readonly AudioController sounds;
        private readonly ButtonView buttonTemplate;
        private readonly ShopItemRowView rowTemplate;
        private const int Padding = 16, SectionGap = 12, ControlGap = 8;
        private readonly RectTransform home, play, shop, profile, eventsPage, shopItems;
        private readonly Text playLevel, profileName, profileLevel, profileAccount, explainGoal, explainReward, explainEnd;
        private readonly AvatarView avatarView;
        private readonly Button retryOnline;
        private readonly ButtonView manage, logout;
        private readonly ChallengeCard homeChallenge, eventChallenge;
        private readonly CanvasGroup explanationGroup;
        private readonly MenuButtonView[] tabs;
        private readonly Image[] tabSelections = new Image[4];
        private ShopOffer[] shownOffers;
        private ShopOffer shownFeatured;
        private bool shownCanBuy, shownNativeCanBuy, shownFeaturedCanBuy;
        private string shownFeaturedLabel, shownNativePrice, shownNativeQuantity, shownShopMessage;

        private const int RaisedCardDepth = 6;
        private static readonly Color VioletShadow = new Color32(124, 57, 164, 255);

        public BytePopTab Current { get; private set; }
        public event Action<BytePopTab> Navigate;
        public event Action Claim, ManageAccount, Logout, HowToPlay, BuyNative;
        public event Action RefreshEvent;
        public event Action RetryOnline;
        public event Action<ShopOffer> BuyOffer;

        public MobilePages(GameplayPresenter game, BytePopTheme theme, ButtonView buttonTemplate, ButtonView logoutTemplate,
            ShopItemRowView rowTemplate, AudioController sounds = null)
        {
            this.game = game;
            this.sounds = sounds;
            this.theme = theme;
            this.buttonTemplate = buttonTemplate;
            this.rowTemplate = rowTemplate;

            var header = (RectTransform)game.header.transform;
            header.anchorMin = Vector2.up;
            header.anchorMax = Vector2.one;
            header.sizeDelta = new Vector2(0, header.sizeDelta.y);
            header.offsetMin = new Vector2(0, header.offsetMin.y);
            header.offsetMax = new Vector2(0, header.offsetMax.y);
            var navigation = game.navigation;
            tabs = new[] { navigation.play, navigation.events, navigation.shop, navigation.about };
            var names = new[] { "Home", "Play", "Shop", "Profile" };
            var dock = navigation.GetComponent<Image>();
            dock.rectTransform.offsetMin = new Vector2(ControlGap, ControlGap);
            dock.rectTransform.offsetMax = new Vector2(-ControlGap, BottomNavigationView.SlotHeight);
            dock.sprite = theme.navigationPlate;
            dock.color = Color.white;
            var rim = dock.gameObject.AddComponent<RoundedImageView>();
            rim.sourceRadius = dock.sprite.border.x;
            rim.radius = 24;
            rim.Apply();
            var bar = Group<HorizontalLayoutGroup>(navigation.transform, 0, 0);
            bar.childForceExpandHeight = true;
            for (int i = 0; i < tabs.Length; i++)
            {
                var tab = (BytePopTab)i;
                tabs[i].label.text = names[i];
                var rect = (RectTransform)tabs[i].transform;
                rect.SetAsLastSibling();
                Size(rect, width: 0, flexWidth: 1);
                var highlight = Card(rect, "Selected tab", 0, 0, 0, 0, theme.card);
                Stretch(highlight);
                highlight.offsetMin = Vector2.one * ControlGap;
                highlight.offsetMax = -highlight.offsetMin;
                highlight.SetAsFirstSibling();
                highlight.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
                var stack = Group<VerticalLayoutGroup>(rect, 0, 2);
                stack.childAlignment = TextAnchor.MiddleCenter;
                stack.childForceExpandWidth = false;
                tabs[i].label.transform.SetAsLastSibling();
                tabSelections[i] = highlight.GetComponent<Image>();
                tabSelections[i].color = new Color32(255, 228, 219, 255);
                float iconSize = 26;
                Size(tabs[i].icon.transform, width: iconSize, height: iconSize);
                Size(tabs[i].label.transform, height: 18);
                tabs[i].label.fontSize = 12;
                tabs[i].label.font = theme.displayFont;
                tabs[i].label.fontStyle = FontStyle.Normal;
                tabs[i].action.Clicked += () => Navigate?.Invoke(tab);
            }
            home = Page("Home");
            var heroSlot = Box(home, "Home mascot");
            Size(heroSlot, height: 169);
            var hero = Icon(heroSlot, theme.homeMascot, 0, 0, 169);
            Stretch(hero.rectTransform);
            MascotBurst.Behind(hero, theme.homeMascot, theme.mascotBurst, 254, .32f);
            homeChallenge = BuildChallenge(home, 271, false, () => Navigate?.Invoke(BytePopTab.Events));
            var shortcuts = Box(home, "Shortcuts");
            Group<HorizontalLayoutGroup>(shortcuts, 0, SectionGap);
            var playCard = Shortcut(shortcuts, "Play puzzle", () => Navigate?.Invoke(BytePopTab.Play));
            Icon(playCard, theme.playIcon ? theme.playIcon : theme.game, 0, 18, 36);
            playLevel = Label(playCard, "", 0, 93, 145, 23, 15, true);
            playLevel.color = theme.muted;
            var shopCard = Shortcut(shortcuts, "Visit shop", () => Navigate?.Invoke(BytePopTab.Shop));
            Icon(shopCard, theme.shop, 0, 16, 40);

            play = Page("Play", false);
            game.hud.yellow.SetTile(game.board.bodies[2]);
            game.hud.pink.SetTile(game.board.bodies[1]);
            game.hud.transform.SetParent(play, false);
            Size(game.hud.transform, height: 102);
            var feedback = Box(play, "Board feedback");
            Size(feedback, height: 40);
            game.boardHelp.transform.SetParent(feedback, false);
            Stretch((RectTransform)game.boardHelp.transform);
            var hint = game.boardHelp.gameObject.AddComponent<CanvasGroup>();
            var pill = Card(feedback, "Gameplay message", 0, 0, 0, 40, theme.blue);
            Stretch(pill);
            pill.GetComponent<Image>().color = new Color32(125, 149, 196, 255);
            pill.GetComponent<RoundedImageView>().capsule = true;
            pill.GetComponent<RoundedImageView>().Apply();
            var message = FlowLabel(pill, "", 13, true);
            message.color = Color.white;
            Stretch(message.rectTransform);
            message.rectTransform.offsetMin = new Vector2(Padding, 0);
            message.rectTransform.offsetMax = new Vector2(-Padding, 0);
            var feedbackView = pill.gameObject.AddComponent<BoardFeedback>();
            feedbackView.Initialize(hint, message);
            game.Message += feedbackView.Show;
            var slot = Box(play, "Puzzle area");
            Size(slot, height: 0, flexHeight: 1);
            var board = (RectTransform)game.board.transform;
            board.SetParent(slot, false);
            board.anchorMin = board.anchorMax = board.pivot = new Vector2(.5f, .5f);
            board.anchoredPosition = Vector2.zero;
            slot.gameObject.AddComponent<BoardSlot>().Bind(board);
            game.boosters.transform.SetParent(play, false);
            Size(game.boosters.transform, height: 63);
            ConfigureBoosterTray();

            shop = Page("Shop");
            var sign = Icon(shop, theme.shopAwning, 0, 0, 120);
            Size(sign.transform, height: 120);
            var title = Label(sign.transform, "Byte Shop", 0, 35, 174, 40, 25, true);
            title.resizeTextForBestFit = true;
            title.resizeTextMaxSize = 25;
            shopItems = Box(shop, "Offers");
            Group<VerticalLayoutGroup>(shopItems, 0, SectionGap);

            profile = Page("Profile");
            Heading(profile, "Your Byte Pass");
            var pass = RaisedCard(profile, "Byte Pass", 0, 151, 352, 402);
            CardStack(pass);
            var portrait = Box(pass, "Portrait");
            Size(portrait, height: 96);
            var avatar = Rect(portrait, "Avatar", 0, 0, 96, 96);
            var person = Icon(avatar, theme.avatar, 0, 0, 96);
            var picture = Rect(avatar, "Avatar picture", 0, 0, 96, 96).gameObject.AddComponent<RawImage>();
            person.material = picture.material = theme.avatarMask;
            picture.raycastTarget = false;
            avatarView = avatar.gameObject.AddComponent<AvatarView>();
            avatarView.Initialize(picture, person);
            profileName = FlowLabel(pass, "", 25, true);
            profileName.resizeTextForBestFit = true;
            profileName.resizeTextMinSize = 14;
            profileName.resizeTextMaxSize = 25;
            profileLevel = FlowLabel(pass, "", 16, true);
            profileLevel.color = theme.muted;
            var details = ProfileRow(pass, "Account details", 51);
            Icon(details, theme.accountPerson, -131, 15, 21);
            Label(details, "Account", -48, 0, 123, 51, 15, true, TextAnchor.MiddleLeft);
            profileAccount = Label(details, "", 79, 0, 111, 51, 15, true, TextAnchor.MiddleRight);
            if (sounds)
            {
                AudioSetting(pass, "Music", theme.music, () => sounds.MusicEnabled, sounds.SetMusic);
                AudioSetting(pass, "Sound effects", theme.effects, () => sounds.EffectsEnabled, sounds.SetEffects);
            }
            manage = Button(pass, "Manage Account", 0, 277, 312, 42, () => ManageAccount?.Invoke());
            logout = Button(pass, "Logout", 0, 335, 312, 42, () => Logout?.Invoke(), logoutTemplate);
            retryOnline = TextButton(profile, "Retry online services", 0, 568, 240, 36, () => RetryOnline?.Invoke(), out _);

            eventsPage = Page("Weekly events");
            Heading(eventsPage, "Weekly events");
            eventChallenge = BuildChallenge(eventsPage, 151, true, () =>
            {
                if (eventChallenge.CanClaim) Claim?.Invoke();
                else if (eventChallenge.CanRetry) RefreshEvent?.Invoke();
                else Navigate?.Invoke(BytePopTab.Play);
            });
            var explanation = RaisedCard(eventsPage, "How it works", 0, 400, 352, 189);
            CardStack(explanation);
            explanationGroup = explanation.gameObject.AddComponent<CanvasGroup>();
            FlowLabel(explanation, "How it works", 22, true, TextAnchor.MiddleLeft);
            explainGoal = ExplainerRow(explanation, theme.star);
            explainReward = ExplainerRow(explanation, theme.coin);
            explainEnd = ExplainerRow(explanation, theme.accountPerson);
            TextButton(eventsPage, "Back to Home", 0, 605, 220, 38, () => Navigate?.Invoke(BytePopTab.Home), out _);
        }

        public void Show(BytePopTab tab)
        {
            Current = tab;
            home.parent.gameObject.SetActive(tab == BytePopTab.Home);
            play.gameObject.SetActive(tab == BytePopTab.Play);
            game.SetBoardVisible(tab == BytePopTab.Play);
            shop.parent.gameObject.SetActive(tab == BytePopTab.Shop);
            profile.parent.gameObject.SetActive(tab == BytePopTab.Profile);
            eventsPage.parent.gameObject.SetActive(tab == BytePopTab.Events);
            for (int i = 0; i < tabs.Length; i++)
            {
                bool selected = (int)tab == i || (tab == BytePopTab.Events && i == 0);
                tabs[i].SetSelected(selected);
                tabSelections[i].enabled = selected;
            }
        }

        public void RenderPlayer(BytePopGame gameState, LoginController login)
        {
            string provider = login.Method == LoginMethod.DeviceId ? "Device ID" :
                login.Method == LoginMethod.Ags ? "AGS" : login.Method.ToString();
            playLevel.text = $"Level {gameState.State.level}";
            profileName.text = string.IsNullOrWhiteSpace(login.ProfileName)
                ? (login.Method == LoginMethod.DeviceId ? "Guest player" : "Byte player") : login.ProfileName;
            avatarView.Show(login.AvatarUrl);
            profileLevel.text = $"Level {gameState.State.level} · {provider}";
            profileAccount.text = provider;
            manage.SetBusy(login.AccountBusy);
            logout.SetBusy(login.Busy);
            retryOnline.gameObject.SetActive(login.OnlineServicesFailed);
        }

        public void RenderChallenge(BytePopProgressController progress)
        {
            var live = progress?.Sprint;
            // Keep a populated card visible during background refreshes.
            // A claim also clears the challenge until AGS confirms it.
            bool loading = live == null && (progress?.LoadingSprint == true || progress?.Claiming == true);
            homeChallenge.SetLoading(loading);
            eventChallenge.SetLoading(loading);
            SetVisible(explanationGroup, !loading);
            if (loading) return;

            var title = live?.Title ?? "Weekly challenge";
            var goal = live?.Goal ?? "Challenge details unavailable.";
            var reward = live?.RewardLabel;
            int target = live?.Target ?? 0;
            int value = live?.Progress ?? 0;
            bool claimed = live?.Claimed == true;
            bool ready = !claimed && live?.CanClaim == true;
            bool busy = progress?.Claiming == true;
            bool retry = live == null || progress?.SprintMessage != null;
            var metric = live?.Metric ?? ChallengeMetric.Unknown;
            bool gold = metric == ChallengeMetric.GoldPopped;
            bool rush = metric == ChallengeMetric.YellowPopped;
            var icon = gold ? theme.goldByte : rush ? theme.rushIcon : theme.star;
            // The icon follows the goal. Only an image in AGS for this event or goal replaces the default panel.
            var panel = live?.Panel ? live.Panel : theme.challengeBackplate;
            homeChallenge.SetArt(icon, panel);
            eventChallenge.SetArt(icon, panel);
            explainGoal.transform.parent.GetComponentInChildren<Image>(true).sprite = icon;
            explainGoal.text = goal;
            explainReward.text = string.IsNullOrEmpty(reward) ? "Claim the prize when you reach the goal." : $"Get {reward} as a reward.";
            explainEnd.text = SprintStatus.EndText(live?.EndsAt, DateTimeOffset.UtcNow);
            homeChallenge.Render(title, goal, reward, target, value, claimed, ready, false, false, false);
            eventChallenge.Render(title, progress?.SprintMessage ?? goal, reward, target, value, claimed, ready, busy, retry, true);
        }

        /// <summary>Hides a group without removing it from the layout, so nothing around it moves.</summary>
        private static void SetVisible(CanvasGroup group, bool visible)
        {
            group.alpha = visible ? 1 : 0;
            group.blocksRaycasts = visible;
        }

        public void SetShopLoading(bool loading) => shop.parent.gameObject.SetActive(Current == BytePopTab.Shop && !loading);

        private void ConfigureBoosterTray()
        {
            var tray = game.boosters;
            tray.help.gameObject.SetActive(false);
            var help = UnityEngine.Object.Instantiate(tray.shuffle, tray.transform);
            help.enabled = false;
            help.icon.sprite = theme.accountBook;
            help.caption.text = "How to Play";
            help.action.Clicked += () => HowToPlay?.Invoke();
            BoosterButtonView[] controls = { tray.hammer, tray.shuffle, help };
            Group<HorizontalLayoutGroup>(tray.transform, 0, ControlGap);
            foreach (var control in controls)
            {
                Size(control.transform, width: 0, flexWidth: 1, height: 63);
                Place(control.icon.rectTransform, 0, 8, 26, 26);
                Place(control.caption.rectTransform, 0, 37, 110, 18);
            }
        }

        private Text ExplainerRow(Transform parent, Sprite icon)
        {
            var row = Box(parent, "Instruction");
            Group<HorizontalLayoutGroup>(row, 0, ControlGap);
            Size(Icon(row, icon, 0, 0, 26).transform, width: 26, height: 26);
            var label = FlowLabel(row, "", 15, false, TextAnchor.MiddleLeft);
            Size(label.transform, width: 0, flexWidth: 1);
            return label;
        }

        public static string BuyLabel(ShopOffer offer, bool soldByStore, string storePrice) =>
            !soldByStore ? $"Buy · {offer.DiscountedPrice:N0} coins" :
            string.IsNullOrEmpty(storePrice) ? "Store unavailable" : $"Buy for {storePrice}";

        public void RenderShop(BytePopCommerce commerce, NativeCoinPurchase native, INativeBundlePurchase bundles = null)
        {
            if (Current != BytePopTab.Shop) return;
            var offers = commerce?.Offers;
            var featured = commerce?.Featured;
            // The full-screen loader blocks input during a purchase, so the buttons keep their normal look.
            bool canBuy = commerce?.CanBuy == true || commerce?.Buying == true;
            bool soldByStore = featured != null && bundles?.Sells(featured.Sku) == true;
            string featuredLabel = featured == null ? null : BuyLabel(featured, soldByStore, soldByStore ? bundles.Price(featured.Sku) : null);
            bool featuredCanBuy = soldByStore ? bundles.CanBuy(featured.Sku) || bundles.Busy : canBuy;
            string nativePrice = native?.Price;
            string nativeQuantity = native?.Quantity;
            bool nativeCanBuy = native?.CanBuy == true || native?.Busy == true;
            string message = offers == null ? "Shop unavailable" : "";
            if (shownOffers == offers && shownFeatured == featured && shownCanBuy == canBuy &&
                shownFeaturedLabel == featuredLabel && shownFeaturedCanBuy == featuredCanBuy && shownNativePrice == nativePrice &&
                shownNativeQuantity == nativeQuantity && shownNativeCanBuy == nativeCanBuy && shownShopMessage == message) return;
            shownOffers = offers;
            shownFeatured = featured;
            shownCanBuy = canBuy;
            shownFeaturedLabel = featuredLabel;
            shownFeaturedCanBuy = featuredCanBuy;
            shownNativePrice = nativePrice;
            shownNativeQuantity = nativeQuantity;
            shownNativeCanBuy = nativeCanBuy;
            shownShopMessage = message;
            foreach (Transform row in shopItems)
            {
                row.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(row.gameObject);
            }

            if (!string.IsNullOrEmpty(message))
            {
                var status = RaisedCard(shopItems, message, 0, 0, 352, 115);
                CardStack(status);
                FlowLabel(status, message, 18, true);
                Button(status, "Retry", 0, 56, 180, 43, () => Navigate?.Invoke(BytePopTab.Shop));
            }
            if (featured != null)
            {
                FeaturedCard(featured.ThumbnailUrl, theme.itemPlaceholder, featured.Title, featured.Description,
                    featuredLabel, featuredCanBuy, () => BuyOffer?.Invoke(featured));
            }
            if (!string.IsNullOrEmpty(nativePrice))
            {
                // The store product has no AGS image. The coin art is its picture.
                FeaturedCard(null, theme.coinBundleArt, "Coin Bundle", nativeQuantity,
                    $"Buy for {nativePrice}", nativeCanBuy, () => BuyNative?.Invoke());
            }
            string section = null;
            foreach (var offer in offers ?? Array.Empty<ShopOffer>())
            {
                if (offer.SectionId != section && !string.IsNullOrEmpty(offer.SectionTitle) &&
                    offer.SectionTitle != commerce.StoreTitle && offer.SectionTitle != "Byte Pop Shop")
                {
                    FlowLabel(shopItems, offer.SectionTitle, 16, true, TextAnchor.MiddleLeft);
                }
                section = offer.SectionId;
                OfferRow(offer.Title, offer.Description, offer.DiscountedPrice, offer.ThumbnailUrl,
                    theme.itemPlaceholder, canBuy && offer.Purchasable, () => BuyOffer?.Invoke(offer));
            }
            if (offers?.Length == 0 && featured == null && string.IsNullOrEmpty(nativePrice))
            {
                var status = RaisedCard(shopItems, "Empty shop", 0, 0, 352, 74);
                CardStack(status);
                FlowLabel(status, "No offers available.", 16);
            }
        }

        private void FeaturedCard(string thumbnailUrl, Sprite fallback, string title, string description, string buy, bool enabled, Action action)
        {
            var card = RaisedCard(shopItems, "Featured offer", 0, 0, 352, 186);
            CardStack(card);
            var body = Box(card, "Offer details");
            Group<HorizontalLayoutGroup>(body, 0, ControlGap);
            var art = Box(body, "Bundle art");
            Size(art, width: 90, height: 90);
            var bundle = Icon(art, fallback, 0, 0, 90);
            ShopIcon.Bind(bundle, thumbnailUrl, fallback, theme.ink);
            var copy = Box(body, "Description");
            Group<VerticalLayoutGroup>(copy, 0, ControlGap);
            Size(copy, width: 0, flexWidth: 1);
            FlowLabel(copy, title, 22, true);
            FlowLabel(copy, description, 15);
            Button(card, buy, 0, 0, 0, 42, action).SetBusy(!enabled);
        }

        private void OfferRow(string title, string description, int price, string url, Sprite fallback, bool enabled, Action action)
        {
            var card = RaisedCard(shopItems, "Shop item panel", 0, 0, 0, 0);
            CardStack(card);
            var row = UnityEngine.Object.Instantiate(rowTemplate, card);
            row.GetComponent<Image>().enabled = false;
            var element = row.GetComponent<LayoutElement>();
            if (element) element.enabled = false;
            Group<HorizontalLayoutGroup>(row.transform, 0, ControlGap);
            Size(row.icon.transform, width: 38, height: 38);
            var copy = Box(row.transform, "Item details");
            Group<VerticalLayoutGroup>(copy, 0, ControlGap);
            Size(copy, width: 0, flexWidth: 1);
            row.title.transform.SetParent(copy, false);
            row.description.transform.SetParent(copy, false);
            var purchase = Box(row.transform, "Purchase");
            Group<VerticalLayoutGroup>(purchase, 0, ControlGap);
            Size(purchase, flexWidth: 0);
            var priceLine = Box(purchase, "Price line");
            var prices = Group<HorizontalLayoutGroup>(priceLine, 0, ControlGap);
            prices.childAlignment = TextAnchor.MiddleRight;
            row.price.transform.SetParent(priceLine, false);
            var coin = row.transform.Find("Price coin");
            coin.SetParent(priceLine, false);
            Size(coin, width: 18, height: 18);
            row.title.supportRichText = row.description.supportRichText = false;
            row.title.font = row.price.font = theme.displayFont;
            row.title.fontStyle = row.price.fontStyle = FontStyle.Normal;
            row.title.color = row.price.color = theme.ink;
            row.title.text = title;
            row.description.text = description;
            row.price.text = price.ToString("N0");
            ShopIcon.Bind(row.icon, url, fallback, theme.ink);
            var buy = Button(purchase, "Buy", 0, 0, 92, 42, action);
            Size(buy.transform, width: 92, height: 42);
            buy.SetBusy(!enabled);
            row.gameObject.SetActive(true);
        }

        private ChallengeCard BuildChallenge(Transform page, int y, bool details, Action action)
        {
            int height = details ? 230 : 214;
            RectTransform card;
            Image surface = null;
            if (theme.challengeBackplate)
            {
                card = Rect(page, "Weekly challenge card", 0, y, 352, height);
                var backplate = Box(card, "Challenge artwork");
                backplate.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
                Stretch(backplate);
                surface = backplate.gameObject.AddComponent<Image>();
                surface.sprite = theme.challengeBackplate;
                surface.type = Image.Type.Sliced;
                // Draw the corner slice at the same 16-unit scale as the other cards.
                surface.pixelsPerUnitMultiplier = surface.sprite.border.x / Padding;
                surface.raycastTarget = false;
            }
            else
                card = RaisedCard(page, "Weekly challenge card", 0, y, 352, height, null, VioletShadow);
            var stack = CardStack(card);
            // Leave room for the button shadow and the lower rim of the artwork.
            stack.padding.bottom += ControlGap;
            var heading = Box(card, "Challenge heading");
            Group<HorizontalLayoutGroup>(heading, 0, ControlGap);
            var badge = Icon(heading, theme.star, -136, details ? 37 : 26, 40);
            Size(badge.transform, width: 40, height: 40);
            var title = FlowLabel(heading, "", 22, true, TextAnchor.MiddleLeft);
            Size(title.transform, width: 0, flexWidth: 1);
            var goal = FlowLabel(card, "", 15, true);
            var rewardRow = Box(card, "Reward");
            Size(rewardRow, height: 40);
            Group<HorizontalLayoutGroup>(rewardRow, 0, 0);
            var rewards = Card(rewardRow, "Reward pill", 0, 0, 226, 40, theme.providerButton);
            Size(rewards, width: 226, height: 40);
            rewards.GetComponent<Image>().color = new Color32(255, 246, 194, 255);
            // Centre the coin and its text together, whatever the length of the prize.
            Group<HorizontalLayoutGroup>(rewards, 0, ControlGap).padding = new RectOffset(Padding, Padding, 0, 0);
            Size(Icon(rewards, theme.coin, 0, 0, 26).transform, width: 26, height: 26);
            var reward = FlowLabel(rewards, "", 18, true);
            reward.resizeTextForBestFit = true;
            reward.resizeTextMinSize = 9;
            reward.resizeTextMaxSize = 18;
            var track = Card(card, "Progress track", 0, 0, 0, 28, theme.card);
            Size(track, height: 28);
            track.GetComponent<Image>().color = new Color32(247, 230, 255, 255);
            var fill = Card(track, "Progress fill", 0, 0, 0, 28, theme.switchOn);
            fill.anchorMin = Vector2.zero;
            fill.anchorMax = Vector2.up;
            fill.offsetMin = fill.offsetMax = Vector2.zero;
            var progress = Label(track, "Progress", 0, 0, 0, 28, 16, true);
            Stretch(progress.rectTransform);
            title.color = goal.color = Color.white;
            var button = Button(card, "", 0, height - 74, 312, 44, action);
            var spinner = Rect(card, "Challenge spinner", 0, 0, 46, 46);
            spinner.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            spinner.anchorMin = spinner.anchorMax = new Vector2(.5f, .5f);
            spinner.anchoredPosition = Vector2.zero;
            var ring = spinner.gameObject.AddComponent<LoadingSpinner>();
            ring.raycastTarget = false;
            // The spinner shows on the page background, because the card is invisible meanwhile.
            ring.color = Color.white;
            spinner.gameObject.AddComponent<CanvasGroup>().ignoreParentGroups = true;
            spinner.gameObject.SetActive(false);
            return new ChallengeCard(surface, badge, title, goal, rewardRow, reward, progress, fill, button, spinner);
        }

        private sealed class ChallengeCard
        {
            private readonly Text title, goal, reward, status;
            private readonly RectTransform rewardRow, fill;
            private readonly ButtonView action;
            private readonly RectTransform spinner;
            private readonly CanvasGroup group;
            public bool CanClaim { get; private set; }
            public bool CanRetry { get; private set; }
            private readonly Image surface, badge;

            public void SetArt(Sprite icon, Sprite panel)
            {
                if (icon) badge.sprite = icon;
                if (!surface || !panel) return;
                surface.sprite = panel;
                surface.pixelsPerUnitMultiplier = panel.border.x / Padding;
            }

            public ChallengeCard(Image surface, Image badge, Text title, Text goal, RectTransform rewardRow, Text reward, Text status,
                RectTransform fill, ButtonView action, RectTransform spinner)
            {
                this.surface = surface; this.badge = badge;
                this.rewardRow = rewardRow;
                this.title = title; this.goal = goal; this.reward = reward; this.status = status;
                this.fill = fill; this.action = action;
                this.spinner = spinner;
                group = spinner.parent.gameObject.AddComponent<CanvasGroup>();
            }

            public void SetLoading(bool loading)
            {
                if (spinner.gameObject.activeSelf == loading) return;
                // Without earlier content, take the height of a one-line goal with a reward. This text is never visible.
                if (loading && (!rewardRow.gameObject.activeSelf || goal.text.Length == 0))
                {
                    title.text = goal.text = reward.text = "Loading";
                    rewardRow.gameObject.SetActive(true);
                }
                SetVisible(group, !loading);
                spinner.gameObject.SetActive(loading);
            }
            public void Render(string name, string summary, string prize, int target, int value,
                bool claimed, bool ready, bool busy, bool retry, bool details)
            {
                title.text = name;
                goal.text = summary;
                rewardRow.gameObject.SetActive(!string.IsNullOrEmpty(prize));
                reward.text = prize;
                status.text = claimed ? "Claimed" : target > 0 ? $"{Math.Min(value, target)} / {target}" : "–";
                if (fill)
                {
                    fill.anchorMax = new Vector2(target <= 0 ? 0 : Mathf.Clamp01((float)value / target), 1);
                    fill.gameObject.SetActive(target > 0 && value > 0);
                }
                CanClaim = ready && !busy;
                CanRetry = retry && !busy;
                action.SetLabel(details ? (busy ? "Loading…" : ready ? "Claim" : retry ? "Retry" : "Play now") : "View event");
                action.SetBusy(busy);
            }
        }

        private RectTransform Page(string name, bool scrollable = true)
        {
            var viewport = Box(game.content, name);
            Stretch(viewport);
            viewport.offsetMax = new Vector2(0, -70);
            var body = viewport;
            if (scrollable)
            {
                viewport.gameObject.AddComponent<Image>().color = Color.clear;
                viewport.gameObject.AddComponent<RectMask2D>();
                body = Box(viewport, "Content");
                body.anchorMin = Vector2.up;
                body.anchorMax = Vector2.one;
                body.pivot = new Vector2(.5f, 1);
                body.sizeDelta = body.anchoredPosition = Vector2.zero;
                var scroll = viewport.gameObject.AddComponent<ScrollRect>();
                scroll.viewport = viewport;
                scroll.content = body;
                scroll.horizontal = false;
                scroll.scrollSensitivity = 24;
                scroll.movementType = ScrollRect.MovementType.Clamped;
                body.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            }
            Group<VerticalLayoutGroup>(body, Padding, SectionGap);
            return body;
        }

        private void Heading(RectTransform page, string title) =>
            FlowLabel(page, title, 28, true, TextAnchor.MiddleLeft);

        private RectTransform ProfileRow(Transform parent, string title, int height)
        {
            var row = Card(parent, title, 0, 0, 0, height, theme.providerButton);
            Size(row, height: height);
            return row;
        }

        private void AudioSetting(Transform parent, string title, Sprite icon, Func<bool> enabled, Action<bool> set)
        {
            var row = ProfileRow(parent, title, 48);
            var group = Group<HorizontalLayoutGroup>(row, 0, ControlGap);
            group.padding = new RectOffset(Padding, ControlGap, 0, 0);
            Size(Icon(row, icon, 0, 0, 24).transform, width: 24, height: 24);
            var caption = FlowLabel(row, title, 15, true, TextAnchor.MiddleLeft);
            Size(caption.transform, width: 0, flexWidth: 1);
            var toggle = Card(row, "Switch", 0, 0, 72, 32, theme.switchOn);
            Size(toggle, width: 72, height: 32);
            var knob = Icon(toggle, theme.knob, 0, 3, 26).rectTransform;
            knob.name = "Handle";
            var state = Label(toggle, "", 0, 0, 38, 32, 13, true);
            state.color = Color.white;
            var button = row.gameObject.AddComponent<Button>();
            button.targetGraphic = row.GetComponent<Image>();
            button.targetGraphic.raycastTarget = true;
            void Render()
            {
                bool on = enabled();
                toggle.GetComponent<Image>().sprite = on ? theme.switchOn : theme.switchOff;
                knob.anchoredPosition = new Vector2(on ? 20 : -20, -16);
                state.rectTransform.anchoredPosition = new Vector2(on ? -13 : 13, -16);
                state.text = on ? "On" : "Off";
            }
            button.onClick.AddListener(() =>
            {
                set(!enabled());
                sounds.Play(SoundEffect.Click);
            });
            sounds.SettingsApplied += Render;
            Render();
        }

        private RectTransform Shortcut(RectTransform page, string title, Action clicked)
        {
            var card = RaisedCard(page, title, 0, 0, 170, 139);
            Size(card, width: 0, flexWidth: 1, height: 139);
            var button = card.gameObject.AddComponent<Button>();
            var graphic = card.Find("Face").GetComponent<Image>();
            graphic.raycastTarget = true;
            button.targetGraphic = graphic;
            button.onClick.AddListener(() => clicked());
            card.gameObject.AddComponent<PressFeedback>();
            Label(card, title, 0, 62, 144, 30, 18, true);
            return card;
        }

        private RectTransform RaisedCard(Transform parent, string name, float x, float y, float width, float height,
            Sprite sprite = null, Color? depth = null)
        {
            // Keep the sprite on an ignored child so its native size never sets the row height.
            var card = Rect(parent, name, x, y, width, height);
            var face = Card(card, "Face", 0, 0, width, height, sprite);
            face.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            Stretch(face);
            if (depth.HasValue) face.GetComponent<Image>().color = depth.Value;
            return card;
        }

        private Button TextButton(Transform parent, string title, float x, float y, float width, float height,
            Action action, out Text label)
        {
            var rect = Rect(parent, title, x, y, width, height);
            var surface = rect.gameObject.AddComponent<Image>();
            surface.color = Color.clear;
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = surface;
            button.onClick.AddListener(() => action());
            rect.gameObject.AddComponent<PressFeedback>();
            label = Label(rect, title, 0, 0, width, height, 16, true);
            Size(rect, height: height);
            return button;
        }

        private RectTransform Card(Transform parent, string name, float x, float y, float width, float height, Sprite sprite = null)
        {
            var rect = Rect(parent, name, x, y, width, height);
            var image = rect.gameObject.AddComponent<Image>();
            image.sprite = sprite ? sprite : theme.panel;
            image.raycastTarget = false;
            var corners = rect.gameObject.AddComponent<RoundedImageView>();
            if (image.sprite.border.x > 0) corners.sourceRadius = image.sprite.border.x;
            corners.radius = height > 0 ? Mathf.Min(16, height * .5f) : 16;
            corners.Apply();
            return rect;
        }

        private ButtonView Button(Transform parent, string title, float x, float y, float width, float height,
            Action clicked, ButtonView template = null)
        {
            var button = UnityEngine.Object.Instantiate(template ? template : buttonTemplate, parent);
            Place((RectTransform)button.transform, x, y, width, height);
            Size(button.transform, height: height);
            button.label.fontSize = 18;
            button.SetLabel(title);
            button.Clicked += clicked;
            button.gameObject.SetActive(true);
            return button;
        }

        private Text FlowLabel(Transform parent, string value, int size, bool bold = false, TextAnchor align = TextAnchor.MiddleCenter) =>
            Label(parent, value, 0, 0, 0, 0, size, bold, align);

        private Text Label(Transform parent, string value, float x, float y, float width, float height,
            int size, bool bold = false, TextAnchor align = TextAnchor.MiddleCenter)
        {
            var label = Rect(parent, "Label", x, y, width, height).gameObject.AddComponent<Text>();
            label.font = bold ? theme.displayFont : theme.font;
            label.fontSize = size;
            label.fontStyle = FontStyle.Normal;
            label.color = theme.ink;
            label.alignment = align;
            label.supportRichText = label.raycastTarget = false;
            label.text = value;
            return label;
        }

        private Image Icon(Transform parent, Sprite sprite, float x, float y, float size)
        {
            var icon = Rect(parent, "Icon", x, y, size, size).gameObject.AddComponent<Image>();
            icon.sprite = sprite;
            icon.preserveAspect = true;
            icon.raycastTarget = false;
            return icon;
        }

        private static VerticalLayoutGroup CardStack(RectTransform card)
        {
            var stack = Group<VerticalLayoutGroup>(card, Padding, ControlGap);
            if (card.Find("Face")) stack.padding.bottom += RaisedCardDepth;
            return stack;
        }

        private static RectTransform Box(Transform parent, string name) => Rect(parent, name, 0, 0, 0, 0);

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        private static T Group<T>(Transform parent, int padding, int spacing) where T : HorizontalOrVerticalLayoutGroup
        {
            var group = parent.gameObject.AddComponent<T>();
            group.padding = new RectOffset(padding, padding, padding, padding);
            group.spacing = spacing;
            group.childControlWidth = group.childControlHeight = true;
            group.childForceExpandWidth = group is VerticalLayoutGroup;
            group.childForceExpandHeight = false;
            group.childAlignment = group is VerticalLayoutGroup ? TextAnchor.UpperCenter : TextAnchor.MiddleCenter;
            return group;
        }

        private static void Size(Transform child, float width = -1, float height = -1, float flexWidth = -1, float flexHeight = -1)
        {
            if (!child.TryGetComponent<LayoutElement>(out var size)) size = child.gameObject.AddComponent<LayoutElement>();
            size.minWidth = size.preferredWidth = width;
            size.minHeight = size.preferredHeight = height;
            size.flexibleWidth = flexWidth;
            size.flexibleHeight = flexHeight;
        }

        private static RectTransform Rect(Transform parent, string name, float x, float y, float width, float height)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            Place(rect, x, y, width, height);
            return rect;
        }

        private static void Place(RectTransform rect, float x, float y, float width, float height)
        {
            rect.anchorMin = rect.anchorMax = new Vector2(.5f, 1);
            rect.pivot = new Vector2(.5f, .5f);
            rect.anchoredPosition = new Vector2(x, -y - height * .5f);
            rect.sizeDelta = new Vector2(width, height);
        }
    }
}

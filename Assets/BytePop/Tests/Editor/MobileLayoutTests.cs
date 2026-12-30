using System;
using NUnit.Framework;
using BytePop.AGS.Engagement;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BytePop.Tests
{
    public sealed class MobileLayoutTests
    {
        [Test]
        public void ChallengeArtworkIsWiredToBothBoardAndTheme()
        {
            var theme = AssetDatabase.LoadAssetAtPath<BytePopTheme>("Assets/BytePop/UI/BytePopTheme.asset");
            var board = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/BytePop/Prefabs/Gameplay/GameplayBoard.prefab").GetComponent<BoardView>();
            Assert.That(board.goldBody.name, Is.EqualTo("byte-gold"));
            Assert.That(board.glint.name, Is.EqualTo("gold-glint"));
            Assert.That(theme.goldByte, Is.SameAs(board.goldBody));
            Assert.That(theme.rushIcon.name, Is.EqualTo("rush-icon"));
            Assert.That(theme.challengeBackplate.border.x, Is.Positive);
        }

        [Test]
        public void BothWeeklyCardsUseTheDefaultPanelAndTheGoalsIcon()
        {
            var root = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/BytePop/Prefabs/App/AppRoot.prefab"));
            try
            {
                var app = root.GetComponent<ApplicationFlow>();
                app.session.Initialize(new LocalSave(System.IO.Path.Combine(Application.temporaryCachePath,
                    Guid.NewGuid() + ".json")), 42);
                var pages = new MobilePages(app.gameplay, app.theme, app.primaryButtonTemplate,
                    app.logoutButtonTemplate, app.shopItemTemplate);
                using var progress = new BytePopProgressController(app, app.session, null, null, "preview");
                var cards = Array.FindAll(root.GetComponentsInChildren<UnityEngine.UI.Image>(true),
                    image => image.name == "Challenge artwork");
                Assert.That(cards, Has.Length.EqualTo(2));
                void Check(ChallengeMetric metric, Sprite icon)
                {
                    var sprint = new SprintStatus { Metric = metric, Title = "Weekly", Goal = "Collect", Target = 3 };
                    typeof(BytePopProgressController).GetProperty(nameof(BytePopProgressController.Sprint)).SetValue(progress, sprint);
                    pages.RenderChallenge(progress);
                    foreach (var card in cards)
                    {
                        Assert.That(card.sprite, Is.SameAs(app.theme.challengeBackplate));
                        var images = card.transform.parent.Find("Challenge heading").GetComponentsInChildren<UnityEngine.UI.Image>(true);
                        Assert.That(Array.Exists(images, image => image.sprite == icon), Is.True);
                    }
                }
                Check(ChallengeMetric.YellowPopped, app.theme.rushIcon);
                Check(ChallengeMetric.GoldPopped, app.theme.goldByte);
                Check(ChallengeMetric.LevelsCompleted, app.theme.star);
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void LoadingChallengeShowsOnlyASpinnerAndKeepsItsHeight()
        {
            var root = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/BytePop/Prefabs/App/AppRoot.prefab"));
            try
            {
                var app = root.GetComponent<ApplicationFlow>();
                app.session.Initialize(new LocalSave(System.IO.Path.Combine(Application.temporaryCachePath,
                    Guid.NewGuid() + ".json")), 42);
                var pages = new MobilePages(app.gameplay, app.theme, app.primaryButtonTemplate,
                    app.logoutButtonTemplate, app.shopItemTemplate);
                using var progress = new BytePopProgressController(app, app.session, null, null, "preview");
                var all = root.GetComponentsInChildren<RectTransform>(true);
                var cards = Array.FindAll(all, item => item.name == "Weekly challenge card");
                var spinners = Array.FindAll(all, item => item.name == "Challenge spinner");
                // The box and its title share a name; only the box is a hidden group.
                var boxes = Array.FindAll(all, item => item.name == "How it works" && item.GetComponent<CanvasGroup>());
                Assert.That((cards.Length, spinners.Length, boxes.Length), Is.EqualTo((2, 2, 1)));
                var hidden = new[] { cards[0], cards[1], boxes[0] };

                void Set(string property, object value) =>
                    typeof(BytePopProgressController).GetProperty(property).SetValue(progress, value);
                float[] Heights()
                {
                    foreach (var item in hidden)
                        for (var page = item; page; page = page.parent as RectTransform)
                            page.gameObject.SetActive(true);
                    Canvas.ForceUpdateCanvases();
                    return Array.ConvertAll(hidden, item =>
                    {
                        item.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, 352);
                        UnityEngine.UI.LayoutRebuilder.ForceRebuildLayoutImmediate(item);
                        return UnityEngine.UI.LayoutUtility.GetPreferredHeight(item);
                    });
                }
                void Check(bool loading)
                {
                    pages.RenderChallenge(progress);
                    foreach (var item in hidden)
                    {
                        var group = item.GetComponent<CanvasGroup>();
                        Assert.That(group.alpha, Is.EqualTo(loading ? 0 : 1));
                        Assert.That(group.blocksRaycasts, Is.EqualTo(!loading));
                    }
                    foreach (var spinner in spinners)
                    {
                        Assert.That(spinner.gameObject.activeSelf, Is.EqualTo(loading));
                        Assert.That(spinner.GetComponent<CanvasGroup>().ignoreParentGroups, Is.True);
                    }
                }

                // Sign-in draws the page once before the first read starts.
                Check(false);
                Set("LoadingSprint", true);
                Check(true);
                var reserved = Heights();
                Assert.That(reserved, Has.All.GreaterThan(100));

                void Arrive(string title, string goal, string reward, ChallengeMetric metric, Sprite art, Sprite own = null)
                {
                    Set("Sprint", new SprintStatus { Title = title, Goal = goal, RewardLabel = reward, Metric = metric, Panel = own,
                        Target = 15, Progress = 15, RewardIds = new[] { "reward" }, EndsAt = DateTimeOffset.UtcNow.AddDays(5.5) });
                    Check(false);
                    Assert.That(Heights(), Is.EqualTo(reserved).Within(.01f), title);
                    foreach (var card in cards)
                        Assert.That(card.Find("Challenge artwork").GetComponent<UnityEngine.UI.Image>().sprite, Is.SameAs(art));
                }
                // The read is still running here, as in a background refresh: the card stays visible.
                Arrive("Byte Sprint", "Complete 3 levels this week", "50 coins", ChallengeMetric.LevelsCompleted, app.theme.challengeBackplate);
                Arrive("Color Rush", "Collect 20 yellow Bytes", "100 coins", ChallengeMetric.YellowPopped, app.theme.challengeBackplate);
                Arrive("Golden Bytes", "Collect 15 gold Bytes", "150 coins", ChallengeMetric.GoldPopped, app.theme.challengeBackplate);
                // An event's own panel from AGS replaces the default one, which comes back without it.
                var texture = new Texture2D(EventPanel.Width, EventPanel.Height);
                var own = EventPanel.ToPanel(texture);
                try
                {
                    Arrive("Golden Bytes", "Collect 15 gold Bytes", "150 coins", ChallengeMetric.GoldPopped, own, own);
                    Arrive("Golden Bytes", "Collect 15 gold Bytes", "150 coins", ChallengeMetric.GoldPopped, app.theme.challengeBackplate);
                }
                finally { Object.DestroyImmediate(own); Object.DestroyImmediate(texture); }

                // A claim clears the challenge until AGS confirms it, without a sprint read in progress.
                Set("LoadingSprint", false);
                var claim = (SprintClaim)typeof(BytePopProgressController).GetField("claim",
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(progress);
                Assert.That(claim.TryStart(progress.Sprint), Is.True);
                Set("Sprint", null);
                Check(true);
                Assert.That(Heights(), Is.EqualTo(reserved).Within(.01f));
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void PrefabTextUsesTheThemeFontFamily()
        {
            var theme = AssetDatabase.LoadAssetAtPath<BytePopTheme>("Assets/BytePop/UI/BytePopTheme.asset");
            Assert.That(theme.font, Is.Not.Null);
            Assert.That(theme.displayFont, Is.Not.Null);
            var fonts = new[] { theme.font, theme.displayFont };
            foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/BytePop/Prefabs" }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                foreach (var label in prefab.GetComponentsInChildren<UnityEngine.UI.Text>(true))
                    Assert.That(fonts, Does.Contain(label.font), $"{path} / {label.name}");
            }
        }

        [Test]
        public void GameTextOnlyUsesSymbolsTheFontHas()
        {
            // Fredoka has these. Anything else is drawn by the phone's own font, or is text saved with the wrong encoding.
            const string allowed = "\u00B7\u2013\u2014\u2026\u2019\u00D7";
            foreach (var folder in new[] {"AGS", "App", "Game", "UI"})
                foreach (var path in System.IO.Directory.GetFiles(System.IO.Path.Combine(Application.dataPath, "BytePop", folder),
                    "*.cs", System.IO.SearchOption.AllDirectories))
                {
                    var lines = System.IO.File.ReadAllLines(path);
                    for (int i = 0; i < lines.Length; i++)
                    {
                        if (lines[i].TrimStart().StartsWith("//"))
                            continue;
                        foreach (char c in lines[i])
                            Assert.That(c < 127 || allowed.IndexOf(c) >= 0, Is.True,
                                $"{System.IO.Path.GetFileName(path)}:{i + 1} has U+{(int)c:X4}");
                    }
                }
        }

        [Test]
        public void MainTabsAreOrderedAndKeepTheSameAttempt()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/BytePop/Prefabs/App/AppRoot.prefab");
            Assert.That(prefab, Is.Not.Null);
            var root = Object.Instantiate(prefab);
            try
            {
                var app = root.GetComponent<ApplicationFlow>();
                app.session.Initialize(new LocalSave(System.IO.Path.Combine(Application.temporaryCachePath,
                    Guid.NewGuid() + ".json")), 42);
                var game = app.gameplay;
                var pages = new MobilePages(game, app.theme, app.primaryButtonTemplate, app.logoutButtonTemplate, app.shopItemTemplate);
                game.Initialize(app.session);
                var navigation = game.navigation;
                MenuButtonView[] tabs = {navigation.play, navigation.events, navigation.shop, navigation.about};
                Assert.That(Array.ConvertAll(tabs, tab => tab.label.text), Is.EqualTo(new[] {"Home", "Play", "Shop", "Profile"}));
                var bar = (RectTransform)navigation.transform;
                game.gameObject.SetActive(true);
                UnityEngine.UI.LayoutRebuilder.ForceRebuildLayoutImmediate(bar);
                foreach (var tab in tabs)
                {
                    Assert.That(((RectTransform)tab.transform).rect.width, Is.EqualTo(bar.rect.width / 4).Within(.5f));
                    var highlight = (RectTransform)tab.transform.Find("Selected tab");
                    Assert.That(highlight.offsetMin, Is.EqualTo(new Vector2(8, 8)));
                    Assert.That(highlight.offsetMax, Is.EqualTo(new Vector2(-8, -8)));
                    Assert.That(highlight.rect.height, Is.GreaterThanOrEqualTo(50));
                }

                var state = app.session.Game.State;
                var tiles = (int[])state.grid.Clone();
                var moves = state.moves;
                foreach (var tab in new[] { BytePopTab.Home, BytePopTab.Play, BytePopTab.Shop, BytePopTab.Profile, BytePopTab.Events, BytePopTab.Play })
                {
                    pages.Show(tab);
                    Assert.That(game.board.gameObject.activeSelf, Is.EqualTo(tab == BytePopTab.Play));
                    Assert.That(app.session.Game.State, Is.SameAs(state));
                }
                Assert.That(state.grid, Is.EqualTo(tiles));
                Assert.That(state.moves, Is.EqualTo(moves));
                Assert.That(root.GetComponentsInChildren<Canvas>(true), Has.Length.EqualTo(1));
                Assert.That(root.GetComponentsInChildren<UnityEngine.EventSystems.EventSystem>(true), Has.Length.EqualTo(1));
            }
            finally { Object.DestroyImmediate(root); }
        }
    }
}

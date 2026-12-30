using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace BytePop.Tests
{
    /// <summary>What a shop icon shows while its image downloads, and afterwards. No test here uses the network.</summary>
    public sealed class ShopIconTests
    {
        private GameObject host;
        private Sprite placeholder;
        private Texture2D placeholderTexture;
        private string url;

        [SetUp]
        public void SetUp()
        {
            host = new GameObject("Shop icons", typeof(RectTransform));
            // An inactive icon does not start its download.
            host.SetActive(false);
            placeholderTexture = new Texture2D(2, 2);
            placeholder = Sprite.Create(placeholderTexture, new Rect(0, 0, 2, 2), Vector2.zero);
            url = "https://example.com/" + Guid.NewGuid() + ".png";
        }

        [TearDown]
        public void TearDown()
        {
            var shared = (Dictionary<string, Sprite>)typeof(ShopIcon)
                .GetField("Downloaded", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
            if (shared.TryGetValue(url, out var sprite) && sprite)
            {
                Object.DestroyImmediate(sprite.texture);
                Object.DestroyImmediate(sprite);
            }
            shared.Remove(url);
            Object.DestroyImmediate(host);
            Object.DestroyImmediate(placeholder);
            Object.DestroyImmediate(placeholderTexture);
        }

        private Image Bind(string address)
        {
            var item = new GameObject("Icon", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            item.transform.SetParent(host.transform, false);
            item.GetComponent<LayoutElement>().preferredHeight = 38;
            var icon = item.GetComponent<Image>();
            ShopIcon.Bind(icon, address, placeholder, Color.black);
            return icon;
        }

        private static void Finish(Image icon, Texture2D texture) =>
            typeof(ShopIcon).GetMethod("Finish", BindingFlags.NonPublic | BindingFlags.Instance)
                .Invoke(icon.GetComponent<ShopIcon>(), new object[] { texture });

        private static bool Spinning(Image icon)
        {
            var spinner = icon.GetComponentInChildren<LoadingSpinner>(true);
            return spinner && spinner.gameObject.activeSelf;
        }

        [Test]
        public void DownloadingIconShowsOnlyASpinnerAndKeepsItsSpace()
        {
            var icon = Bind(url);
            Assert.That(icon.enabled, Is.False);
            Assert.That(Spinning(icon), Is.True);
            Assert.That(icon.gameObject.activeSelf, Is.True);
            Assert.That(icon.GetComponent<LayoutElement>().enabled, Is.True);
            Assert.That(icon.GetComponent<LayoutElement>().preferredHeight, Is.EqualTo(38));
        }

        [Test]
        public void FailedDownloadShowsThePlaceholder()
        {
            var icon = Bind(url);
            Finish(icon, null);
            Assert.That(icon.enabled, Is.True);
            Assert.That(icon.sprite, Is.SameAs(placeholder));
            Assert.That(Spinning(icon), Is.False);
            Assert.That(Spinning(Bind(url)), Is.True, "A failed image is downloaded again.");
        }

        [TestCase(null)]
        [TestCase("")]
        public void ItemWithoutAnImageShowsThePlaceholderAtOnce(string missing)
        {
            var icon = Bind(missing);
            Assert.That(icon.enabled, Is.True);
            Assert.That(icon.sprite, Is.SameAs(placeholder));
            Assert.That(Spinning(icon), Is.False);
        }

        [Test]
        public void DownloadedImageIsSharedWithRebuiltCards()
        {
            var first = Bind(url);
            var texture = new Texture2D(4, 4);
            Finish(first, texture);
            Assert.That(first.enabled, Is.True);
            Assert.That(first.sprite.texture, Is.SameAs(texture));
            Assert.That(Spinning(first), Is.False);

            Object.DestroyImmediate(first.gameObject);
            var rebuilt = Bind(url);
            Assert.That(rebuilt.enabled, Is.True);
            Assert.That(rebuilt.sprite && rebuilt.sprite.texture == texture, Is.True);
            Assert.That(Spinning(rebuilt), Is.False);
        }
    }
}

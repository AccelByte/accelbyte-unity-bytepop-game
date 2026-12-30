using NUnit.Framework;
using BytePop.AGS;
using BytePop.AGS.Monetization;

namespace BytePop.Tests
{
    public sealed class NativeApplePurchaseTests
    {
        private static readonly ShopOffer Offer = new ShopOffer { Sku = "bytepop_starter_bundle", DiscountedPrice = 150 };

        [Test]
        public void AppleSellsBothLevelBundlesOrNone()
        {
            var config = BytePopDeployment.Current;
            // Empty after Tools/ags_setup, which leaves the bundles priced in coins.
            Assert.That(config.appleProducts, Is.Empty.Or.EquivalentTo(new[] { config.starterSku, config.advancedSku }));
        }

        [Test]
        public void ApplePurchasesAreOffOutsideIphone() =>
            Assert.That(NativeApplePurchase.Create(null, "0123456789abcdef0123456789abcdef"), Is.Null);

        [Test]
        public void BuyLabelNeverFallsBackToCoinsOnApple()
        {
            Assert.That(MobilePages.BuyLabel(Offer, false, null), Is.EqualTo("Buy · 150 coins"));
            Assert.That(MobilePages.BuyLabel(Offer, true, "$0.99"), Is.EqualTo("Buy for $0.99"));
            Assert.That(MobilePages.BuyLabel(Offer, true, null), Is.EqualTo("Store unavailable"));
        }
    }
}

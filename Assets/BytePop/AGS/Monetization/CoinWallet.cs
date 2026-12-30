using System;
using AccelByte.Core;

namespace BytePop.AGS.Monetization
{
    /// <summary>The player's balance of the game's virtual currency.</summary>
    public sealed class CoinWallet
    {
        private readonly ApiClient api;

        public CoinWallet(ApiClient api) => this.api = api;

        /// <summary>Calls back with the balance, or null when it could not be read.</summary>
        public void Read(Action<int?> done) =>
            api.GetWallet().GetWalletInfoByCurrencyCodeV2(BytePopDeployment.Current.currency,
                result => done(result.IsError ? (int?)null : result.Value.balance));
    }
}

#if UNITY_EDITOR
using System;
using System.Collections;
using UnityEngine.TestTools;

namespace AstralOath.Client.Tests
{
    public sealed class ShopCardProbe
    {
        [UnityTest]
        public IEnumerator RealCashCardsKeepSourceSizeAndReferenceGridPitch()
        {
            string original = Environment.GetEnvironmentVariable("ASTRAL_SHOP_CARD_PROBE");
            try
            {
                Environment.SetEnvironmentVariable("ASTRAL_SHOP_CARD_PROBE", "1");
                yield return new ShopCapture().RealShopAndWalletStatesRenderFromExplicitLocalQuotes();
            }
            finally { Environment.SetEnvironmentVariable("ASTRAL_SHOP_CARD_PROBE", original); }
        }
    }
}
#endif

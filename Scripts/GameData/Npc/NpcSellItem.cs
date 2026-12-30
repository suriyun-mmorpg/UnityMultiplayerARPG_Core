using UnityEngine;

namespace MultiplayerARPG
{
    [System.Serializable]
    public partial struct NpcSellItem
    {
        /// <summary>
        /// Selling item
        /// </summary>
        [Tooltip("Selling item")]
        public BaseItem item;
        /// <summary>
        /// Item level
        /// </summary>
        public int level;
        /// <summary>
        /// Amount of item
        /// </summary>
        public int amount;
        /// <summary>
        /// Require gold to buy item
        /// </summary>
        [Tooltip("Sell price in gold. If this is 0 and `sellPrices` is empty, the item's buy price is used")]
        public int sellPrice;
        /// <summary>
        /// Require currencies to buy item
        /// </summary>
        [Tooltip("Sell prices in custom currencies")]
        public CurrencyAmount[] sellPrices;

        /// <summary>
        /// Gold price the NPC sells this row for. A row without any price of its own uses the item's buy price.
        /// A row which is priced only in custom currencies stays free of gold.
        /// The item's price is read every time and never stored in `sellPrice`, so a data patch to the item reaches the shop.
        /// </summary>
        public int SellPrice
        {
            get
            {
                if (sellPrice > 0)
                    return sellPrice;
                if (item == null || (sellPrices != null && sellPrices.Length > 0))
                    return 0;
                return Mathf.Max(0, item.BuyPrice);
            }
        }
    }
}
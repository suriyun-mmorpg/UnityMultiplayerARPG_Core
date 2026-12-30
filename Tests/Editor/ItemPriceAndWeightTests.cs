using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace MultiplayerARPG.Tests
{
    public class ItemPriceAndWeightTests
    {
        private readonly List<Object> _assets = new List<Object>();
        private JunkItem _item;

        [SetUp]
        public void SetUp()
        {
            _item = CreateItem("test-price-weight-item");
            _item.Weight = 2f;
            _item.BuyPrice = 50;
        }

        [TearDown]
        public void TearDown()
        {
            foreach (Object asset in _assets)
            {
                if (asset is BaseItem item)
                    GameInstance.Items.Remove(item.DataId);
                Object.DestroyImmediate(asset);
            }
            _assets.Clear();
        }

        private JunkItem CreateItem(string id)
        {
            JunkItem item = ScriptableObject.CreateInstance<JunkItem>();
            item.Id = id;
            item.MaxStack = 100;
            GameInstance.Items[item.DataId] = item;
            _assets.Add(item);
            return item;
        }

        [Test]
        public void ShopRowWithoutPriceUsesItemBuyPrice()
        {
            NpcSellItem row = new NpcSellItem { item = _item, level = 1, amount = 1 };
            Assert.That(row.SellPrice, Is.EqualTo(50));
            _item.BuyPrice = 75;
            Assert.That(row.SellPrice, Is.EqualTo(75), "The item's price must be read every time");
            Assert.That(row.sellPrice, Is.Zero, "The item's price must not be stored in the row");
        }

        [Test]
        public void ShopRowOwnPriceWinsOverItemBuyPrice()
        {
            Assert.That(new NpcSellItem { item = _item, sellPrice = 10 }.SellPrice, Is.EqualTo(10));
        }

        [Test]
        public void ShopRowPricedInCustomCurrencyDoesNotChargeGold()
        {
            NpcSellItem row = new NpcSellItem { item = _item, sellPrices = new[] { new CurrencyAmount { amount = 5 } } };
            Assert.That(row.SellPrice, Is.Zero);
        }

        [Test]
        public void ShopRowWithoutAnyPriceIsFree()
        {
            _item.BuyPrice = 0;
            Assert.That(new NpcSellItem { item = _item, sellPrices = new CurrencyAmount[0] }.SellPrice, Is.Zero);
            Assert.That(new NpcSellItem().SellPrice, Is.Zero);
        }

        [Test]
        public void StackWeightIsPerUnitByDefault()
        {
            Assert.That(_item.WeightPerStack, Is.False);
            Assert.That(_item.GetStackWeight(10), Is.EqualTo(20f));
            Assert.That(_item.GetStackWeight(0), Is.Zero);
        }

        [Test]
        public void StackWeightPerStackIgnoresAmount()
        {
            _item.WeightPerStack = true;
            Assert.That(_item.GetStackWeight(1), Is.EqualTo(2f));
            Assert.That(_item.GetStackWeight(10), Is.EqualTo(2f));
            Assert.That(_item.GetStackWeight(0), Is.Zero);
        }

        [Test]
        public void TotalItemWeightCountsPerStackItemsOncePerStack()
        {
            JunkItem perStack = CreateItem("test-price-weight-per-stack-item");
            perStack.Weight = 3f;
            perStack.WeightPerStack = true;
            List<CharacterItem> items = new List<CharacterItem>
            {
                CharacterItem.Create(_item, 1, 10),
                CharacterItem.Create(perStack, 1, 40),
                CharacterItem.Create(perStack, 1, 5),
            };
            Assert.That(items.GetTotalItemWeight(), Is.EqualTo(26f));
        }
    }
}

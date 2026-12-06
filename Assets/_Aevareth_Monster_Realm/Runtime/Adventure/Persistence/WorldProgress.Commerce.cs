using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace Aevareth.Adventure
{
    public sealed partial class WorldProgress
    {
        private readonly Dictionary<string,int> _inventory = new Dictionary<string,int>(StringComparer.Ordinal);
        private readonly Dictionary<string,string> _commerceTransactions = new Dictionary<string,string>(StringComparer.Ordinal);
        private readonly HashSet<string> _commerceClaims = new HashSet<string>(StringComparer.Ordinal);
        private IReadOnlyDictionary<string,int> _inventoryView;
        internal ItemBattleCheckpoint PendingItemBattle { get; set; }
        public IReadOnlyDictionary<string,int> Inventory => _inventoryView ?? (_inventoryView = new ReadOnlyDictionary<string,int>(_inventory));
        public int GetItemCount(string id) => !string.IsNullOrEmpty(id) && _inventory.TryGetValue(id,out int count) ? count : 0;

        private void InitializeCommerce(IEnumerable<KeyValuePair<string,int>> items,
            IEnumerable<KeyValuePair<string,string>> transactions, IEnumerable<string> claims, ItemBattleCheckpoint battle)
        {
            if(items != null)
            {
                // Retired Greater Prisms are folded into the ordinary Prism of their element; the next save writes the result.
                var converted = new Dictionary<string,long>(StringComparer.Ordinal);
                foreach(var item in items)
                {
                    if (ItemIds.IsRetiredEvolutionRelic(item.Key)) continue;
                    string replacement = ItemIds.ReplacementForRetired(item.Key);
                    if(replacement == null) _inventory.Add(item.Key,item.Value);
                    else converted[replacement] = (converted.TryGetValue(replacement,out long sum) ? sum : 0) + Math.Max(0,item.Value);
                }
                foreach(var pair in converted)
                    _inventory[pair.Key] = (int)Math.Min(int.MaxValue,(long)GetItemCount(pair.Key) + pair.Value);
            }
            if(transactions != null) foreach(var transaction in transactions) _commerceTransactions.Add(transaction.Key,transaction.Value);
            if(claims != null) foreach(var claim in claims) _commerceClaims.Add(claim);
            PendingItemBattle = battle?.Copy();
        }
        internal bool ChangeItem(string id,int delta)
        {
            long count=(long)GetItemCount(id)+delta;
            if(count<0 || count>int.MaxValue) return false;
            _inventory[id]=(int)count;return true;
        }
        internal void AddCoins(int amount){Coins=(int)Math.Min(int.MaxValue,(long)Coins+Math.Max(0,amount));}
        internal void AddCrystals(int amount){Crystals=(int)Math.Min(int.MaxValue,(long)Crystals+Math.Max(0,amount));}
        internal bool ClaimCommerce(string claim){return _commerceClaims.Add(claim);}
        internal bool HasCommerceClaim(string claim)=>_commerceClaims.Contains(claim);
        internal bool SpendCoins(long price)
        {
            if(price<=0 || price>Coins) return false;
            Coins-=(int)price;return true;
        }
        internal bool SpendCrystals(long price)
        {
            if(price<=0 || price>Crystals) return false;
            Crystals-=(int)price;return true;
        }
        internal bool FindCommerceReceipt(string id,out string operation) => _commerceTransactions.TryGetValue(id,out operation);
        internal void RecordCommerceReceipt(string id,string operation) => _commerceTransactions.Add(id,operation);
        internal IEnumerable<KeyValuePair<string,string>> CommerceTransactions => _commerceTransactions;
        internal IEnumerable<string> CommerceClaims => _commerceClaims;
        internal int CommerceTransactionCount => _commerceTransactions.Count;
        internal int CommerceClaimCount => _commerceClaims.Count;

        private void GrantNodeCommerceReward(MapDefinition map, MapNodeDefinition node, ItemGrant[] treasureItems, string companionPrism)
        {
            if(node.Trigger==NodeTrigger.Treasure)
            {
                string source="treasure:"+NodeKey(map.Id,node.Id);
                if(_commerceClaims.Contains(source))return;
                if(!node.HasValidTreasureRewards(CommerceCatalog.Load()))throw new InvalidOperationException("This chest has invalid reward configuration.");
                foreach(var reward in treasureItems ?? node.ChestItems)GrantRewardItem(reward.ItemId,reward.Count);
                if (!string.IsNullOrEmpty(companionPrism)) GrantRewardItem(companionPrism, 1);
                _commerceClaims.Add(source);
            }
            else if(node.Trigger==NodeTrigger.Boss) GrantCommerceReward("guardian:"+NodeKey(map.Id,node.Id),ItemIds.Prism(map.Element),GameBalance.Current.GuardianPrismReward);
        }
        private void GrantCommerceReward(string source,string item,int count)
        {
            if(_commerceClaims.Contains(source)) return;
            GrantRewardItem(item,count);
            _commerceClaims.Add(source);
        }
        /// <summary>Positive rewards never strand committed gameplay when a stack is full.</summary>
        internal void GrantRewardItem(string item,int quantity)
        {
            if(string.IsNullOrWhiteSpace(item))throw new ArgumentException("A reward needs an item identity.",nameof(item));
            if(quantity<=0)return;
            // Rewards respect the bag limit; what does not fit is converted to coins at the item's price, as before.
            int room=Math.Max(0,Math.Min(int.MaxValue,GameBalance.Current.MaxItemStack)-GetItemCount(item));
            int accepted=Math.Min(quantity,room);
            if(accepted>0)ChangeItem(item,accepted);
            int overflow=quantity-accepted;
            if(overflow>0)AddCoins((int)Math.Min(int.MaxValue,(long)overflow*RewardCoinValue(item)));
        }
        private static int RewardCoinValue(string item)
        {
            var catalog=CommerceCatalog.Load();
            var configured=catalog!=null&&catalog.IsValid?catalog.FindItem(item):null;
            if(configured!=null&&configured.IsValid)return configured.Price;
            // These retained rewards also work before the updated resource is authored.
            if(item==ItemIds.VitalDraught)return 20;
            if(item==ItemIds.EmpowerTonic||item==ItemIds.WeakeningVial)return 30;
            foreach(var element in Elements.All)if(item==ItemIds.Prism(element))return GameBalance.Current.PrismPrice;
            return 0;
        }
        private void GrantCommerceStoryReward(string flag)
        {
            if(flag!="lanterns-beacon-restored" || HasStoryFlag(flag)) return;
            const string source="quest:lanterns-beacon-restored";
            if(_commerceClaims.Contains(source)) return;
            GrantRewardItem(ItemIds.EmpowerTonic,GameBalance.Current.LanternTonicReward);
            GrantRewardItem(ItemIds.WeakeningVial,GameBalance.Current.LanternVialReward);
            AddCrystals(GameBalance.Current.LanternCrystalReward);
            _commerceClaims.Add(source);
        }
    }
}

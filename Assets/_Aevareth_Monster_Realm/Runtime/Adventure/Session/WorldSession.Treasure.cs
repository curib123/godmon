using System;
using System.Collections.Generic;

namespace Aevareth.Adventure
{
    public sealed partial class WorldSession
    {
        internal MonsterDefinition TrailCacheCompanion(MapDefinition map, MapNodeDefinition node) =>
            node.Trigger == NodeTrigger.Treasure && node.CompanionPrismFind && !IsEndlessSlot(map, node)
                ? GetActiveMonster(_recoveryStarter, _recoveryCatalog) : null;

        private void CompleteConfiguredNode(WorldProgress updated, MapDefinition map, MapNodeDefinition node)
        {
            var table = node.RandomTreasureRewards;
            bool endless = IsEndlessSlot(map, node) && node.Trigger == NodeTrigger.Treasure;
            if (endless && IsGameplayLocationCompleted(updated, map, node)) return;
            if (endless && table == null)
            {
                CompleteEndlessSlot(updated, map, node);
                return;
            }
            var companion = TrailCacheCompanion(map, node);
            string companionPrism = companion != null ? ItemIds.Prism(companion.Element) : null;
            // A regenerated postgame slot is judged by its own slot, never by the campaign's lifetime completion.
            if (node.Trigger != NodeTrigger.Treasure || table == null || !endless && updated.HasCompleted(map.Id, node.Id))
            {
                updated.Complete(map, node, companionPrism: companionPrism);
                return;
            }
            // The existing persisted campaign seed and stable node key make retries/reloads identical.
            // Rolling never changes shared RNG state or adds another save document/claim authority.
            int seed = endless ? EndlessSeed(map, node, "treasure") :
                SkillLearning.Seed(updated.SkillSeed, "treasure:" + WorldProgress.NodeKey(map.Id, node.Id));
            var random = new Random(seed);
            int coins = random.Next(table.MinimumCoins, table.MaximumCoins + 1);
            int crystals = random.Next(table.MinimumCrystals, table.MaximumCrystals + 1);
            int totalWeight = 0;
            foreach (var entry in table.Entries) totalWeight += entry.Weight;
            var grants = new List<ItemGrant>(table.ItemRolls);
            for (int roll = 0; roll < table.ItemRolls; roll++)
            {
                int ticket = random.Next(totalWeight);
                foreach (var entry in table.Entries)
                {
                    ticket -= entry.Weight;
                    if (ticket >= 0) continue;
                    string item = entry.ResolveItem(map.Element);
                    int count = random.Next(entry.MinimumCount, entry.MaximumCount + 1);
                    var existing = grants.Find(grant => grant.ItemId == item);
                    if (existing != null) existing.Count += count;
                    else grants.Add(new ItemGrant { ItemId = item, Count = count });
                    break;
                }
            }
            if (endless) CompleteEndlessSlot(updated, map, node, coins, grants.ToArray(), crystals);
            else updated.Complete(map, node, coins, grants.ToArray(), crystals, companionPrism);
        }
    }
}

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace Aevareth.Adventure
{
    public enum WildOutcome { Available, Defeated, Captured, PreviouslyResolved }

    /// <summary>Persistent region progress, independent of character creation.</summary>
    public sealed partial class WorldProgress
    {
        private readonly List<string> _completedNodes;
        private readonly List<string> _storyFlags;
        private readonly List<string> _capturedMonsterIds;
        private readonly List<string> _equippedMonsterIds;
        private readonly List<string> _seenMonsterIds;
        private readonly Dictionary<string, string> _currentNodes;
        private readonly Dictionary<string, int> _monsterExperience;
        private readonly Dictionary<string, NodeFacing> _facings;
        private readonly List<string> _depletedWildNodes;
        internal readonly Dictionary<string, PendingMonsterProgression> PendingProgression =
            new Dictionary<string, PendingMonsterProgression>(StringComparer.Ordinal);

        public string CurrentMapId { get; private set; }
        public EndlessProgress Endless { get; internal set; }
        public IReadOnlyCollection<string> CompletedNodes { get; }
        public IReadOnlyCollection<string> StoryFlags { get; }
        public IReadOnlyCollection<string> CapturedMonsterIds { get; }
        public IReadOnlyList<string> EquippedMonsterIds { get; }
        public IReadOnlyCollection<string> SeenMonsterIds { get; }
        public IReadOnlyCollection<string> DepletedWildNodes { get; }
        public string ActiveMonsterId { get; internal set; }
        public int Coins { get; private set; }
        public int Crystals { get; private set; }
        public IReadOnlyDictionary<string, int> MonsterExperience { get; }

        public WorldProgress() : this(string.Empty, Array.Empty<string>(), Array.Empty<string>(),
            Array.Empty<string>(), skillSeed: CreateSkillSeed()) { }

        internal WorldProgress(string currentMapId, IEnumerable<string> completedNodes,
            IEnumerable<string> storyFlags, IEnumerable<string> capturedMonsterIds, int coins = 0,
            IEnumerable<KeyValuePair<string, string>> currentNodes = null, string activeMonsterId = null,
            IEnumerable<KeyValuePair<string, int>> monsterExperience = null,
            IEnumerable<string> seenMonsterIds = null,
            IEnumerable<KeyValuePair<string, NodeFacing>> facings = null,
            IEnumerable<string> depletedWildNodes = null,
            IEnumerable<KeyValuePair<string, int>> monsterHealth = null, string[] farmSlots = null,
            IEnumerable<KeyValuePair<string, StatAllocation>> statAllocations = null,
            IEnumerable<KeyValuePair<string, List<string>>> learnedSkills = null,
            IEnumerable<KeyValuePair<string, string[]>> equippedSkills = null,
            IEnumerable<SkillUseRecord> skillUses = null, int skillSeed = 0,
            IEnumerable<KeyValuePair<string, int>> monsterSkillSeeds = null,
            IEnumerable<MonsterRecoveryRecord> monsterRecovery = null,
            IEnumerable<KeyValuePair<string,int>> inventory = null,
            IEnumerable<KeyValuePair<string,string>> commerceTransactions = null,
            IEnumerable<string> commerceClaims = null, ItemBattleCheckpoint pendingItemBattle = null,
            IEnumerable<string> equippedMonsterIds = null, int crystals = 0,
            IEnumerable<string> fixedSkillSlots = null,
            IEnumerable<PendingMonsterProgression> pendingProgression = null,
            IEnumerable<MonsterFormAnchor> monsterForms = null,
            IEnumerable<WildEncounterGenerationData> wildEncounterGenerations = null,
            IEnumerable<KeyValuePair<string, IReadOnlyList<InstanceSkillUnlock>>> instanceSkillUnlocks = null,
            int legacyInstanceSeed = 0)
        {
            CurrentMapId = currentMapId ?? string.Empty;
            InitializeSanctuary(monsterHealth, farmSlots);
            if (monsterRecovery != null) foreach (var record in monsterRecovery) _monsterRecovery.Add(record.MonsterId, record);
            InitializeTraining(statAllocations, learnedSkills, equippedSkills, fixedSkillSlots, instanceSkillUnlocks);
            InitializeMonsterForms(monsterForms, wildEncounterGenerations);
            if (pendingProgression != null)
                foreach (var pending in pendingProgression) PendingProgression.Add(pending.monsterId, pending.Copy());
            InitializeSkillUses(skillUses);
            _skillSeed = skillSeed;
            if (_skillSeed == 0) _legacyInstanceSeed = legacyInstanceSeed > 0 ? legacyInstanceSeed : CreateSkillSeed();
            if (monsterSkillSeeds != null)
                foreach (var record in monsterSkillSeeds) _monsterSkillSeeds.Add(record.Key, record.Value);
            ActiveMonsterId = activeMonsterId ?? string.Empty;
            _completedNodes = new List<string>(completedNodes);
            _storyFlags = new List<string>(storyFlags);
            _capturedMonsterIds = new List<string>(capturedMonsterIds);
            _equippedMonsterIds = new List<string>(equippedMonsterIds ?? Array.Empty<string>());
            EquippedMonsterIds = _equippedMonsterIds.AsReadOnly();
            _seenMonsterIds = new List<string>();
            if (seenMonsterIds != null)
                foreach (string id in seenMonsterIds)
                    AddUnique(_seenMonsterIds, id);
            // Earlier saves recorded captures before discovery existed. Keep that knowledge on load.
            foreach (string id in _capturedMonsterIds)
                if (IsValidMonsterId(id)) AddUnique(_seenMonsterIds, id);
            Coins = coins;
            Crystals = crystals;
            _currentNodes = new Dictionary<string, string>(StringComparer.Ordinal);
            _facings = new Dictionary<string, NodeFacing>(StringComparer.Ordinal);
            if (facings != null)
                foreach (KeyValuePair<string, NodeFacing> facing in facings) _facings.Add(facing.Key, facing.Value);
            _depletedWildNodes = new List<string>(depletedWildNodes ?? Array.Empty<string>());
            DepletedWildNodes = _depletedWildNodes.AsReadOnly();
            if (currentNodes != null)
                foreach (KeyValuePair<string, string> position in currentNodes)
                    _currentNodes.Add(position.Key, position.Value);
            _monsterExperience = new Dictionary<string, int>(StringComparer.Ordinal);
            if (monsterExperience != null)
                foreach (KeyValuePair<string, int> experience in monsterExperience)
                    _monsterExperience.Add(experience.Key, experience.Value);
            MonsterExperience = new ReadOnlyDictionary<string, int>(_monsterExperience);
            CompletedNodes = _completedNodes.AsReadOnly();
            StoryFlags = _storyFlags.AsReadOnly();
            CapturedMonsterIds = _capturedMonsterIds.AsReadOnly();
            SeenMonsterIds = _seenMonsterIds.AsReadOnly();
            InitializeCommerce(inventory,commerceTransactions,commerceClaims,pendingItemBattle);
        }

        public bool HasCompleted(string mapId, string nodeId)
        {
            return !string.IsNullOrEmpty(mapId) && !string.IsNullOrEmpty(nodeId) &&
                _completedNodes.Contains(NodeKey(mapId, nodeId));
        }

        public bool HasStoryFlag(string flag)
        {
            return !string.IsNullOrEmpty(flag) && _storyFlags.Contains(flag);
        }

        public bool HasSeenMonster(string monsterId)
        {
            return !string.IsNullOrEmpty(monsterId) && _seenMonsterIds.Contains(monsterId);
        }

        public string GetCurrentNodeId(string mapId) =>
            Endless?.PostgameActive == true && Endless.GetPostgameWorld(mapId) is PostgameWorldProgress world
                ? world.CheckpointId : GetCampaignCheckpointId(mapId);

        public string GetCampaignCheckpointId(string mapId)
        {
            return !string.IsNullOrEmpty(mapId) && _currentNodes.TryGetValue(mapId, out string nodeId)
                ? nodeId : string.Empty;
        }

        public int GetMonsterExperience(string monsterId)
        {
            return !string.IsNullOrEmpty(monsterId) && _monsterExperience.TryGetValue(monsterId, out int experience)
                ? experience : 0;
        }

        public NodeFacing GetFacing(string mapId) => !string.IsNullOrEmpty(mapId) &&
            _facings.TryGetValue(mapId, out NodeFacing facing) ? facing : NodeFacing.Forward;

        public bool IsWildDepleted(string mapId, string nodeId) =>
            !string.IsNullOrEmpty(mapId) && !string.IsNullOrEmpty(nodeId) && _depletedWildNodes.Contains(NodeKey(mapId, nodeId));


        public WildOutcome GetIndividualOutcome(string mapId, string nodeId)
        {
            if (!HasCompleted(mapId, nodeId)) return WildOutcome.Available;
            string key = NodeKey(mapId, nodeId);
            if (HasStoryFlag("wild-captured/" + key)) return WildOutcome.Captured;
            if (HasStoryFlag("wild-defeated/" + key)) return WildOutcome.Defeated;
            return WildOutcome.PreviouslyResolved;
        }

        internal void RecordWildOutcome(string mapId, string nodeId, bool captured) =>
            GrantStoryFlag((captured ? "wild-captured/" : "wild-defeated/") + NodeKey(mapId, nodeId));

        internal void SetFacing(string mapId, NodeFacing facing) => _facings[mapId] = facing;
        internal void SetCurrentMap(string mapId) => CurrentMapId = mapId;

        internal void DepleteWild(string mapId, string nodeId) => AddUnique(_depletedWildNodes, NodeKey(mapId, nodeId));
        internal void ClearWildDepletion(string mapId, bool worldChanged = false)
        {
            string prefix = NodeKey(mapId, string.Empty);
            _depletedWildNodes.RemoveAll(key => key.StartsWith(prefix, StringComparison.Ordinal));
            if (worldChanged) ClearEncounterRevisitDepletion(mapId);
        }
        internal void GrantStoryFlag(string flag)
        {
            GrantCommerceStoryReward(flag);
            if (!string.IsNullOrWhiteSpace(flag)) AddUnique(_storyFlags, flag);
        }
        internal void RemoveStoryFlag(string flag) => _storyFlags.Remove(flag);

        public int GetMonsterLevel(string monsterId)
        {
            return MonsterGrowth.LevelFromExperience(GetMonsterExperience(monsterId));
        }

        internal IEnumerable<KeyValuePair<string, string>> CurrentNodes => _currentNodes;

        internal void SetCurrentNode(string mapId, string nodeId)
        {
            if (Endless?.PostgameActive == true && Endless.GetPostgameWorld(mapId) is PostgameWorldProgress world)
            {
                if (world.CheckpointId != nodeId) Endless = Endless.WithPostgameWorld(world.WithCheckpoint(nodeId));
                return;
            }
            _currentNodes[mapId] = nodeId;
        }

        internal WorldProgress Copy()
        {
            var copy = new WorldProgress(CurrentMapId, _completedNodes, _storyFlags, _capturedMonsterIds, Coins,
                _currentNodes, ActiveMonsterId, _monsterExperience, _seenMonsterIds, _facings, _depletedWildNodes,
                _monsterHealth, _farmSlots, _statAllocations, _learnedSkills, _equippedSkills, _skillUses.Values, _skillSeed, _monsterSkillSeeds, _monsterRecovery.Values,
                _inventory,_commerceTransactions,_commerceClaims,PendingItemBattle,_equippedMonsterIds,Crystals,
                _fixedSkillSlots,PendingProgression.Values,MonsterForms,WildEncounterGenerations,InstanceSkillUnlocks,_legacyInstanceSeed);
            copy.Periodic = Periodic.Clone();
            copy.InitializeScenarios(ExportScenarios());
            copy.Endless = Endless;
            copy.InitializeCaptureProtection(DivineCaptureFailures);
            return copy;
        }

        internal void SetEquippedMonsters(IEnumerable<string> ids)
        {
            _equippedMonsterIds.Clear();
            _equippedMonsterIds.AddRange(ids);
        }

        internal void AddMonsterExperience(MonsterDefinition monster, int experience, bool presentGrowth = true)
        {
            if (monster == null || experience <= 0) return;
            string id = monster.Id;
            int before = GetMonsterExperience(id);
            int after = (int)Math.Min(MonsterGrowth.MaxExperience, (long)before + experience);
            if (after == before) return;
            PendingProgression.TryGetValue(id, out var pending);
            int beforeLevel = MonsterGrowth.LevelFromExperience(before), afterLevel = MonsterGrowth.LevelFromExperience(after);
            if (afterLevel == beforeLevel)
            {
                _monsterExperience[id] = after;
                if (pending != null) pending.afterExperience = after;
                return;
            }

            MonsterStats beforeStats = GetMonsterStats(monster);
            MaterializeSkills(monster);
            string[] equipped = _equippedSkills[id];
            var instance = GetInstanceSkillUnlocks(id);
            _monsterExperience[id] = after;
            pending ??= new PendingMonsterProgression { monsterId = id, beforeExperience = before };
            pending.afterExperience = after;
            // New growth must be presented again, even when an earlier part of this receipt was already shown.
            if (presentGrowth) pending.growthPresented = false;
            foreach (BattleSkill skill in FindSkillUnlocks(monster, beforeLevel, beforeStats)
                .OrderBy(skill => GetSkillUnlockLevel(monster, skill)))
            {
                RecordUnlockedSkill(id, skill.Id);
                int slot = Array.IndexOf(equipped, skill.Id);
                if (slot < 0)
                {
                    // A slot is free when it is empty or holds a saved move this companion can no longer use.
                    slot = Array.FindIndex(equipped, saved =>
                        !SkillLearning.Eligible(BattleSkills.Find(saved), monster, afterLevel, default, instanceSkills: instance));
                    if (slot >= 0) equipped[slot] = skill.Id;
                }
                if (presentGrowth) pending.skillUnlocks.Add(new PendingSkillUnlock { skillId = skill.Id, slot = slot });
            }
            if (!presentGrowth) return;
            for (int level = beforeLevel + 1; level <= afterLevel; level++)
            {
                int stage = GetMonsterStage(monster, level);
                if (stage > GetMonsterStage(monster, level - 1)) pending.evolutionStages.Add(stage);
            }
            if (pending.IsEmpty) return;
            PendingProgression[id] = pending;
        }

        internal void InitializeMonsterExperience(string monsterId, int level)
        {
            if (!_monsterExperience.ContainsKey(monsterId))
                _monsterExperience.Add(monsterId, MonsterGrowth.ExperienceForLevel(level));
        }

        internal void Complete(MapDefinition map, MapNodeDefinition node, int? rewardCoins = null, ItemGrant[] treasureItems = null,
            int? rewardCrystals = null, string companionPrism = null)
        {
            string key = NodeKey(map.Id, node.Id);
            if (!_completedNodes.Contains(key))
            {
                _completedNodes.Add(key);
                if(node.Trigger!=NodeTrigger.None && ClaimCommerce("node-reward:" + key))
                {
                    Coins = (int)Math.Min(int.MaxValue, (long)Coins + Math.Max(0, rewardCoins ?? node.RewardCoins));
                    if(rewardCrystals.HasValue) Crystals = (int)Math.Min(int.MaxValue, (long)Crystals + Math.Max(0, rewardCrystals.Value));
                }
                GrantNodeCommerceReward(map, node, treasureItems, companionPrism);
            }
            if (!node.StandaloneGameplay && !string.IsNullOrWhiteSpace(node.GrantedStoryFlag))
                GrantStoryFlag(node.GrantedStoryFlag);
        }

        internal void RecordCompletedNode(string mapId, string nodeId) => AddUnique(_completedNodes, NodeKey(mapId, nodeId));

        /// <summary>Forgets completed stops, positions, depleted wildlife and every story flag except <paramref name="keptFlags"/>.</summary>
        internal void ClearExplorationProgress(string[] keptFlags)
        {
            _completedNodes.Clear();
            _currentNodes.Clear();
            _facings.Clear();
            _depletedWildNodes.Clear();
            _storyFlags.RemoveAll(flag => Array.IndexOf(keptFlags, flag) < 0);
        }

        internal bool Capture(string monsterId)
        {
            SeeMonster(monsterId);
            if (_capturedMonsterIds.Contains(monsterId))
                return false;
            _capturedMonsterIds.Add(monsterId);
            return true;
        }

        internal bool RemoveCapturedMonster(string monsterId) => _capturedMonsterIds.Remove(monsterId);

        internal void SeeMonster(string monsterId)
        {
            AddUnique(_seenMonsterIds, monsterId);
        }

        private static bool IsValidMonsterId(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return false;
            foreach (char character in id)
                if (char.IsControl(character)) return false;
            return true;
        }

        private static void AddUnique(List<string> values, string value)
        {
            if (!values.Contains(value))
                values.Add(value);
        }

        internal static string NodeKey(string mapId, string nodeId)
        {
            // Escape each ID so custom region/node IDs cannot collide across the separator.
            return Uri.EscapeDataString(mapId) + "/" + Uri.EscapeDataString(nodeId);
        }
    }
}

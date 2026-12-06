using System;
using System.Collections.Generic;
using System.Linq;

namespace Aevareth.Adventure
{
    public sealed partial class WorldProgress
    {
        private readonly int _skillSeed;
        private readonly int _legacyInstanceSeed;
        private readonly Dictionary<string, int> _monsterSkillSeeds = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly Dictionary<string, IReadOnlyList<InstanceSkillUnlock>> _instanceSkillUnlocks =
            new Dictionary<string, IReadOnlyList<InstanceSkillUnlock>>(StringComparer.Ordinal);
        internal int SkillSeed => _skillSeed;
        internal IEnumerable<KeyValuePair<string, int>> MonsterSkillSeeds => _monsterSkillSeeds;
        internal IEnumerable<KeyValuePair<string, IReadOnlyList<InstanceSkillUnlock>>> InstanceSkillUnlocks => _instanceSkillUnlocks;
        public bool HasRandomSkills(string monsterId) => _skillSeed > 0 || _monsterSkillSeeds.ContainsKey(monsterId);
        internal int GetSkillSeed(string monsterId) => _monsterSkillSeeds.TryGetValue(monsterId, out int seed) ? seed : SkillLearning.Seed(_skillSeed, monsterId);
        internal void SetSkillSeed(string monsterId, int seed) => _monsterSkillSeeds[monsterId] = seed;
        private static int CreateSkillSeed() => SkillLearning.Seed(Environment.TickCount, Guid.NewGuid().ToString("N"));
        internal IReadOnlyList<InstanceSkillUnlock> GetInstanceSkillUnlocks(string monsterId) =>
            !string.IsNullOrEmpty(monsterId) && _instanceSkillUnlocks.TryGetValue(monsterId, out var unlocks)
                ? unlocks : Array.Empty<InstanceSkillUnlock>();

        public IReadOnlyList<BattleSkill> GetSkillProgression(MonsterDefinition monster) =>
            SkillLearning.Progression(monster, GetInstanceSkillUnlocks(monster?.Id));

        public int GetSkillUnlockLevel(MonsterDefinition monster, BattleSkill skill) =>
            SkillLearning.UnlockLevel(monster, skill, GetInstanceSkillUnlocks(monster?.Id));

        private void StoreInstanceSkills(string monsterId, IReadOnlyList<InstanceSkillUnlock> unlocks)
        {
            var copy = new InstanceSkillUnlock[unlocks.Count];
            for (int slot = 0; slot < copy.Length; slot++) copy[slot] = unlocks[slot];
            _instanceSkillUnlocks.Add(monsterId, Array.AsReadOnly(copy));
        }

        internal bool InitializeInstanceSkills(MonsterDefinition monster, IReadOnlyList<InstanceSkillUnlock> encounterUnlocks = null)
        {
            if (_instanceSkillUnlocks.ContainsKey(monster.Id)) return false;
            // Seedless journeys gain companion rolls without changing existing world and reward seeds.
            if (!HasRandomSkills(monster.Id)) SetSkillSeed(monster.Id, SkillLearning.Seed(_legacyInstanceSeed, monster.Id));
            // A captured wild keeps the roll from its battle. Persist empty rolls too so that later catalog changes
            // cannot introduce a different progression for the same companion.
            StoreInstanceSkills(monster.Id, encounterUnlocks ?? ElementalLearnsets.ForInstance(monster, GetSkillSeed(monster.Id)));
            return true;
        }

        private readonly Dictionary<string, StatAllocation> _statAllocations = new Dictionary<string, StatAllocation>(StringComparer.Ordinal);
        private readonly Dictionary<string, List<string>> _learnedSkills = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        private readonly Dictionary<string, string[]> _equippedSkills = new Dictionary<string, string[]>(StringComparer.Ordinal);
        private readonly HashSet<string> _fixedSkillSlots = new HashSet<string>(StringComparer.Ordinal);

        private void InitializeTraining(IEnumerable<KeyValuePair<string, StatAllocation>> allocations,
            IEnumerable<KeyValuePair<string, List<string>>> learned, IEnumerable<KeyValuePair<string, string[]>> equipped,
            IEnumerable<string> fixedSlots, IEnumerable<KeyValuePair<string, IReadOnlyList<InstanceSkillUnlock>>> instanceSkills)
        {
            if (instanceSkills != null)
                foreach (var record in instanceSkills) StoreInstanceSkills(record.Key, record.Value);
            if (allocations != null)
                foreach (var record in allocations) _statAllocations.Add(record.Key, record.Value);
            if (learned != null)
                foreach (var record in learned)
                    foreach (string id in record.Value)
                    {
                        string current = BattleSkills.MigrateRetiredId(id);
                        if (!string.IsNullOrEmpty(current)) RecordUnlockedSkill(record.Key, current);
                    }
            if (equipped != null)
                foreach (var record in equipped)
                {
                    var slots = (string[])record.Value.Clone();
                    var used = new HashSet<string>(StringComparer.Ordinal);
                    for (int i = 0; i < slots.Length; i++)
                    {
                        slots[i] = BattleSkills.MigrateRetiredId(slots[i]) ?? slots[i] ?? string.Empty;
                        if (!used.Add(slots[i])) slots[i] = string.Empty;
                    }
                    _equippedSkills.Add(record.Key, slots);
                }
            if (fixedSlots != null) _fixedSkillSlots.UnionWith(fixedSlots);
        }

        public StatAllocation GetAllocation(string monsterId) => !string.IsNullOrEmpty(monsterId) &&
            _statAllocations.TryGetValue(monsterId, out StatAllocation allocation) ? allocation : default;

        public MonsterStats GetMonsterStats(MonsterDefinition monster)
        {
            if (monster == null) throw new ArgumentNullException(nameof(monster));
            return MonsterStats.For(monster, GetMonsterLevel(monster.Id), GetAllocation(monster.Id), GetMonsterStage(monster));
        }

        public int GetFreeStatPoints(MonsterDefinition monster) =>
            monster == null ? 0 : GetFreeStatPoints(monster, GetMonsterLevel(monster.Id));

        internal int GetFreeStatPoints(MonsterDefinition monster, int level)
        {
            int stages = Math.Max(1, monster.EvolutionFront?.Length ?? 1);
            return Math.Max(0, MonsterGrowth.PointBudget(level, stages) - GetAllocation(monster.Id).Total);
        }

        private static IReadOnlyList<string> _fullCatalogIds;

        internal IReadOnlyList<BattleSkill> GetKnownSkills(MonsterDefinition monster) =>
            monster == null ? Array.Empty<BattleSkill>() : SkillLearning.FullCatalogUnlocked ? BattleSkills.All :
            SkillLearning.Generate(monster, GetMonsterLevel(monster.Id), GetMonsterStats(monster), 0, GetInstanceSkillUnlocks(monster.Id));

        /// <summary>Previously unlocked skills stay in the library after any loadout change.</summary>
        public IReadOnlyList<string> GetKnownSkillIds(MonsterDefinition monster)
        {
            if (monster == null) return Array.Empty<string>();
            if (SkillLearning.FullCatalogUnlocked)
                return _fullCatalogIds ??= Array.AsReadOnly(BattleSkills.All.Select(skill => skill.Id).ToArray());
            var skills = new List<string>();
            foreach (BattleSkill skill in GetKnownSkills(monster)) skills.Add(skill.Id);
            return skills.AsReadOnly();
        }

        internal List<BattleSkill> FindSkillUnlocks(MonsterDefinition monster, int beforeLevel, MonsterStats beforeStats)
        {
            var skills = new List<BattleSkill>();
            int level = GetMonsterLevel(monster.Id);
            MonsterStats stats = GetMonsterStats(monster);
            var instance = GetInstanceSkillUnlocks(monster.Id);
            foreach (var skill in SkillLearning.Generate(monster, level, stats, 0, instance))
                if (!SkillLearning.Eligible(skill, monster, beforeLevel, beforeStats, instanceSkills: instance)) skills.Add(skill);
            return skills;
        }

        /// <summary>Legacy gaps receive their original fallbacks until their first fixed loadout is saved.</summary>
        public IReadOnlyList<BattleSkill> GetEquippedSkills(MonsterDefinition monster)
        {
            if (monster == null) return Array.Empty<BattleSkill>();
            _equippedSkills.TryGetValue(monster.Id, out string[] saved);
            BattleSkill[] moves = ResolveSkillSlots(monster, saved, !HasFixedSkillSlots(monster.Id));
            // A fixed loadout whose every saved move was later retired would leave the companion unable to battle.
            // Read its unlocked fallbacks without rewriting the saved slots.
            if (Array.TrueForAll(moves, move => move == null)) moves = ResolveSkillSlots(monster, saved, true);
            return Array.AsReadOnly(moves);
        }

        private BattleSkill[] ResolveSkillSlots(MonsterDefinition monster, string[] saved, bool fillGaps)
        {
            var moves = new BattleSkill[4];
            var used = new HashSet<string>(StringComparer.Ordinal);
            int level = GetMonsterLevel(monster.Id);
            MonsterStats stats = GetMonsterStats(monster);
            var instance = GetInstanceSkillUnlocks(monster.Id);
            if (saved != null)
                for (int i = 0; i < moves.Length && i < saved.Length; i++)
                {
                    BattleSkill skill = BattleSkills.Find(saved[i]);
                    if (SkillLearning.Eligible(skill, monster, level, stats, instanceSkills: instance) && used.Add(skill.Id)) moves[i] = skill;
                }
            if (fillGaps)
                foreach (BattleSkill skill in SkillLearning.Generate(monster, level, stats, 0, instance))
                {
                    int slot = Array.IndexOf(moves, null);
                    if (slot < 0) break;
                    if (used.Add(skill.Id)) moves[slot] = skill;
                }
            return moves;
        }

        internal bool MaterializeSkills(MonsterDefinition monster)
        {
            if (monster == null) return false;
            bool changed = false;
            if (!HasFixedSkillSlots(monster.Id))
            {
                // Freeze the existing slots and authored defaults before drafting additions.
                _equippedSkills[monster.Id] = SkillSlotIds(GetEquippedSkills(monster));
                _fixedSkillSlots.Add(monster.Id);
                changed = true;
            }
            changed |= InitializeInstanceSkills(monster);
            if (SkillLearning.FullCatalogUnlocked) return changed;
            foreach (string id in GetKnownSkillIds(monster))
                changed |= RecordUnlockedSkill(monster.Id, id);
            return changed;
        }

        private static string[] SkillSlotIds(IReadOnlyList<BattleSkill> equipment)
        {
            var ids = new string[4];
            for (int slot = 0; slot < ids.Length; slot++) ids[slot] = equipment[slot]?.Id ?? string.Empty;
            return ids;
        }

        internal void SetAllocation(string monsterId, StatAllocation allocation) => _statAllocations[monsterId] = allocation;

        private bool RecordUnlockedSkill(string monsterId, string skillId)
        {
            if (SkillLearning.FullCatalogUnlocked) return false;
            if (!_learnedSkills.TryGetValue(monsterId, out var unlocked))
                _learnedSkills.Add(monsterId, unlocked = new List<string>());
            if (unlocked.Contains(skillId)) return false;
            unlocked.Add(skillId);
            return true;
        }

        internal void SetEquippedSkill(MonsterDefinition monster, string skillId, int slot) =>
            _equippedSkills[monster.Id][slot] = skillId;

        internal void SetCapturedSkillLoadout(MonsterDefinition monster, IReadOnlyList<BattleSkill> captured)
        {
            var ids = new string[4];
            for (int i = 0; i < ids.Length && i < captured.Count; i++) ids[i] = captured[i].Id;
            _equippedSkills[monster.Id] = SkillSlotIds(ResolveSkillSlots(monster, ids, true));
        }

        internal bool HasFixedSkillSlots(string monsterId) => _fixedSkillSlots.Contains(monsterId);
        internal bool HasSavedSkillSlots(string monsterId) => _equippedSkills.ContainsKey(monsterId);
        internal IEnumerable<KeyValuePair<string, StatAllocation>> StatAllocations => _statAllocations;
        internal IEnumerable<KeyValuePair<string, List<string>>> LearnedSkills => _learnedSkills;
        internal IEnumerable<KeyValuePair<string, string[]>> EquippedSkills => _equippedSkills;
    }
}

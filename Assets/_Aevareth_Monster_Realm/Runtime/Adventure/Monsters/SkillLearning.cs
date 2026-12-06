using System;
using System.Collections.Generic;
using System.Linq;

namespace Aevareth.Adventure
{
    public readonly struct InstanceSkillUnlock
    {
        public string SkillId { get; }
        public int Level { get; }

        public InstanceSkillUnlock(string skillId, int level)
        {
            SkillId = skillId;
            Level = level;
        }
    }

    /// <summary>One eligibility boundary for learning, equipment, encounter AI and progression.</summary>
    public static class SkillLearning
    {
        public const int MaximumAutomaticSkills = 21;
        public const int MaximumSavedProgressionSkills = MaximumAutomaticSkills + ElementalLearnsets.MaximumInstanceSkills;

        internal static readonly bool FullCatalogUnlocked =
#if AEVARETH_ANDROID_CHEAT_TEST
            true;
#elif UNITY_EDITOR
            Core.JourneySavePaths.IsTestSession && UnityEngine.Application.isBatchMode &&
            Environment.GetEnvironmentVariable("AEVARETH_PROFILE_CHEAT_SAVE") == "1";
#else
            false;
#endif

        public static IReadOnlyList<BattleSkill> Progression(MonsterDefinition monster,
            IReadOnlyList<InstanceSkillUnlock> instanceSkills = null)
        {
            if (FullCatalogUnlocked) return monster == null ? Array.Empty<BattleSkill>() : BattleSkills.All;
            var skills = new List<BattleSkill>();
            if (monster?.SkillProgression == null) return skills.AsReadOnly();
            for (int i = 0; i < Math.Min(monster.SkillProgression.Length, MaximumAutomaticSkills); i++)
            {
                BattleSkill skill = BattleSkills.Find(BattleSkills.MigrateRetiredId(monster.SkillProgression[i]));
                if (skill != null && !skills.Contains(skill)) skills.Add(skill);
            }
            if (instanceSkills == null || instanceSkills.Count == 0) return skills.AsReadOnly();
            foreach (var unlock in instanceSkills)
            {
                var skill = BattleSkills.Find(BattleSkills.MigrateRetiredId(unlock.SkillId));
                if (skill != null && !skills.Contains(skill) && UnlockLevel(monster, skill, instanceSkills) > 0)
                    skills.Add(skill);
            }
            // A later authoring pass may add a family move at a level already held by the saved roll.
            return Array.AsReadOnly(skills.OrderBy(skill => UnlockLevel(monster, skill, instanceSkills)).ToArray());
        }

        // Zero means this skill does not belong to the monster's progression.
        public static int UnlockLevel(MonsterDefinition monster, BattleSkill skill,
            IReadOnlyList<InstanceSkillUnlock> instanceSkills = null)
        {
            if (FullCatalogUnlocked)
                return monster != null && skill != null && BattleSkills.Find(skill.Id) == skill ? 1 : 0;
            if (monster?.SkillProgression == null || skill == null || BattleSkills.Find(skill.Id) != skill) return 0;
            int index = Array.FindIndex(monster.SkillProgression, id => BattleSkills.MigrateRetiredId(id) == skill.Id);
            int authored = index >= 0 ? AuthoredUnlockLevel(monster, index) : 0;
            if (instanceSkills == null || skill.Type != SkillType.Attack || skill.UltimateOf != null ||
                skill.Readiness == SkillReadiness.ReadyForVisualProduction) return authored;
            // The family authoring limit bounds new rolls. A later family update cannot take away a saved unlock.
            int capacity = Math.Min(instanceSkills.Count, ElementalLearnsets.MaximumInstanceSkills);
            for (int i = 0; i < capacity; i++)
            {
                var unlock = instanceSkills[i];
                if (BattleSkills.MigrateRetiredId(unlock.SkillId) == skill.Id && ValidMilestone(unlock.Level))
                    return authored == 0 ? unlock.Level : Math.Min(authored, unlock.Level);
            }
            return authored;
        }

        private static int AuthoredUnlockLevel(MonsterDefinition monster, int index)
        {
            if (index >= MaximumAutomaticSkills) return 0;
            if (monster.SkillUnlockLevels != null && monster.SkillUnlockLevels.Length > 0)
            {
                if (monster.SkillUnlockLevels.Length != monster.SkillProgression.Length) return 0;
                int level = monster.SkillUnlockLevels[index];
                return ValidMilestone(level) ? level : 0;
            }
            return index == 0 ? 1 : index * 5;
        }

        internal static bool ValidMilestone(int level) =>
            level == 1 || level > 0 && level <= MonsterGrowth.MaxLevel && level % 5 == 0;

        public static bool Eligible(BattleSkill skill, MonsterDefinition monster, int level, MonsterStats stats,
            bool nativeOnly = false, IReadOnlyList<InstanceSkillUnlock> instanceSkills = null)
        {
            int unlockLevel = UnlockLevel(monster, skill, instanceSkills);
            return unlockLevel > 0 && unlockLevel <= MonsterGrowth.ClampLevel(level) &&
                (!nativeOnly || skill.Element == monster.Element) && BattleSkills.IsAvailable(skill.Id);
        }

        // Use the same stable seed mixer for saves, encounters and instance skills.
        public static int Seed(int seed, string identity)
        {
            unchecked
            {
                uint hash = (uint)seed ^ 2166136261;
                foreach (char value in identity ?? string.Empty) { hash ^= value; hash *= 16777619; }
                hash ^= hash >> 16; hash *= 0x7feb352d; hash ^= hash >> 15;
                int result = (int)(hash & 0x7fffffff);
                return result == 0 ? 1 : result;
            }
        }

        public static IReadOnlyList<BattleSkill> Generate(MonsterDefinition monster, int level, MonsterStats stats, int seed,
            IReadOnlyList<InstanceSkillUnlock> instanceSkills = null)
        {
            if (monster == null) throw new ArgumentNullException(nameof(monster));
            if (FullCatalogUnlocked) return BattleSkills.All;
            var skills = new List<BattleSkill>();
            foreach (BattleSkill skill in Progression(monster, instanceSkills))
                if (Eligible(skill, monster, level, stats, instanceSkills: instanceSkills)) skills.Add(skill);
            return skills.AsReadOnly();
        }
    }
}

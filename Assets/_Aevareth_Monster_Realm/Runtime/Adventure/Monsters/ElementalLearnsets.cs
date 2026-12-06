using System;
using System.Collections.Generic;
using System.Linq;

namespace Aevareth.Adventure
{
    /// <summary>Curated family progressions and their seeded instance additions.</summary>
    public static class ElementalLearnsets
    {
        public const int StarterSkills = 4;
        public const int MaximumInstanceSkills = 3;
        private static readonly (int level, int minPower, int maxPower)[] InstanceTiers =
        {
            (20, 0, 105),
            (45, 106, 140),
            (75, 141, int.MaxValue)
        };

        /// <summary>Drafts three progressively stronger attacks without displacing family moves or their milestones.</summary>
        public static InstanceSkillUnlock[] ForInstance(MonsterDefinition monster, int seed)
        {
            if (monster == null) throw new ArgumentNullException(nameof(monster));
            var authored = SkillLearning.Progression(monster);
            if (monster.IsRetired || !authored.Any(skill => skill.Type == SkillType.Attack) ||
                (monster.SkillProgression?.Length ?? 0) >= SkillLearning.MaximumAutomaticSkills ||
                authored.Count >= SkillLearning.MaximumAutomaticSkills) return Array.Empty<InstanceSkillUnlock>();

            var authoredLevels = new HashSet<int>(authored.Select(skill => SkillLearning.UnlockLevel(monster, skill)));
            var freeLevels = Enumerable.Range(1, MonsterGrowth.MaxLevel / 5).Select(step => step * 5)
                .Where(level => !authoredLevels.Contains(level)).ToArray();
            var moves = BattleSkills.All.Where(skill => skill.Type == SkillType.Attack && skill.UltimateOf == null &&
                skill.Readiness != SkillReadiness.ReadyForVisualProduction && !authored.Contains(skill))
                .OrderBy(skill => skill.Id, StringComparer.Ordinal).ToList();
            var random = new Random(SkillLearning.Seed(seed, monster.Id));
            var primary = PrimaryLearnsetElement(monster);
            var foreignElements = new HashSet<MapElement>();
            var result = new List<InstanceSkillUnlock>(MaximumInstanceSkills);
            int previousLevel = 0, previousPower = 0;
            int capacity = SkillLearning.MaximumAutomaticSkills - monster.SkillProgression.Length;
            for (int i = 0; i < Math.Min(InstanceTiers.Length, capacity); i++)
            {
                var tier = InstanceTiers[i];
                int level = freeLevels.FirstOrDefault(candidate => candidate > previousLevel && candidate >= tier.level);
                if (level == 0) break;

                var legal = moves.Where(skill => skill.UnlockLevel <= level && skill.PowerPercent > previousPower).ToArray();
                if (legal.Length == 0) continue;
                var choices = legal.Where(skill => skill.PowerPercent >= tier.minPower && skill.PowerPercent <= tier.maxPower).ToArray();
                if (choices.Length == 0) choices = legal;
                var distinct = choices.Where(skill => !foreignElements.Contains(skill.Element)).ToArray();
                if (distinct.Length != 0) choices = distinct;

                // Keep the family element in the opening and closing bonuses when the tier allows.
                var preferred = choices.Where(skill => (skill.Element == primary) == (i != 1)).ToArray();
                if (preferred.Length != 0) choices = preferred;
                var chosen = choices[random.Next(choices.Length)];
                result.Add(new InstanceSkillUnlock(chosen.Id, level));
                if (chosen.Element != primary) foreignElements.Add(chosen.Element);
                moves.Remove(chosen);
                previousLevel = level;
                previousPower = chosen.PowerPercent;
            }
            return result.ToArray();
        }

        /// <summary>The element of a production or code-ready pipeline skill, or null for an unknown id.</summary>
        public static MapElement? ElementOf(string skillId)
        {
            var skill = BattleSkills.Find(skillId) ?? BattleSkillPipeline.Find(skillId);
            return skill == null || skill.IsRetiredSupport ? null : skill.Element;
        }

        /// <summary>Retain distinct known choices in authored order; migrate retired support identifiers.</summary>
        public static string[] Order(MapElement element, IReadOnlyList<string> progression)
        {
            if (progression == null) return Array.Empty<string>();
            return progression.Select(BattleSkills.MigrateRetiredId).Where(id => ElementOf(id).HasValue)
                .Distinct(StringComparer.Ordinal).Take(SkillLearning.MaximumAutomaticSkills).ToArray();
        }

        /// <summary>
        /// Adds an explicitly selected skill while a slot remains. Promotion never selects families automatically.
        /// </summary>
        public static string[] Add(MapElement element, IReadOnlyList<string> progression, string skillId)
        {
            var current = Order(element, progression).ToList();
            if (ElementOf(skillId).HasValue && !current.Contains(skillId) && current.Count < SkillLearning.MaximumAutomaticSkills)
                current.Add(skillId);
            return current.ToArray();
        }

        /// <summary>True when entries are unique, known choices within the learnable limit.</summary>
        public static bool IsOrdered(MapElement element, IReadOnlyList<string> progression)
        {
            return progression == null || progression.SequenceEqual(Order(element, progression));
        }

        /// <summary>New elements without admitted skills retain the compatible arsenal authored on their definition.</summary>
        public static MapElement PrimaryLearnsetElement(MonsterDefinition monster)
        {
            if (monster == null) throw new ArgumentNullException(nameof(monster));
            if (BattleSkills.NativeLearnset(monster.Element).Count > 0) return monster.Element;
            return monster.SkillProgression?.Select(BattleSkills.Find).FirstOrDefault(skill => skill != null && skill.DealsDamage)?.Element ?? monster.Element;
        }

        /// <summary>
        /// Explicit Editor authoring: retain the family's native arsenal and draft roughly one foreign move per three native
        /// moves. The family ID and authoring seed make the draft repeatable. Saved assets own the result; reads never reroll.
        /// Supports remain role-limited (at most two total), foreign elements do not repeat, and attacks keep their power tiers.
        /// </summary>
        public static string[] Randomize(MonsterDefinition monster, int authoringSeed)
        {
            if (monster == null) throw new ArgumentNullException(nameof(monster));
            MapElement primary = PrimaryLearnsetElement(monster);
            var native = Order(primary, monster.SkillProgression).Select(BattleSkills.Find)
                .Where(s => s != null && s.Element == primary)
                .OrderBy(s => s.UnlockLevel).ThenBy(s => s.Id, StringComparer.Ordinal).ToList();
            if (!native.Any(s => s.Type == SkillType.Attack)) throw new ArgumentException("A family needs a native attacking starter.");
            var random = new Random(SkillLearning.Seed(authoringSeed, monster.Id));
            var selected = new List<BattleSkill>(native);
            var foreignElements = new HashSet<MapElement>();
            int quota = Math.Min((native.Count + 1) / 3, SkillLearning.MaximumAutomaticSkills - native.Count);
            for (int i = 0; i < quota; i++)
            {
                bool support = selected.Count(s => s.Type != SkillType.Attack) < 2 && i == quota - 1 && random.Next(3) == 0;
                var candidates = BattleSkills.All.Where(s => s.UltimateOf == null && s.Element != primary && !foreignElements.Contains(s.Element) &&
                    (support ? s.Type != SkillType.Attack : s.Type == SkillType.Attack) &&
                    (i == 0 ? s.UnlockLevel <= 35 : s.UnlockLevel >= 15)).OrderBy(s => s.Id, StringComparer.Ordinal).ToArray();
                if (candidates.Length == 0) continue;
                var choice = candidates[random.Next(candidates.Length)];
                selected.Add(choice); foreignElements.Add(choice.Element);
            }
            var starter = native.First(s => s.Type == SkillType.Attack);
            // A random tie-break within an unlock tier varies families while native moves win equal-tier priority.
            var ordered = selected.Where(s => s != starter).Select(s => new { Skill = s, Tie = random.Next() })
                .OrderBy(s => s.Skill.UnlockLevel).ThenBy(s => s.Skill.Element != primary).ThenBy(s => s.Tie)
                .Select(s => s.Skill.Id);
            return new[] { starter.Id }.Concat(ordered).ToArray();
        }
    }
}

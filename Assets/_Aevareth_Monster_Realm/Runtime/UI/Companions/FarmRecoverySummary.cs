using System;
using System.Collections.Generic;
using Aevareth.Adventure;

namespace Aevareth.UI
{
    /// <summary>A read-only view of what the free spring can restore, including unequipped learned moves.</summary>
    public readonly struct FarmRecoverySummary
    {
        public int Companions { get; }
        public int NeedingRecovery { get; }
        public long MissingHp { get; }
        public int MissingUses { get; }
        public int MaximumUses { get; }
        public int RemainingUses => MaximumUses - MissingUses;

        private FarmRecoverySummary(int companions, int needingRecovery, long missingHp, int missingUses, int maximumUses)
        {
            Companions = companions; NeedingRecovery = needingRecovery; MissingHp = missingHp;
            MissingUses = missingUses; MaximumUses = maximumUses;
        }

        public static FarmRecoverySummary Capture(WorldProgress progress, IReadOnlyList<MonsterDefinition> companions)
        {
            if (progress == null) throw new ArgumentNullException(nameof(progress));
            if (companions == null) throw new ArgumentNullException(nameof(companions));
            int count = 0, needing = 0, uses = 0, maximum = 0; long hp = 0;
            foreach (MonsterDefinition monster in companions)
            {
                if (monster == null) continue;
                count++;
                int missingHp = Math.Max(0, progress.GetMonsterStats(monster).MaxHp - progress.GetMonsterHp(monster));
                int missingUses = 0;
                foreach (var skill in progress.GetKnownSkills(monster))
                {
                    maximum += skill.MaxUses;
                    missingUses += skill.MaxUses - progress.GetSkillUses(monster.Id, skill);
                }
                hp += missingHp; uses += missingUses;
                if (missingHp > 0 || missingUses > 0) needing++;
            }
            return new FarmRecoverySummary(count, needing, hp, uses, maximum);
        }

        public string Hint => Companions == 0 ? "Choose your first companion before resting." :
            NeedingRecovery == 0 ? "All companions are fully recovered. Explore or train." :
            NeedingRecovery + (NeedingRecovery == 1 ? " companion needs" : " companions need") +
            " recovery: " + MissingHp + " HP + " + MissingUses + " move uses. Rest at Home or camp is free.";

        public string RecoveryMessage => NeedingRecovery == 0 ?
            "All companions are fully recovered. HP and move uses are full. Progress saved." :
            "Recovered " + NeedingRecovery + (NeedingRecovery == 1 ? " companion: " : " companions: ") +
            MissingHp + " HP + " + MissingUses + " move uses restored. Progress saved.";

        public static string UsesLabel(WorldProgress progress, MonsterDefinition monster)
        {
            var summary = Capture(progress, new[] { monster });
            return "Skills " + summary.RemainingUses + "/" + summary.MaximumUses;
        }
    }
}

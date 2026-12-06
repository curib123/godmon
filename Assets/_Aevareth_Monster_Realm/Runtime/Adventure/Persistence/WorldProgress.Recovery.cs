using System;
using System.Collections.Generic;

namespace Aevareth.Adventure
{
    internal readonly struct MonsterRecoveryRecord
    {
        public readonly string MonsterId;
        public readonly long UtcTicks;
        public readonly double Fraction;
        public readonly double SkillFraction;
        public readonly bool InBattle;
        public readonly bool RequiresFullRecovery;
        public MonsterRecoveryRecord(string id, long ticks, double fraction, bool inBattle, bool requiresFullRecovery = false, double skillFraction = 0)
        { MonsterId = id; UtcTicks = ticks; Fraction = fraction; InBattle = inBattle; RequiresFullRecovery = requiresFullRecovery; SkillFraction = skillFraction; }
    }

    public sealed partial class WorldProgress
    {
        internal const long EarliestRecoveryUtcTicks = 621355968000000000L; // 1970-01-01 UTC
        private readonly Dictionary<string, MonsterRecoveryRecord> _monsterRecovery =
            new Dictionary<string, MonsterRecoveryRecord>(StringComparer.Ordinal);
        internal IEnumerable<MonsterRecoveryRecord> MonsterRecovery => _monsterRecovery.Values;
        internal double RecoveryFraction(string id) => _monsterRecovery.TryGetValue(id, out var record) ? record.Fraction : 0;
        internal double SkillRecoveryFraction(string id) => _monsterRecovery.TryGetValue(id, out var record) ? record.SkillFraction : 0;
        public const double SkillRecoverySecondsPerCharge = 5;
        public bool NeedsRecovery(MonsterDefinition monster) => monster != null &&
            (GetMonsterHp(monster) < GetMonsterStats(monster).MaxHp || HasMissingSkillUses(monster));
        // The saved inBattle flag also means recovery is paused while awake. This retains the existing save shape.
        internal bool IsRecovering(string id) => _monsterRecovery.TryGetValue(id, out var record) && !record.InBattle;

        public static double HpRegenPerMinute(int maximumHp, int level) =>
            Math.Max(0, maximumHp) * (.40 + Math.Min(MonsterGrowth.ClampLevel(level) * .006, .40));

        internal bool RequiresFullRecovery(string id) =>
            _monsterRecovery.TryGetValue(id, out var record) && record.RequiresFullRecovery;

        internal void SetRecovery(string id, long ticks, double fraction, bool inBattle, bool requiresFullRecovery = false, double? skillFraction = null) =>
            _monsterRecovery[id] = new MonsterRecoveryRecord(id, ticks, fraction, inBattle, requiresFullRecovery, skillFraction ?? SkillRecoveryFraction(id));

        internal void ReconcileRecovery(MonsterDefinition monster, long now)
        {
            int hp = GetMonsterHp(monster);
            bool injured = hp < GetMonsterStats(monster).MaxHp;
            bool skillsMissing = HasMissingSkillUses(monster);
            bool needsRecovery = injured || skillsMissing;
            bool requiresFullRecovery = needsRecovery && (hp == 0 || RequiresFullRecovery(monster.Id));
            bool sleeping = needsRecovery && (requiresFullRecovery || IsRecovering(monster.Id));
            SetRecovery(monster.Id, now, injured ? RecoveryFraction(monster.Id) : 0, !sleeping, requiresFullRecovery,
                skillsMissing ? SkillRecoveryFraction(monster.Id) : 0);
        }

        internal bool AdvanceRecovery(MonsterDefinition monster, long now, bool inBattle, int? battleHp)
        {
            int maximum = GetMonsterStats(monster).MaxHp;
            int savedHp = GetMonsterHp(monster);
            int hp = battleHp ?? savedHp;
            bool requiresFullRecovery = !inBattle && (hp == 0 || RequiresFullRecovery(monster.Id));
            bool exists = _monsterRecovery.TryGetValue(monster.Id, out var previous);
            double fraction = exists ? previous.Fraction : 0;
            double skillFraction = exists ? previous.SkillFraction : 0;
            bool skillsChanged = false;
            // A missing/invalid checkpoint or an interrupted battle starts a new recovery interval.
            bool validInterval = exists && previous.UtcTicks >= EarliestRecoveryUtcTicks && previous.UtcTicks <= now && !previous.InBattle && !inBattle;
            if (validInterval && hp < maximum)
            {
                double healing = fraction + HpRegenPerMinute(maximum, GetMonsterLevel(monster.Id)) *
                    ((now - previous.UtcTicks) / (double)TimeSpan.TicksPerMinute);
                double bounded = Math.Min(maximum - hp, healing);
                int whole = (int)Math.Floor(bounded + 1e-9);
                hp = Math.Min(maximum, hp + whole);
                fraction = Math.Max(0, bounded - whole);
            }
            int missingSkillCharges = SkillRecoveryCharges(monster);
            if (validInterval && missingSkillCharges > 0)
            {
                double restored = Math.Min(missingSkillCharges, skillFraction +
                    (now - previous.UtcTicks) / (TimeSpan.TicksPerSecond * SkillRecoverySecondsPerCharge));
                int whole = (int)Math.Floor(restored + 1e-9);
                skillsChanged = RecoverSkillCharges(monster, whole);
                missingSkillCharges -= whole;
                skillFraction = Math.Max(0, restored - whole);
            }
            bool skillsMissing = missingSkillCharges > 0;
            if (!skillsMissing) skillFraction = 0;
            if (hp >= maximum) fraction = 0;
            if (hp >= maximum && !skillsMissing)
            {
                requiresFullRecovery = false;
            }
            bool paused = inBattle || hp >= maximum && !skillsMissing || (!requiresFullRecovery && (!exists || previous.InBattle));
            // Awake monsters need no recurring writes. Repeated timestamps never award HP twice.
            if (exists && !skillsChanged && hp == savedHp && fraction == previous.Fraction && skillFraction == previous.SkillFraction && paused == previous.InBattle &&
                requiresFullRecovery == previous.RequiresFullRecovery && (paused || previous.UtcTicks == now)) return false;
            if (hp != savedHp) SetMonsterHp(monster.Id, hp);
            SetRecovery(monster.Id, now, fraction, paused, requiresFullRecovery, skillFraction);
            return true;
        }

        internal void PreserveEvolvedHealth(MonsterDefinition monster, int hp, int oldMaximum, long now)
        {
            int maximum = GetMonsterStats(monster).MaxHp;
            double exact = hp <= 0 ? 0 : Math.Min(maximum,
                (hp + RecoveryFraction(monster.Id)) * maximum / Math.Max(1, oldMaximum));
            int whole = (int)Math.Floor(exact);
            SetMonsterHp(monster.Id, whole);
            SetRecovery(monster.Id, now, exact - whole, !IsRecovering(monster.Id), RequiresFullRecovery(monster.Id));
            ReconcileRecovery(monster, now);
        }
    }
}

namespace Aevareth.Adventure
{
    public sealed partial class WorldSession
    {
        private const int LegacyStarterLevel = 3;

        /// <summary>
        /// Applies the configured spawn level during onboarding and the historical floor on returning journeys.
        /// Higher saved progress, other companions and pending encounters are left untouched.
        /// </summary>
        public bool EnsureStarterLevel(string starterId, MonsterDefinition[] catalog, bool startingJourney = false)
        {
            if (!string.IsNullOrEmpty(_loadError)) return TrainingError(_loadError);
            if (IsTravelling || Encounter != null || HasPendingBattle) return true;
            MonsterDefinition starter = null;
            foreach (var monster in GetOwnedMonsters(starterId, catalog))
                if (monster.Id == starterId) { starter = monster; break; }
            int startingLevel = GameBalance.Current.StarterLevel;
            int floor = MonsterGrowth.ExperienceForLevel(startingJourney ? startingLevel : System.Math.Min(startingLevel, LegacyStarterLevel));
            if (starter == null || Progress.GetMonsterExperience(starter.Id) >= floor) { LastError = string.Empty; return true; }
            WorldProgress updated = Progress.Copy();
            int previousMaximum = updated.GetMonsterStats(starter).MaxHp;
            bool healthy = updated.GetMonsterHp(starter) >= previousMaximum;
            updated.AddMonsterExperience(starter, floor - updated.GetMonsterExperience(starter.Id), presentGrowth: false);
            updated.MaterializeSkills(starter);
            // A healthy first bond stays at full health; an injured one keeps its HP and recovers normally.
            if (healthy)
            {
                updated.SetMonsterHp(starter.Id, updated.GetMonsterStats(starter).MaxHp);
                updated.ReconcileRecovery(starter, RecoveryNow);
            }
            return CommitTraining(updated);
        }
    }
}

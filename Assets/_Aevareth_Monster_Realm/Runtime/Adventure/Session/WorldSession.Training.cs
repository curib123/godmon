using System;
using System.Collections.Generic;

namespace Aevareth.Adventure
{
    public sealed partial class WorldSession
    {
        [Serializable] private sealed class AllocationData
        { public string monsterId; public int offence, defence, hp, critical; }
        [Serializable] private sealed class SkillData
        { public string monsterId; public string[] skillIds; public bool fixedSlots; }

        public bool TryAllocateStat(string monsterId, MonsterStat stat, string starterId, MonsterDefinition[] catalog)
        {
            if (!TryTrainingMonster(monsterId, starterId, catalog, out MonsterDefinition monster)) return false;
            if (!Enum.IsDefined(typeof(MonsterStat), stat)) return TrainingError("Choose a valid training stat.");
            if (Progress.GetFreeStatPoints(monster) <= 0) return TrainingError("This companion has no unspent stat points.");
            if (stat == MonsterStat.Critical && Progress.GetMonsterStats(monster).CriticalChance >= .5f)
                return TrainingError("Critical chance has reached its 50% cap.");
            StatAllocation allocation = Progress.GetAllocation(monsterId);
            switch (stat)
            {
                case MonsterStat.Offence: allocation.Offence++; break;
                case MonsterStat.Defence: allocation.Defence++; break;
                case MonsterStat.Hp: allocation.Hp++; break;
                case MonsterStat.Critical: allocation.Critical++; break;
            }
            if (_recoveryCatalog != null && !TryUpdateRecovery()) return false;
            WorldProgress updated = Progress.Copy();
            updated.SetAllocation(monsterId, allocation);
            updated.MaterializeSkills(monster);
            if (stat == MonsterStat.Hp)
            {
                int oldMaximum = Progress.GetMonsterStats(monster).MaxHp;
                int newMaximum = updated.GetMonsterStats(monster).MaxHp;
                int hp = Progress.GetMonsterHp(monster);
                if (hp > 0)
                    updated.SetMonsterHp(monsterId, (int)Math.Min(newMaximum, (long)hp + Math.Max(0, newMaximum - oldMaximum)));
                if (newMaximum != oldMaximum) updated.ReconcileRecovery(monster, RecoveryNow);
            }
            if (!CommitTraining(updated)) return false;
            if (stat == MonsterStat.Hp) RecoveryRevision++;
            return true;
        }

        public bool TryLearnSkill(string monsterId, string skillId, int slot, string expectedSkillId,
            string starterId, MonsterDefinition[] catalog, string confirmationId)
        {
            if (!ValidMonsterId(monsterId) || !ValidMonsterId(skillId))
                return TrainingError("Choose an owned companion and unlocked skill.");
            string operation = "learn-skill:" + monsterId + ":" + skillId + ":" + slot + ":" + (expectedSkillId ?? string.Empty);
            if (!CheckCommerceReceipt(confirmationId, operation, out bool done)) return false;
            if (done) return true;
            if (!TryTrainingMonster(monsterId, starterId, catalog, out var monster)) return false;
            if (HasPendingProgressionFor(monsterId))
                return TrainingError("Finish this companion's progression first.");
            if (!ValidateSkillChange(monster, skillId, slot, expectedSkillId)) return false;

            var updated = Progress.Copy();
            updated.MaterializeSkills(monster);
            updated.SetEquippedSkill(monster, skillId, slot);
            if (!updated.ChangeItem(ItemIds.LearnSkillItem, -1))
                return TrainingError("You need a Skill Memory Tome to change this slot.");
            updated.RecordCommerceReceipt(confirmationId, operation);
            return CommitTraining(updated);
        }

        private bool ValidateSkillChange(MonsterDefinition monster, string skillId, int slot, string expectedSkillId)
        {
            if (slot < 0 || slot >= 4) return TrainingError("Choose one of the four skill slots.");
            BattleSkill skill = BattleSkills.Find(skillId);
            if (!SkillLearning.Eligible(skill, monster, Progress.GetMonsterLevel(monster.Id), Progress.GetMonsterStats(monster),
                instanceSkills: Progress.GetInstanceSkillUnlocks(monster.Id)))
                return TrainingError("This skill is unavailable at the companion's current level.");
            IReadOnlyList<BattleSkill> equipped = Progress.GetEquippedSkills(monster);
            if ((equipped[slot]?.Id ?? string.Empty) != (expectedSkillId ?? string.Empty))
                return TrainingError("This slot changed. Choose its skill again before confirming.");
            foreach (var current in equipped)
                if (current?.Id == skill.Id) return TrainingError("This skill is already equipped.");
            return true;
        }

        private bool TryTrainingMonster(string monsterId, string starterId, MonsterDefinition[] catalog, out MonsterDefinition monster)
        {
            string error = TrainingMonsterError(monsterId, starterId, catalog, out monster);
            return error.Length == 0 || TrainingError(error);
        }

        private string TrainingMonsterError(string monsterId, string starterId, MonsterDefinition[] catalog, out MonsterDefinition monster)
        {
            monster = null;
            if (!string.IsNullOrEmpty(_loadError)) return _loadError;
            if (IsTravelling || Encounter != null || HasPendingBattle) return "Finish or cancel the current journey action before training.";
            foreach (MonsterDefinition owned in GetOwnedMonsters(starterId, catalog))
                if (owned.Id == monsterId) { monster = owned; return string.Empty; }
            return "Choose an owned companion from your collection to train.";
        }
        private bool TrainingError(string message) { LastError = message; return false; }
        private bool CommitTraining(WorldProgress updated)
        { if (!TrySave(updated)) return false; Progress = updated; return true; }

        private static bool ValidAllocations(AllocationData[] records)
        {
            if (records == null) return true;
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (AllocationData record in records)
            {
                if (record == null || !ValidMonsterId(record.monsterId) || !ids.Add(record.monsterId) ||
                    record.offence < 0 || record.defence < 0 || record.hp < 0 || record.critical < 0 ||
                    record.offence > 1000 || record.defence > 1000 || record.hp > 1000 || record.critical > 1000 ||
                    (long)record.offence + record.defence + record.hp + record.critical > 1000) return false;
            }
            return true;
        }
        private static bool ValidSkills(SkillData[] records, bool equipped)
        {
            if (records == null) return true;
            var monsters = new HashSet<string>(StringComparer.Ordinal);
            foreach (SkillData record in records)
            {
                if (record == null || !ValidMonsterId(record.monsterId) || !monsters.Add(record.monsterId) ||
                    record.skillIds == null || (equipped && record.skillIds.Length != 4)) return false;
                var skills = new HashSet<string>(StringComparer.Ordinal);
                foreach (string id in record.skillIds)
                {
                    if (equipped && string.IsNullOrEmpty(id)) continue;
                    if (!ValidMonsterId(id) || !skills.Add(id)) return false;
                }
            }
            return true;
        }
        private static IEnumerable<KeyValuePair<string, StatAllocation>> ReadAllocations(AllocationData[] records)
        {
            if (records != null)
                foreach (AllocationData record in records)
                    yield return new KeyValuePair<string, StatAllocation>(record.monsterId, new StatAllocation
                        { Offence = record.offence, Defence = record.defence, Hp = record.hp, Critical = record.critical });
        }
        private static IEnumerable<KeyValuePair<string, List<string>>> ReadLearnedSkills(SkillData[] records)
        {
            // The test player's catalog already grants every move, including for older full-roster backups.
            if (SkillLearning.FullCatalogUnlocked || records == null) yield break;
            foreach (SkillData record in records)
                yield return new KeyValuePair<string, List<string>>(record.monsterId, new List<string>(record.skillIds));
        }
        private static IEnumerable<KeyValuePair<string, string[]>> ReadEquippedSkills(SkillData[] records)
        {
            if (records != null)
                foreach (SkillData record in records)
                    yield return new KeyValuePair<string, string[]>(record.monsterId, (string[])record.skillIds.Clone());
        }
        private static IEnumerable<string> ReadFixedSkillSlots(SkillData[] records)
        {
            if (records != null)
                foreach (var record in records)
                    if (record.fixedSlots) yield return record.monsterId;
        }
        private static AllocationData[] ToAllocations(WorldProgress progress)
        {
            var records = new List<AllocationData>();
            foreach (var record in progress.StatAllocations)
                records.Add(new AllocationData { monsterId = record.Key, offence = record.Value.Offence,
                    defence = record.Value.Defence, hp = record.Value.Hp, critical = record.Value.Critical });
            return records.ToArray();
        }
        private static SkillData[] ToLearnedSkills(WorldProgress progress)
        {
            var records = new List<SkillData>();
            foreach (var record in progress.LearnedSkills)
                records.Add(new SkillData { monsterId = record.Key, skillIds = record.Value.ToArray() });
            return records.ToArray();
        }
        private static SkillData[] ToEquippedSkills(WorldProgress progress)
        {
            var records = new List<SkillData>();
            foreach (var record in progress.EquippedSkills)
                records.Add(new SkillData { monsterId = record.Key, skillIds = (string[])record.Value.Clone(),
                    fixedSlots = progress.HasFixedSkillSlots(record.Key) });
            return records.ToArray();
        }
    }
}

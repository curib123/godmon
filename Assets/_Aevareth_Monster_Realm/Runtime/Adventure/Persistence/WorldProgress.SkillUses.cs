using System;
using System.Collections.Generic;

namespace Aevareth.Adventure
{
    internal readonly struct SkillUseRecord
    {
        internal readonly string MonsterId, SkillId;
        internal readonly int Spent;
        internal SkillUseRecord(string monsterId,string skillId,int spent)
        { MonsterId=monsterId; SkillId=skillId; Spent=spent; }
    }
    public sealed partial class WorldProgress
    {
        private readonly Dictionary<string, Dictionary<string, int>> _skillUses =
            new Dictionary<string, Dictionary<string, int>>(StringComparer.Ordinal);

        private void InitializeSkillUses(IEnumerable<SkillUseRecord> records)
        {
            if (records == null) return;
            foreach (var record in records)
            {
                string current = BattleSkills.MigrateRetiredId(record.SkillId);
                if (string.IsNullOrEmpty(current) || record.Spent <= 0) continue;
                var spent = SpentMoves(record.MonsterId);
                spent[current] = spent.TryGetValue(current, out int previous) ? Math.Max(previous, record.Spent) : record.Spent;
            }
        }

        private Dictionary<string, int> SpentMoves(string monsterId)
        {
            if (!_skillUses.TryGetValue(monsterId, out var moves))
                _skillUses.Add(monsterId, moves = new Dictionary<string, int>(StringComparer.Ordinal));
            return moves;
        }

        public int GetSkillUses(string monsterId,BattleSkill skill)
        {
            if (string.IsNullOrEmpty(monsterId) || skill == null) return 0;
            return _skillUses.TryGetValue(monsterId, out var moves) && moves.TryGetValue(skill.Id, out int spent)
                ? Math.Max(0, skill.MaxUses - spent) : skill.MaxUses;
        }

        internal IReadOnlyDictionary<string, int> SnapshotSpentMoves(string monsterId) =>
            _skillUses.TryGetValue(monsterId, out var moves)
                ? new Dictionary<string, int>(moves, StringComparer.Ordinal) : null;

        internal IEnumerable<SkillUseRecord> SkillUses
        {
            get
            {
                foreach (var monster in _skillUses)
                    foreach (var skill in monster.Value)
                        yield return new SkillUseRecord(monster.Key, skill.Key, skill.Value);
            }
        }

        public bool HasMissingSkillUses(MonsterDefinition monster) => SkillRecoveryCharges(monster) > 0;

        internal int SkillRecoveryCharges(MonsterDefinition monster)
        {
            if (monster == null || !_skillUses.TryGetValue(monster.Id, out var moves)) return 0;
            int missing = 0;
            foreach (var move in moves)
            {
                var skill = RecoverableSkill(monster, move.Key);
                if (skill != null) missing = Math.Max(missing, Math.Min(skill.MaxUses, move.Value));
            }
            return missing;
        }

        internal bool RecoverSkillCharges(MonsterDefinition monster, int charges)
        {
            if (charges <= 0 || monster == null || !_skillUses.TryGetValue(monster.Id, out var moves)) return false;
            var recovered = new List<(BattleSkill Skill, int Spent)>();
            foreach (var move in moves)
            {
                var skill = RecoverableSkill(monster, move.Key);
                if (skill != null && skill.MaxUses > 0)
                    recovered.Add((skill, Math.Max(0, Math.Min(skill.MaxUses, move.Value) - charges)));
            }
            foreach (var move in recovered) SetSkillSpent(monster.Id, move.Skill, move.Spent);
            return recovered.Count > 0;
        }

        private BattleSkill RecoverableSkill(MonsterDefinition monster, string skillId)
        {
            var skill = BattleSkills.Find(skillId);
            return SkillLearning.Eligible(skill, monster, GetMonsterLevel(monster.Id), default,
                instanceSkills: GetInstanceSkillUnlocks(monster.Id)) ? skill : null;
        }

        internal void SetSkillSpent(string monsterId, BattleSkill skill, int spent)
        {
            if (spent > 0) SpentMoves(monsterId)[skill.Id] = spent;
            else if (_skillUses.TryGetValue(monsterId, out var moves))
            {
                moves.Remove(skill.Id);
                if (moves.Count == 0) _skillUses.Remove(monsterId);
            }
        }

        internal void RestoreSkillUses(string monsterId)
        {
            if (!_skillUses.TryGetValue(monsterId, out var moves)) return;
            var known = new List<string>();
            foreach (string id in moves.Keys)
                if (BattleSkills.Find(id) != null) known.Add(id);
            foreach (string id in known) moves.Remove(id);
            if (moves.Count == 0) _skillUses.Remove(monsterId);
        }
        internal IReadOnlyDictionary<string,int> GetBattleSkillUses(MonsterDefinition monster)
        {
            var result=new Dictionary<string,int>(StringComparer.Ordinal);
            foreach(var skill in GetEquippedSkills(monster)) if(skill!=null) result.Add(skill.Id,GetSkillUses(monster.Id,skill));
            return result;
        }
    }
}

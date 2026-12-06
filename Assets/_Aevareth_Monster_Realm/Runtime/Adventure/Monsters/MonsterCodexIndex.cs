using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Aevareth.Adventure
{
    public enum CodexDiscovery { All, Discovered, Owned, Undiscovered }

    /// <summary>A read-only encyclopedia snapshot; browsing cannot grant discovery, ownership or growth.</summary>
    public sealed class MonsterCodexIndex
    {
        public IReadOnlyList<MonsterCodexEntry> Entries { get; }
        public int DiscoveredCount { get; }
        public int OwnedCount { get; }
        public MonsterCodexIndex(MonsterDefinition[] catalog, MapDefinition[] maps, WorldProgress progress, string starterId)
        {
            progress=progress??new WorldProgress();
            var owned=new HashSet<string>(progress.CapturedMonsterIds,StringComparer.Ordinal);
            if(!string.IsNullOrEmpty(starterId))owned.Add(starterId);
            var unique=new Dictionary<string,MonsterDefinition>(StringComparer.Ordinal);
            foreach(var monster in catalog??Array.Empty<MonsterDefinition>())
                if(monster!=null&&!string.IsNullOrEmpty(monster.Id)&&!unique.ContainsKey(monster.Id))unique.Add(monster.Id,monster);
            var entries=new List<MonsterCodexEntry>();
            foreach(var monster in unique.Values.OrderBy(m=>m.Kind).ThenBy(m=>m.Id,StringComparer.Ordinal))
            {
                if(monster.IsRetired)continue;
                bool isOwned=owned.Contains(monster.Id);
                bool discovered=isOwned||progress.HasSeenMonster(monster.Id);
                var habitats=new SortedSet<string>(StringComparer.Ordinal);
                if(discovered)foreach(var map in maps??Array.Empty<MapDefinition>())
                {
                    if(map==null)continue;
                    bool found=(map.EncounterPool??Array.Empty<MonsterDefinition>()).Any(m=>m!=null&&m.Id==monster.Id);
                    foreach(var node in map.Nodes??Array.Empty<MapNodeDefinition>())
                        if(node!=null&&node.Trigger==NodeTrigger.Wild&&(node.WildPool??Array.Empty<MonsterDefinition>()).Any(m=>m!=null&&m.Id==monster.Id))found=true;
                    if(found)habitats.Add(string.IsNullOrEmpty(map.DisplayName)?map.Id:map.DisplayName);
                }
                entries.Add(new MonsterCodexEntry(entries.Count+1,monster,discovered,isOwned,habitats,progress));
                if(discovered)DiscoveredCount++;
                if(isOwned)OwnedCount++;
            }
            Entries=entries.AsReadOnly();
        }
        public IReadOnlyList<MonsterCodexEntry> Query(string search,int element=-1,CodexDiscovery filter=CodexDiscovery.All)
        {
            string query=(search??string.Empty).Trim();var result=new List<MonsterCodexEntry>();
            foreach(var entry in Entries)
            {
                if(element>=0&&(int)entry.Monster.Element!=element)continue;
                if(filter==CodexDiscovery.Discovered&&!entry.Discovered||filter==CodexDiscovery.Owned&&!entry.Owned||filter==CodexDiscovery.Undiscovered&&entry.Discovered)continue;
                if(query.Length>0&&(!entry.CanInspect||entry.DisplayName.IndexOf(query,StringComparison.OrdinalIgnoreCase)<0))continue;
                result.Add(entry);
            }
            return result.AsReadOnly();
        }
        /// <summary>
        /// The saved party first, in slot order (only the members present in <paramref name="entries"/>), then every other entry in
        /// its existing order. An entry never appears twice, even if the party list repeats an id.
        /// </summary>
        public static IReadOnlyList<MonsterCodexEntry> PartyFirst(IEnumerable<MonsterCodexEntry> entries,IReadOnlyList<string> partyInSlotOrder)
        {
            var source=new List<MonsterCodexEntry>(entries??Array.Empty<MonsterCodexEntry>());
            var result=new List<MonsterCodexEntry>(source.Count);var placed=new HashSet<string>(StringComparer.Ordinal);
            foreach(string id in partyInSlotOrder??Array.Empty<string>())
            {
                if(string.IsNullOrEmpty(id)||placed.Contains(id))continue;
                var member=source.Find(entry=>entry!=null&&entry.Id==id);
                if(member==null)continue;
                result.Add(member);placed.Add(id);
            }
            foreach(var entry in source)if(entry!=null&&placed.Add(entry.Id))result.Add(entry);
            return result.AsReadOnly();
        }
    }
    public sealed class MonsterCodexEntry
    {
        public int Number { get; }
        public string Id=>Monster.Id;
        public MonsterDefinition Monster { get; }
        public bool Discovered { get; }
        public bool Owned { get; }
        public bool CanInspect=>Discovered||Monster.Kind==MonsterKind.Divine;
        public string DisplayName=>CanInspect?(string.IsNullOrEmpty(Monster.DisplayName)?Id:Monster.DisplayName):"Unknown creature";
        public string HabitatSummary { get; }
        public int CompanionLevel { get; }
        public int CompanionStage { get; }
        public IReadOnlyList<MonsterCodexForm> Forms { get; }
        public IReadOnlyList<BattleSkill> KnownSkills { get; }
        public IReadOnlyList<BattleSkill> EquippedSkills { get; }
        public IReadOnlyList<BattleSkill> SkillProgression => SkillLearning.Progression(Monster, _instanceSkills);
        public MonsterStats CompanionStats { get; }
        public int CompanionHp { get; }
        private readonly IReadOnlyDictionary<string, int> _spent;
        private readonly IReadOnlyList<InstanceSkillUnlock> _instanceSkills;
        public int GetSkillUnlockLevel(BattleSkill skill) => SkillLearning.UnlockLevel(Monster, skill, _instanceSkills);
        public int GetSkillUses(BattleSkill skill)
        {
            var known = BattleSkills.Find(skill?.Id);
            if (!Owned || known == null || !SkillLearning.FullCatalogUnlocked && !KnownSkills.Contains(known)) return -1;
            return _spent != null && _spent.TryGetValue(known.Id, out int spent)
                ? Math.Max(0, known.MaxUses - spent) : known.MaxUses;
        }
        internal MonsterCodexEntry(int number,MonsterDefinition monster,bool discovered,bool owned,IEnumerable<string> habitats,WorldProgress progress)
        {
            Number=number;Monster=monster;Discovered=discovered;Owned=owned;
            _instanceSkills = owned ? progress.GetInstanceSkillUnlocks(monster.Id) : null;
            HabitatSummary=discovered?(string.Join(" · ",habitats)):string.Empty;
            CompanionLevel=owned?progress.GetMonsterLevel(Id):1;
            CompanionStage=owned?progress.GetMonsterStage(monster):monster.GetCompanionEvolutionStage(1);
            var forms=new List<MonsterCodexForm>();
            if(CanInspect)
            {
                int stage=0;
                for(int level=1;level<=MonsterGrowth.MaxLevel;level++)
                    if(monster.GetCompanionEvolutionStage(level)>stage)
                    {
                        stage=monster.GetCompanionEvolutionStage(level);
                        bool revealed=monster.Kind==MonsterKind.Divine||stage==1||owned&&stage<=CompanionStage;
                        forms.Add(new MonsterCodexForm(stage,level,monster.GetFrontForStage(stage),monster.GetBackForStage(stage),revealed));
                    }
            }
            Forms=forms.AsReadOnly();
            KnownSkills = owned ? progress.GetKnownSkills(monster) : Array.Empty<BattleSkill>();
            EquippedSkills = owned ? progress.GetEquippedSkills(monster) : Array.Empty<BattleSkill>();
            if(owned)
            {
                CompanionStats=progress.GetMonsterStats(monster);CompanionHp=progress.GetMonsterHp(monster);
                _spent = progress.SnapshotSpentMoves(Id);
            }
        }
    }
    public sealed class MonsterCodexForm
    {
        public int Stage { get; }
        public int Level { get; }
        public Sprite Front { get; }
        public Sprite Back { get; }
        public bool Unlocked { get; }
        internal MonsterCodexForm(int stage,int level,Sprite front,Sprite back,bool unlocked){Stage=stage;Level=level;Front=front;Back=back;Unlocked=unlocked;}
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Aevareth.Core;
using UnityEngine;

namespace Aevareth.Adventure
{
    /// <summary>Owns progress and the pending encounter across the reusable adventure scenes.</summary>
    public sealed partial class WorldSession
    {
        private const int ExperienceCurveSaveVersion = 16;
        private const int CampaignFoundationSaveVersion = 18;
        private const int MonsterFormSaveVersion = 19;
        private const int CampaignBossGateSaveVersion = 23;
        private const int GameplayBalanceSaveVersion = 27;
        public const int CurrentSaveVersion = 27;

        [Serializable]
        private sealed class ProgressData
        {
            public int version;
            public string currentMapId;
            public string[] completedNodes;
            public string[] storyFlags;
            public string[] capturedMonsterIds;
            public string[] seenMonsterIds;
            public string[] depletedWildNodes;
            public int coins;
            public PositionData[] currentNodes;
            public string activeMonsterId;
            public string[] equippedMonsterIds;
            public ExperienceData[] monsterExperience;
            public MonsterFormAnchor[] monsterForms;
            public WildEncounterGenerationData[] wildEncounterGenerations;
            public DivineCaptureFailureData[] divineCaptureFailures;
            public HealthData[] monsterHealth;
            public string[] farmSlots;
            public AllocationData[] statAllocations;
            public SkillData[] learnedSkills;
            public SkillData[] equippedSkills;
            public PendingMonsterProgression[] pendingProgression;
            public SkillUseData[] skillUses;
            public int skillSeed;
            public SkillSeedData[] monsterSkillSeeds;
            public InstanceSkillsData[] instanceSkillUnlocks;
            public RecoveryData[] monsterRecovery;
            public ItemData[] inventory;
            public CommerceTransactionData[] commerceTransactions;
            public string[] commerceClaims;
            public ItemBattleCheckpoint pendingItemBattle;
            public bool hasPendingItemBattle;
            public PeriodicRewardData periodicRewards;
            public int crystals;
            public ScenarioSaveData scenarios;
            public ExperienceCurveProfile experienceCurve;
            public EndlessProgress endless;
        }

        [Serializable]
        private sealed class PositionData
        {
            public string mapId;
            public string nodeId;
            public int facing;
        }

        [Serializable]
        private sealed class ExperienceData
        {
            public string monsterId;
            public int experience;
        }

        private readonly string _savePath;
        private readonly string _loadError;
        private readonly Func<string> _saveRecoveryCheck;
        private bool _needsMigrationBackup;
        private string _migrationBackupPath;
        private readonly ExperienceCurveProfile _sessionExperienceCurve = GameBalance.Current.ExperienceCurve.Copy();
        private MapDefinition _travelMap;
        private NodeFacing _travelFacing;
        private bool _explorationReturnRequested;
        private bool _platformerReturnRequested;
        private string _battleReturnWorld, _battleReturnLocation;
        private Vector2 _battleReturnPosition;

        internal void RememberBattleReturnPosition(string worldId, string locationId, Vector2 position)
        {
            _battleReturnWorld = worldId;
            _battleReturnLocation = locationId;
            _battleReturnPosition = position;
        }

        internal bool TryConsumeBattleReturnPosition(string worldId, string locationId, out Vector2 position)
        {
            position = _battleReturnPosition;
            bool matches = !string.IsNullOrEmpty(worldId) && !string.IsNullOrEmpty(locationId) &&
                string.Equals(worldId, _battleReturnWorld, StringComparison.Ordinal) &&
                string.Equals(locationId, _battleReturnLocation, StringComparison.Ordinal);
            ClearBattleReturnPosition();
            return matches;
        }

        internal void ClearBattleReturnPosition()
        {
            _battleReturnWorld = null;
            _battleReturnLocation = null;
        }

        public WorldProgress Progress { get; private set; } = new WorldProgress();
        public EncounterContext Encounter { get; private set; }
        public int LoadedSaveVersion { get; private set; }
        public bool HasPendingBattle=>HasPendingItemBattle;
        public string LastError { get; private set; } = string.Empty;
        /// <summary>Whether this loaded, current journey can be trusted for persisted progress decisions.</summary>
        public bool CanReadPersistedProgress => string.IsNullOrEmpty(_loadError) &&
            string.IsNullOrEmpty(_saveRecoveryCheck?.Invoke());
        internal bool LastSaveWriteFailed { get; private set; }
        public bool IsTravelling => _travelMap != null && TravelTarget != null;
        public MapNodeDefinition TravelTarget { get; private set; }

        public WorldSession() { }

        public void RequestExplorationReturn()
        {
            _explorationReturnRequested = true;
        }

        public bool ConsumeExplorationReturnIntent()
        {
            bool requested = _explorationReturnRequested;
            _explorationReturnRequested = false;
            return requested;
        }

        public void RequestPlatformerReturn() => _platformerReturnRequested = true;

        public bool ConsumePlatformerReturnIntent()
        {
            bool requested = _platformerReturnRequested;
            _platformerReturnRequested = false;
            return requested;
        }

        public WorldSession(string savePath) : this(savePath, () => DateTime.UtcNow) { }

        public WorldSession(string savePath, Func<DateTime> utcNow) : this(savePath, utcNow, null, null) { }

        internal WorldSession(string savePath, Func<DateTime> utcNow, string recoveryError, Func<string> saveRecoveryCheck)
        {
            _utcNow = utcNow ?? throw new ArgumentNullException(nameof(utcNow));
            _saveRecoveryCheck = saveRecoveryCheck;
            if (string.IsNullOrWhiteSpace(savePath))
                throw new ArgumentException("A world progress file path is required.", nameof(savePath));

            _savePath = Path.GetFullPath(savePath);
            if (!string.IsNullOrEmpty(recoveryError))
            {
                _loadError = LastError = recoveryError;
                return;
            }
            if (!File.Exists(_savePath))
                return;

            try
            {
                ProgressData data = JsonUtility.FromJson<ProgressData>(File.ReadAllText(_savePath, Encoding.UTF8));
                bool legacyExperience = data != null && data.version < ExperienceCurveSaveVersion;
                // Earlier current-version fixture writers omit the profile; absence always means the pinned v1 curve.
                var sourceCurve = data != null && data.version >= 17
                    ? data.experienceCurve ?? ExperienceCurveProfile.Default : ExperienceCurveProfile.Default;
                if (sourceCurve == null || !sourceCurve.IsValid || !GameBalance.Current.ExperienceCurve.IsValid)
                    throw new InvalidDataException("The saved EXP curve is invalid. Preserve the original save and balance profile.");
                bool curveChanged = !sourceCurve.SameCurve(GameBalance.Current.ExperienceCurve);
                if (curveChanged && data != null && ReadPendingItemBattle(data) != null)
                    throw new InvalidDataException("Finish the saved battle using its previous EXP curve before changing that curve.");
                int maximumExperience = legacyExperience ? MonsterGrowth.LegacyMaxExperience : sourceCurve.MaxExperience;
                if (data == null || data.version < 1 || data.version > CurrentSaveVersion ||
                    !ValidValues(data.completedNodes, true) || !ValidValues(data.storyFlags, false) ||
                    !ValidValues(data.capturedMonsterIds, false) ||
                    (data.version >= 2 && (data.coins < 0 || !ValidPositions(data.currentNodes))) ||
                    (data.version >= 3 && !string.IsNullOrEmpty(data.activeMonsterId) &&
                     !ValidMonsterId(data.activeMonsterId)) ||
                    (data.version >= 4 && !ValidExperience(data.monsterExperience, maximumExperience)) ||
                    (data.version >= 5 && !ValidSeenMonsters(data.seenMonsterIds)) ||
                    (data.version >= 6 && (!ValidFacings(data.currentNodes) || !ValidDepleted(data.depletedWildNodes))) ||
                    (data.version >= 7 && (!ValidHealth(data.monsterHealth) || !ValidFarm(data.farmSlots))) ||
                    (data.version >= 8 && (!ValidAllocations(data.statAllocations) ||
                        !ValidSkills(data.learnedSkills, false) || !ValidSkills(data.equippedSkills, true))) ||
                    (data.version >= 9 && !ValidSkillUses(data.skillUses)) ||
                    (data.version >= 10 && (data.skillSeed < 0 || !ValidSkillSeeds(data.monsterSkillSeeds))) ||
                    !ValidInstanceSkills(data.instanceSkillUnlocks) ||
                    (data.version >= 11 && !ValidRecovery(data.monsterRecovery)) ||
                    (data.version >= 12 && !ValidCommerce(data.inventory,data.commerceTransactions,data.commerceClaims,ReadPendingItemBattle(data))) ||
                    (data.version >= 14 && (!ValidEquippedParty(data.equippedMonsterIds) || !ValidPeriodic(data.periodicRewards))) ||
                    (data.version >= 15 && (data.crystals < 0 ||
                        !ValidPendingProgression(data.pendingProgression, data.monsterExperience, data.monsterForms, maximumExperience))) ||
                    (data.version >= 17 && !WorldProgress.ValidScenarioSave(data.scenarios)) ||
                    (data.version >= CampaignFoundationSaveVersion && !EndlessProgress.ValidSave(data.endless)) ||
                    (data.version >= MonsterFormSaveVersion &&
                        (!ValidMonsterForms(data.monsterForms, data.monsterExperience, sourceCurve) ||
                         !ValidWildEncounterGenerations(data.wildEncounterGenerations))) ||
                    (data.version >= GameplayBalanceSaveVersion && !WorldProgress.ValidCaptureProtection(data.divineCaptureFailures)))
                    throw new InvalidDataException("The world progress format is invalid or unsupported.");

                var positions = new List<KeyValuePair<string, string>>();
                var facings = new List<KeyValuePair<string, NodeFacing>>();
                LoadedSaveVersion=data.version;
                _needsMigrationBackup = data.version != CurrentSaveVersion || curveChanged;
                if (data.version >= 2 && data.currentNodes != null)
                    foreach (PositionData position in data.currentNodes)
                    {
                        positions.Add(new KeyValuePair<string, string>(position.mapId, position.nodeId));
                        if (data.version >= 6) facings.Add(new KeyValuePair<string, NodeFacing>(position.mapId, (NodeFacing)position.facing));
                    }
                var experience = new List<KeyValuePair<string, int>>();
                if (data.version >= 4 && data.monsterExperience != null)
                    foreach (ExperienceData record in data.monsterExperience)
                        experience.Add(new KeyValuePair<string, int>(record.monsterId,
                            legacyExperience ? MonsterGrowth.MigrateLegacyExperience(record.experience) :
                            curveChanged ? MonsterGrowth.MigrateExperience(record.experience, sourceCurve, GameBalance.Current.ExperienceCurve) : record.experience));
                // Validate the historical form values before mapping them to the supported stages.
                if (data.version >= MonsterFormSaveVersion && data.monsterForms != null)
                    foreach (var form in data.monsterForms) form.stage = Math.Min(form.stage, MonsterGrowth.MaxEvolutionStage);
                var pendingBattle = data.version >= 12 ? ReadPendingItemBattle(data) : null;
                pendingBattle?.state.ClampRemovedForms();
                if(data.version<GameplayBalanceSaveVersion && pendingBattle!=null)pendingBattle.legacyCampaignBalance=true;
                Progress = new WorldProgress(data.currentMapId,
                    data.completedNodes ?? Array.Empty<string>(), data.storyFlags ?? Array.Empty<string>(),
                    data.capturedMonsterIds ?? Array.Empty<string>(), data.version >= 2 ? data.coins : 0, positions,
                    data.version >= 3 ? data.activeMonsterId : null, experience,
                    data.version >= 5 ? data.seenMonsterIds : null, facings,
                    data.version >= 6 ? data.depletedWildNodes : null,
                    data.version >= 7 ? ReadHealth(data.monsterHealth) : null,
                    data.version >= 7 ? data.farmSlots : null,
                    data.version >= 8 ? ReadAllocations(data.statAllocations) : null,
                    data.version >= 8 ? ReadLearnedSkills(data.learnedSkills) : null,
                    data.version >= 8 ? ReadEquippedSkills(data.equippedSkills) : null,
                    data.version >= 9 ? ReadSkillUses(data.skillUses) : null,
                    data.version >= 10 ? data.skillSeed : 0, data.version >= 10 ? ReadSkillSeeds(data.monsterSkillSeeds) : null,
                    data.version >= 11 ? ReadRecovery(data.monsterRecovery) : null,
                    data.version >= 12 ? ReadInventory(data.inventory) : null,
                    data.version >= 12 ? ReadCommerceTransactions(data.commerceTransactions) : null,
                    data.version >= 12 ? data.commerceClaims : null,
                    pendingBattle,
                    data.version >= 14 ? data.equippedMonsterIds : null,
                    data.version >= 15 ? data.crystals : 0,
                    data.version >= 15 ? ReadFixedSkillSlots(data.equippedSkills) : null,
                    ReadPendingProgression(data, legacyExperience, sourceCurve),
                    data.version >= MonsterFormSaveVersion ? data.monsterForms : null,
                    data.version >= MonsterFormSaveVersion ? data.wildEncounterGenerations : null,
                    ReadInstanceSkills(data.instanceSkillUnlocks));
                Progress.Periodic = ReadPeriodic(data.periodicRewards);
                if(data.version<GameplayBalanceSaveVersion)Progress.MigrateLegacyEvolutionStages();
                if(data.version>=GameplayBalanceSaveVersion)Progress.InitializeCaptureProtection(data.divineCaptureFailures);
                if (data.version >= 17) Progress.InitializeScenarios(data.scenarios);
                if (data.version < 17) MigratePermanentRewardClaims(Progress);
                if(data.version<=12)Progress.GrantStoryFlag("realm-expansion-legacy-cohort");
                if (data.version >= CampaignFoundationSaveVersion && data.endless != null && data.endless.RunSeed > 0)
                    Progress.Endless = data.endless;
                if (data.version < CampaignBossGateSaveVersion) MigrateCampaignAccess(Progress, data.version);
            }
            catch (Exception exception) when (exception is ArgumentException || exception is InvalidDataException || exception is IOException ||
                                              exception is UnauthorizedAccessException)
            {
                // Keep the original document intact. Recovery must be intentional, then reopen the session.
                _loadError = "World progress could not be read. Preserve or repair the existing save before " +
                    "saving again: " + exception.Message;
                LastError = _loadError;
            }
        }

        /// <summary>Known healthy companions owned through the current starter or a saved species capture.</summary>
        public IReadOnlyList<MonsterDefinition> GetOwnedMonsters(string starterId, MonsterDefinition[] catalog)
        {
            var owned = new List<MonsterDefinition>();
            var ids = new HashSet<string>(StringComparer.Ordinal);
            AddOwnedMonster(owned, ids, starterId, catalog);
            foreach (string capturedId in Progress.CapturedMonsterIds)
                AddOwnedMonster(owned, ids, capturedId, catalog);
            return owned.AsReadOnly();
        }

        /// <summary>Resolves stale selections without rewriting progress or granting new ownership.</summary>
        public MonsterDefinition GetActiveMonster(string starterId, MonsterDefinition[] catalog)
        {
            IReadOnlyList<MonsterDefinition> owned = GetOwnedMonsters(starterId, catalog);
            if (Progress.EquippedMonsterIds.Count > 0)
            {
                MonsterDefinition first = null;
                foreach (string id in Progress.EquippedMonsterIds)
                    foreach (MonsterDefinition monster in owned)
                        if (monster.Id == id)
                        {
                            if (first == null) first = monster;
                            if (monster.Id == Progress.ActiveMonsterId) return monster;
                            break;
                        }
                if (first != null || Progress.EquippedMonsterIds.Any(id => !IsRetiredMonster(id, catalog))) return first;
            }
            foreach (MonsterDefinition monster in owned)
                if (monster.Id == Progress.ActiveMonsterId)
                    return monster;
            foreach (MonsterDefinition monster in owned)
                if (monster.Id == starterId)
                    return monster;
            return null;
        }

        public bool TrySetActiveMonster(string monsterId, string starterId, MonsterDefinition[] catalog)
        {
            if (!CanEditParty(starterId, catalog)) return false;

            bool isOwned = false;
            foreach (MonsterDefinition monster in GetOwnedMonsters(starterId, catalog))
                if (monster.Id == monsterId)
                {
                    isOwned = true;
                    break;
                }
            if (!isOwned)
            {
                LastError = "Choose a healthy companion from your collection.";
                return false;
            }

            WorldProgress updated = Progress.Copy();
            var ids = GetPartyIds(starterId, catalog);
            if (!ids.Contains(monsterId))
            {
                if (ids.Count >= PartyCapacity) { LastError = "Your battle party is full."; return false; }
                ids.Add(monsterId);
            }
            updated.SetEquippedMonsters(ids);
            updated.ActiveMonsterId = monsterId;
            if (!TrySave(updated))
                return false;
            Progress = updated;
            return true;
        }

        /// <summary>Locks the owned participant for this encounter without changing saved progress.</summary>
        public bool TryBindEncounterCompanion(string monsterId, string starterId, MonsterDefinition[] catalog)
        {
            if (Encounter == null)
            {
                LastError = "There is no pending encounter to join.";
                return false;
            }
            _battleCollectionCatalog = catalog;
            if (!string.IsNullOrEmpty(Encounter.CompanionId))
            {
                if (Encounter.CompanionId == monsterId)
                {
                    if (ReferenceEquals(Encounter, _activeBattleEncounter) && _activeBattle != null)
                    {
                        LastError = string.Empty;
                        return true;
                    }
                    return CanBattleWith(monsterId, starterId, catalog);
                }
                LastError = "The encounter companion has already been chosen.";
                return false;
            }
            foreach (MonsterDefinition monster in GetOwnedMonsters(starterId, catalog))
                if (monster.Id == monsterId)
                {
                    if (!CanBattleWith(monsterId, starterId, catalog)) return false;
                    Encounter.BindCompanion(monsterId, starterId);
                    Encounter.CompanionDefinition = monster;
                    LastError = _loadError ?? string.Empty;
                    return true;
                }
            LastError = "Choose a healthy companion from your collection.";
            return false;
        }

        public void SelectMap(MapDefinition map) => SelectMapCore(map, false);

        /// <summary>Starts a world visit and refreshes the temporary depletion of replayable habitats.</summary>
        public bool TryEnterWorld(MapDefinition map) => SelectMapCore(map, true);

        private bool SelectMapCore(MapDefinition map, bool freshVisit)
        {
            ValidateMap(map);
            if(HasPendingItemBattle && Progress.PendingItemBattle.mapId!=map.Id)
            { LastError="Resume the saved battle before changing worlds.";return false; }
            if (!IsWorldUnlocked(map))
            {
                LastError = GetWorldLockedReason(map);
                return false;
            }
            if (IsTravelling || Encounter != null || HasPendingBattle)
            {
                LastError = "Finish or cancel the current journey before changing regions.";
                return false;
            }
            WorldProgress updated = Progress.Copy();
            bool postgameLanding = UsesInterconnectedPostgame(map) ||
                freshVisit && map.IsEndless && CampaignWorldIndex(map) >= 0 && IsPostgameAdventureAvailable;
            var landing = postgameLanding ? FindNode(map, GetPostgameEntryCheckpointId(map)) : GetCurrentNode(map);
            if (postgameLanding && landing == null) return CommerceFail("This course cannot restore its saved postgame checkpoint.");
            if (freshVisit) QueueRealmArrival(updated, map);
            PreparePostgameArrival(updated, map, freshVisit);
            if (updated.Endless?.PostgameActive != true)
            {
                if (updated.CurrentMapId != map.Id && !string.IsNullOrEmpty(updated.CurrentMapId))
                    updated.ClearWildDepletion(updated.CurrentMapId, worldChanged: true);
                if (freshVisit) updated.ClearWildDepletion(map.Id);
            }
            updated.SetCurrentMap(map.Id);
            MapNodeDefinition current = landing;
            if (current != null)
            {
                updated.SetCurrentNode(map.Id, current.Id);
                UpdateEndlessCheckpoint(updated, map, current.Id);
            }
            if (!TrySave(updated)) return false;
            Progress = updated;
            return true;
        }

        public bool IsUnlocked(MapDefinition map, MapNodeDefinition node)
        {
            return string.IsNullOrEmpty(GetLockedReason(map, node));
        }

        /// <summary>Safely redirects an archived active world without removing its saved records.</summary>
        public bool EnsurePlayableWorld(MapDefinition[] activeMaps)
        {
            if (activeMaps == null || activeMaps.Length == 0 || activeMaps[0] == null)
            { LastError = "No playable worlds are configured."; return false; }
            foreach (MapDefinition map in activeMaps)
                if (map != null && map.Id == Progress.CurrentMapId) return true;
            if (string.IsNullOrEmpty(Progress.CurrentMapId)) return true;
            if (IsTravelling || Encounter != null || HasPendingBattle)
            { LastError = "Finish the current encounter before changing worlds."; return false; }
            WorldProgress updated = Progress.Copy();
            if (!IsPostgameAdventureActive) updated.ClearWildDepletion(updated.CurrentMapId, worldChanged: true);
            updated.SetCurrentMap(activeMaps[0].Id);
            MapNodeDefinition current = GetCurrentNode(activeMaps[0]);
            if (current != null) updated.SetCurrentNode(activeMaps[0].Id, current.Id);
            if (!TrySave(updated)) return false;
            Progress = updated;
            return true;
        }

        public bool TrySetFacing(MapDefinition map, NodeFacing facing)
        {
            ValidateMap(map);
            if (!Enum.IsDefined(typeof(NodeFacing), facing) || IsTravelling || Encounter != null || !IsWorldUnlocked(map))
            { LastError = "You cannot turn here yet."; return false; }
            if (Progress.GetFacing(map.Id) == facing && !string.IsNullOrEmpty(Progress.GetCurrentNodeId(map.Id)))
            { LastError = _loadError ?? string.Empty; return true; }
            WorldProgress updated = Progress.Copy();
            MapNodeDefinition current = GetCurrentNode(map);
            if (current == null) { LastError = "This world needs an arrival location."; return false; }
            updated.SetCurrentNode(map.Id, current.Id);
            updated.SetFacing(map.Id, facing);
            if (!TrySave(updated)) return false;
            Progress = updated;
            return true;
        }

        public bool CanTravelInDirection(MapDefinition map, NodeFacing facing, out MapNodeDefinition target, out string reason)
        {
            ValidateMap(map);
            target = null;
            MapNodeDefinition current = GetCurrentNode(map);
            if (current != null && current.NeighborNodeIds != null)
                foreach (string id in current.NeighborNodeIds)
                {
                    MapNodeDefinition candidate = FindNode(map, id);
                    if (candidate == null || FacingBetween(map, current, candidate) != facing) continue;
                    if (target == null || (candidate.FieldPosition - current.FieldPosition).sqrMagnitude <
                        (target.FieldPosition - current.FieldPosition).sqrMagnitude) target = candidate;
                }
            if (target == null) { reason = "There is no connected path in that direction."; return false; }
            return CanTravelTo(map, target, out reason);
        }

        private static NodeFacing FacingBetween(MapDefinition map, MapNodeDefinition from, MapNodeDefinition to)
        {
            Vector2 delta = to.FieldPosition - from.FieldPosition;
            if (delta == Vector2.zero) delta = to.Position - from.Position;
            if (map.FieldSize.x > 0f && map.FieldSize.y > 0f) delta = Vector2.Scale(delta, map.FieldSize);
            return Mathf.Abs(delta.x) > Mathf.Abs(delta.y) ? (delta.x < 0f ? NodeFacing.Left : NodeFacing.Right) :
                (delta.y < 0f ? NodeFacing.Backward : NodeFacing.Forward);
        }

        public NodeStoryPhase GetActiveStoryPhase(MapDefinition map, MapNodeDefinition node)
        {
            ValidateNode(map, node);
            if (!ExplorationContent || ScenariosEnabled || node.StandaloneGameplay || node.StoryPhases == null) return null;
            foreach (NodeStoryPhase phase in node.StoryPhases)
            {
                if (phase == null || string.IsNullOrWhiteSpace(phase.GrantedStoryFlag) || Progress.HasStoryFlag(phase.GrantedStoryFlag)) continue;
                bool ready = true;
                if (phase.RequiredStoryFlags != null)
                    foreach (string flag in phase.RequiredStoryFlags) ready &= Progress.HasStoryFlag(flag);
                if (ready) return phase;
            }
            return null;
        }

        public string GetNodeDialogue(MapDefinition map, MapNodeDefinition node) =>
            GetActiveStoryPhase(map, node)?.Dialogue ?? node.Dialogue;

        public string GetQuestObjective() => GetEndlessObjective() ?? GetGameplayObjective() ??
            (ScenariosEnabled ? GetMainScenarioObjective() : ExplorationContent ? AdventureObjective() : string.Empty);

        internal bool IsStandaloneGameplayNode(MapDefinition map, MapNodeDefinition node)
        {
            if (node == null || node.IsRetired || !string.IsNullOrEmpty(node.ScenarioEncounterId)) return false;
            switch (node.Trigger)
            {
                case NodeTrigger.Wild: return node.StandaloneGameplay || node.StandaloneWildEncounter;
                case NodeTrigger.Npc: return node.StandaloneGameplay && !string.IsNullOrWhiteSpace(node.Dialogue);
                case NodeTrigger.Trainer:
                case NodeTrigger.Treasure: return node.StandaloneGameplay;
                case NodeTrigger.Boss: return node.StandaloneGameplay || (map != null && node.Id == map.GuardianChallengeNodeId);
                default: return false;
            }
        }

        public bool HasNodeEvent(MapDefinition map, MapNodeDefinition node)
        {
            ValidateNode(map, node);
            if (node.IsRetired || !node.HasValidRespawnPolicy) return false;
            if (IsRegionalPostgameSlot(Progress, map, node))
            {
                if (!CanOfferEndlessSlot(map, node) || node.EndlessGameplay &&
                    !ScenarioConditions.Evaluate(node.GameplayRequirements, Progress, _recoveryStarter, map.Id)) return false;
                return node.Trigger != NodeTrigger.Wild || !node.RequiresCapture || EndlessDivineSpecies(map, node) != null;
            }
            if (ScenariosEnabled && HasScenarioNodeEvent(map, node)) return true;
            if (!string.IsNullOrEmpty(node.ScenarioEncounterId)) return false;
            if (node.StandaloneGameplay && !ScenarioConditions.Evaluate(node.GameplayRequirements, Progress, _recoveryStarter, map.Id))
                return false;
            if (node.EndlessGameplay)
            {
                if (!CanOfferEndlessSlot(map, node)) return false;
                if (node.Trigger != NodeTrigger.Wild || !node.RequiresCapture) return true;
                var divine = EndlessDivineSpecies(map, node);
                return divine != null && (UsesInterconnectedPostgame(map) ||
                    !Progress.HasAcquiredScenarioMonster(divine.Id, _recoveryStarter));
            }
            if (IsStandaloneDivineChallenge(node) && Progress.HasAcquiredScenarioMonster(node.FixedMonster.Id, _recoveryStarter))
                return false;
            if (!ExplorationContent || ScenariosEnabled)
            {
                if (!IsStandaloneGameplayNode(map, node)) return false;
                if (!node.StandaloneGameplay && node.Trigger == NodeTrigger.Boss)
                    return IsWorldUnlocked(map) && !Progress.HasCompleted(map.Id, node.Id);
            }
            if (node.RespawnPolicy != WildRespawnPolicy.Legacy) return ConfiguredEncounterAvailable(map, node);
            if (node.IsFiniteWild && (Progress.HasCompleted(map.Id, node.Id) ||
                !node.StandaloneGameplay && !string.IsNullOrEmpty(node.RequiredStoryFlag) && !Progress.HasStoryFlag(node.RequiredStoryFlag))) return false;
            // A retired side quest leaves its stretch of road in place, with nothing to do on it.
            if (!node.StandaloneGameplay && IsRetiredAdventureNode(map, node)) return false;
            // An expansion investigation can reuse a landing credited by an older save.
            var activity = GetAdventureActivity(map, node);
            if (activity != null)
                return !node.IsFiniteWild || IsUnlocked(map, node);
            // Repair only this already-earned treasure's own missing milestone.
            // Complete applies its flag outside the first-reward block.
            if (node.Trigger == NodeTrigger.Treasure && !node.AllowReplay &&
                Progress.HasCompleted(map.Id, node.Id) &&
                !node.StandaloneGameplay &&
                !string.IsNullOrWhiteSpace(node.GrantedStoryFlag) &&
                !Progress.HasStoryFlag(node.GrantedStoryFlag)) return true;
            if (node.PracticeReserve && node.Trigger == NodeTrigger.Wild && node.AllowReplay) return true;
            if (node.Trigger == NodeTrigger.Wild) return !Progress.IsWildDepleted(map.Id, node.Id) &&
                (!Progress.HasCompleted(map.Id, node.Id) || node.AllowReplay);
            if (!node.StandaloneGameplay && node.StoryPhases != null && node.StoryPhases.Length > 0)
                return GetActiveStoryPhase(map, node) != null;
            return !Progress.HasCompleted(map.Id, node.Id) || node.AllowReplay;
        }

        public bool IsNodeVisible(MapDefinition map, MapNodeDefinition node)
        {
            ValidateNode(map, node);
            if (node.IsRetired) return false;
            if (!string.IsNullOrEmpty(node.ScenarioEncounterId)) return ScenariosEnabled && HasScenarioNodeEvent(map, node);
            return !node.HideUntilUnlocked || Progress.HasCompleted(map.Id, node.Id) || IsUnlocked(map, node);
        }

        public MonsterDefinition GetWildPreview(MapDefinition map, MapNodeDefinition node, int seed)
        {
            ValidateNode(map, node);
            if (node.Trigger != NodeTrigger.Wild || !node.HasValidWildFormConfiguration || !HasNodeEvent(map, node)) return null;
            if (!string.IsNullOrEmpty(node.ScenarioEncounterId))
            {
                var configured = ScenarioEncounterFor(map, node)?.Monster;
                return configured != null && !configured.IsRetired ? configured : null;
            }
            if (IsEndlessSlot(map, node) && node.RequiresCapture) return EndlessDivineSpecies(map, node);
            if (IsRegionalPostgameSlot(Progress, map, node)) return EndlessWildSpecies(map, node);
            if (node.FixedMonster != null)
                return !node.FixedMonster.IsRetired && (node.FixedMonster.Kind == MonsterKind.Wild || IsStandaloneDivineChallenge(node))
                    ? node.FixedMonster : null;
            if (IsEndlessSlot(map, node)) return EndlessWildSpecies(map, node);
            MonsterDefinition[] pool = node.WildPool != null && node.WildPool.Length > 0 ? node.WildPool : map.EncounterPool;
            if (node.PracticeReserve && Progress.HasCompleted(map.Id, node.Id)) pool = map.EncounterPool;
            // All views and retries resolve the same individual, independent of a screen's transient seed.
            if (pool == null || pool.Length == 0) throw new InvalidOperationException("The region needs a wild encounter pool.");
            foreach (MonsterDefinition monster in pool)
                if (monster == null || !ValidMonsterId(monster.Id)) throw new InvalidOperationException("Every encounter pool entry needs a valid monster.");
            var available = Array.Exists(pool, monster => monster.IsRetired || monster.Kind != MonsterKind.Wild)
                ? Array.FindAll(pool, monster => !monster.IsRetired && monster.Kind == MonsterKind.Wild) : pool;
            return BaggedWildSpecies(map,node,available);
        }

        private static bool IsStandaloneDivineChallenge(MapNodeDefinition node) =>
            node.StandaloneGameplay && node.Trigger == NodeTrigger.Wild && node.RequiresCapture &&
            node.FixedMonster?.Kind == MonsterKind.Divine;

        internal string GetCrossWorldTravelBlockedReason()
        {
            if (!string.IsNullOrEmpty(_loadError)) return _loadError;
            if (HasPendingBattle) return "Resume the saved encounter before changing worlds.";
            if (Encounter != null) return "Finish or cancel the current encounter before travelling.";
            return IsTravelling ? "Wait until your companion reaches the current destination." : string.Empty;
        }

        public bool TryUsePortal(MapDefinition source, MapNodeDefinition node, MapDefinition destination) =>
            TryUsePortal(source, node, destination, false);

        internal bool TryGetPortalArrival(MapDefinition source, MapNodeDefinition node, MapDefinition destination,
            bool fromPlatformer, out MapNodeDefinition arrival, out string error)
        {
            ValidateNode(source, node);
            ValidateMap(destination);
            arrival = null;
            bool convergence = IsEndlessConvergencePassage(source, node, destination, fromPlatformer);
            if (node.Trigger != NodeTrigger.Portal || node.TargetWorldId != destination.Id || source.Id == destination.Id && !convergence)
            {
                error = "This passage has no valid destination.";
                return false;
            }
            if (convergence && Progress.Endless?.Depth == int.MaxValue)
            {
                error = "This convergence has reached its saved depth limit.";
                return false;
            }
            if (Progress.CurrentMapId != source.Id || (!fromPlatformer && GetCurrentNode(source) != node))
            {
                error = "Reach the passage before travelling.";
                return false;
            }
            error = GetCrossWorldTravelBlockedReason();
            if (error.Length > 0) return false;
            if (!CanReachPlatformerLocation(source, node, out error)) return false;
            if (convergence && !ConvergenceBossResolved(source))
            {
                error = "Defeat this convergence's boss to reach the next depth.";
                return false;
            }
            error = GetWorldLockedReason(destination);
            if (error.Length > 0) return false;

            string remembered = fromPlatformer ? Progress.GetCurrentNodeId(destination.Id) : null;
            if (!string.IsNullOrEmpty(remembered) && FindNode(destination, remembered) == null)
            {
                error = "This passage cannot restore the saved arrival checkpoint.";
                return false;
            }
            string targetId = string.IsNullOrEmpty(node.TargetNodeId) ? remembered : node.TargetNodeId;
            arrival = string.IsNullOrEmpty(targetId) ? GetCurrentNode(destination) : FindNode(destination, targetId);
            if (arrival == null || string.IsNullOrWhiteSpace(arrival.Id))
            {
                error = "This passage has no available arrival checkpoint.";
                return false;
            }
            return true;
        }

        internal bool TryUsePortal(MapDefinition source, MapNodeDefinition node, MapDefinition destination, bool fromPlatformer)
        {
            if (!TryGetPortalArrival(source, node, destination, fromPlatformer, out var arrival, out string error))
            {
                LastError = error;
                return false;
            }

            WorldProgress updated = Progress.Copy();
            var phase = GetActiveStoryPhase(source, node);
            if (!IsPostgameAdventureActive && ScenariosEnabled) updated.CompleteScenarioLocation(source.Id, node.Id);
            else if (!IsPostgameAdventureActive && ExplorationContent) CompleteConfiguredNode(updated, source, node);
            if (phase != null) updated.GrantStoryFlag(phase.GrantedStoryFlag);
            if (fromPlatformer)
            {
                var previous = GetCurrentNode(source);
                updated.SetCurrentNode(source.Id, node.Id);
                if (previous != node) updated.SetFacing(source.Id, FacingBetween(source, previous, node));
            }
            if (fromPlatformer && source.Id != destination.Id) QueueRealmArrival(updated, destination);
            PreparePostgameArrival(updated, destination, source.Id != destination.Id);
            if (updated.Endless?.PostgameActive != true)
                updated.ClearWildDepletion(source.Id, worldChanged: source.Id != destination.Id);
            updated.SetCurrentMap(destination.Id);
            updated.SetCurrentNode(destination.Id, arrival.Id);
            if (IsEndlessConvergencePassage(source, node, destination, fromPlatformer))
                AdvanceEndlessConvergence(updated, source, arrival.Id);
            else UpdateEndlessCheckpoint(updated, destination, arrival.Id);
            if (!TrySave(updated)) return false;
            Progress = updated;
            return true;
        }

        public bool IsWorldUnlocked(MapDefinition map)
        {
            return string.IsNullOrEmpty(GetWorldLockedReason(map));
        }

        // Standing in a world, holding a saved checkpoint there or having completed any of its locations.
        private static bool HasReachedWorld(WorldProgress progress, string mapId)
        {
            if (progress.CurrentMapId == mapId || !string.IsNullOrEmpty(progress.GetCurrentNodeId(mapId))) return true;
            string prefix = WorldProgress.NodeKey(mapId, string.Empty);
            foreach (string completed in progress.CompletedNodes)
                if (completed.StartsWith(prefix, StringComparison.Ordinal)) return true;
            return false;
        }

        public string GetWorldLockedReason(MapDefinition map)
        {
            ValidateMap(map);
            if (TryGetCampaignLockedReason(map, Progress, out string reason)) return reason;
            if (ScenariosEnabled) return Progress.IsScenarioWorldUnlocked(map.Id) ? string.Empty : "Complete the earlier world's main quest to unlock this world.";
            if (string.IsNullOrWhiteSpace(map.RequiredWorldId) || HasReachedWorld(Progress, map.Id))
                return string.Empty;
            if (!ExplorationContent)
                return HasReachedWorld(Progress, map.RequiredWorldId) ? string.Empty : "Reach the previous world to unlock this one.";
            string requiredNode = string.IsNullOrWhiteSpace(map.RequiredWorldNodeId)
                ? "guardian" : map.RequiredWorldNodeId;
            if (Progress.HasCompleted(map.RequiredWorldId, requiredNode) && HasCompletedWorldStory(map.RequiredWorldId))
                return string.Empty;
            string name = map.RequiredWorldId == "verdant-reach" ? "Verdant Reach" :
                map.RequiredWorldId == "tideglass-coast" ? "Tideglass Coast" :
                map.RequiredWorldId == "emberfall-peaks" ? "Emberfall Peaks" : map.RequiredWorldId;
            return "Complete the main story and defeat the guardian of " + name + " to unlock this world.";
        }

        public bool IsWorldCompleted(MapDefinition map)
        {
            ValidateMap(map);
            if (CampaignWorldIndex(map) >= 0) return IsCampaignWorldCompleted(map, Progress);
            if (ScenariosEnabled) return Progress.IsScenarioWorldCompleted(map.Id);
            if (map.Nodes != null)
                foreach (MapNodeDefinition node in map.Nodes)
                    if (node != null && node.Trigger == NodeTrigger.Boss && Progress.HasCompleted(map.Id, node.Id) && HasCompletedWorldStory(map.Id))
                        return true;
            return false;
        }

        public string GetLockedReason(MapDefinition map, MapNodeDefinition node)
        {
            ValidateNode(map, node);
            if (IsRegionalPostgameSlot(Progress, map, node))
                return node.EndlessGameplay && !ScenarioConditions.Evaluate(node.GameplayRequirements, Progress, _recoveryStarter, map.Id)
                    ? "Complete the discovery requirements for this location." : GetWorldLockedReason(map);
            if (node.EndlessGameplay && !map.IsEndless) return "Enter the interconnected postgame to visit this location.";
            bool independent = node.StandaloneGameplay && IsStandaloneGameplayNode(map, node);
            if (ScenariosEnabled && (!independent || ScenarioOwnsNode(map, node))) return GetWorldLockedReason(map);
            if (independent && !ScenarioConditions.Evaluate(node.GameplayRequirements, Progress, _recoveryStarter, map.Id))
                return "Complete the discovery requirements for this location.";
            if (!independent)
            {
                if (!ExplorationContent) return string.Empty;
                string adventureReason = AdventureNodeLockedReason(map, node);
                if (adventureReason.Length > 0) return adventureReason;
            }
            string worldReason = GetWorldLockedReason(map);
            if (!string.IsNullOrEmpty(worldReason)) return worldReason;
            var requirements = new List<string>();
            if (node.PrerequisiteNodeIds != null)
                foreach (string prerequisite in node.PrerequisiteNodeIds)
                {
                    MapNodeDefinition required = FindNode(map, prerequisite);
                    if (string.IsNullOrWhiteSpace(prerequisite) ||
                        (required != null ? !IsGameplayLocationCompleted(Progress, map, required) : !Progress.HasCompleted(map.Id, prerequisite)))
                    {
                        requirements.Add("Complete " + (required != null && !string.IsNullOrWhiteSpace(required.Title)
                            ? required.Title : string.IsNullOrWhiteSpace(prerequisite) ? "the required location" : prerequisite) + ".");
                    }
                }
            if (!independent && !string.IsNullOrWhiteSpace(node.RequiredStoryFlag) &&
                !Progress.HasStoryFlag(node.RequiredStoryFlag))
            {
                string storyTitle = null;
                if (map.Nodes != null)
                    foreach (MapNodeDefinition source in map.Nodes)
                        if (source != null && GrantsFlag(source, node.RequiredStoryFlag) &&
                            !string.IsNullOrWhiteSpace(source.Title))
                        {
                            storyTitle = source.Title;
                            break;
                        }
                requirements.Add(storyTitle != null ? "Finish " + storyTitle + "." : "Continue the region story.");
            }

            return string.Join(" ", requirements);
        }

        public MapNodeDefinition GetCurrentNode(MapDefinition map)
        {
            ValidateMap(map);
            MapNodeDefinition saved = FindNode(map, Progress.GetCurrentNodeId(map.Id));
            if (saved != null && !string.IsNullOrWhiteSpace(saved.Id))
                return saved;
            if (map.Nodes != null)
                foreach (MapNodeDefinition node in map.Nodes)
                    if (node != null && !string.IsNullOrWhiteSpace(node.Id))
                        return node;
            return null;
        }

        public bool CanTravelTo(MapDefinition map, MapNodeDefinition node, out string reason) =>
            CanTravelTo(map, node, true, out reason);

        /// <summary>Checks story and encounter rules for a location reached in an authored platformer course.</summary>
        public bool CanReachPlatformerLocation(MapDefinition map, MapNodeDefinition node, out string reason) =>
            CanTravelTo(map, node, false, out reason);

        private bool CanTravelTo(MapDefinition map, MapNodeDefinition node, bool requireMapEdge, out string reason)
        {
            ValidateNode(map, node);
            string orderReason = !requireMapEdge && Progress.HasStoryFlag(AdventureFlags.Initialized) && !PostgameRules.IsLegacy(Progress)
                ? MainActivityOrderReason(GetAdventureActivity(map, node)) : string.Empty;
            if (!IsWorldUnlocked(map))
                reason = GetWorldLockedReason(map);
            else if (IsTravelling)
                reason = "Wait until your companion reaches the current destination.";
            else if (Encounter != null || HasPendingBattle)
                reason = "Finish or cancel the current encounter before travelling.";
            else if (!string.IsNullOrEmpty(orderReason))
                reason = orderReason;
            else if (!Progress.HasCompleted(map.Id, node.Id) && !IsUnlocked(map, node))
                reason = GetLockedReason(map, node);
            else
            {
                MapNodeDefinition current = GetCurrentNode(map);
                if (current == null)
                    reason = "This region needs an entry location.";
                else if (!requireMapEdge || ReferenceEquals(current, node) ||
                    (HasNeighbor(current, node.Id) && HasNeighbor(node, current.Id)))
                {
                    reason = string.Empty;
                    return true;
                }
                else
                    reason = "Follow a directly connected path from " + current.Title + ".";
            }
            return false;
        }

        public bool TryBeginTravel(MapDefinition map, string nodeId) => TryBeginTravel(map, nodeId, true);

        /// <summary>Reserves a physically reached platformer location using the existing save transaction.</summary>
        public bool TryBeginPlatformerTravel(MapDefinition map, string nodeId) => TryBeginTravel(map, nodeId, false);

        private bool TryBeginTravel(MapDefinition map, string nodeId, bool requireMapEdge)
        {
            ValidateMap(map);
            MapNodeDefinition node = FindNode(map, nodeId);
            if (node == null)
            {
                LastError = "The selected location does not belong to this region.";
                return false;
            }
            if (!CanTravelTo(map, node, requireMapEdge, out string reason))
            {
                LastError = reason;
                return false;
            }
            _travelMap = map;
            MapNodeDefinition current = GetCurrentNode(map);
            _travelFacing = current == node ? Progress.GetFacing(map.Id) : FacingBetween(map, current, node);
            TravelTarget = node;
            LastError = _loadError ?? string.Empty;
            return true;
        }

        public bool ArriveAtNode()
        {
            if (!IsTravelling)
            {
                CancelTravel();
                LastError = "There is no destination to arrive at.";
                return false;
            }
            WorldProgress updated = Progress.Copy();
            if (!IsPostgameAdventureActive && GetCurrentNode(_travelMap) != TravelTarget)
                updated.ClearWildDepletion(_travelMap.Id);
            updated.SetCurrentMap(_travelMap.Id);
            updated.SetCurrentNode(_travelMap.Id, TravelTarget.Id);
            UpdateEndlessCheckpoint(updated, _travelMap, TravelTarget.Id);
            updated.RecordGameplayDiscovery(_travelMap.Id, TravelTarget.Id);
            updated.SetFacing(_travelMap.Id, _travelFacing);
            // A failed arrival must release the reservation so the view can restore the saved position.
            CancelTravel();
            if (!TrySave(updated))
                return false;
            Progress = updated;
            return true;
        }

        public void CancelTravel()
        {
            _travelMap = null;
            TravelTarget = null;
        }

        public NodeVisitResult VisitNode(MapDefinition map, string nodeId, int seed)
        {
            if(HasPendingItemBattle && Encounter==null)
            {LastError="Resume the saved battle before entering another encounter.";return NodeVisitResult.Locked;}
            ValidateMap(map);
            MapNodeDefinition node = FindNode(map, nodeId);
            if (node == null)
                throw new ArgumentException("The selected location does not belong to this region.", nameof(nodeId));
            if (IsRegionalPostgameSlot(Progress, map, node) && Progress.CurrentMapId != map.Id)
            {
                LastError = "Enter this postgame world before visiting its encounter.";
                return NodeVisitResult.Locked;
            }
            if (!node.HasValidRespawnPolicy)
            {
                LastError = "This encounter has invalid respawn settings.";
                return NodeVisitResult.Locked;
            }
            if (!IsWorldUnlocked(map))
            {
                LastError = GetWorldLockedReason(map);
                return NodeVisitResult.Locked;
            }
            if (IsTravelling)
            {
                LastError = "Reach your destination before entering its event.";
                return NodeVisitResult.Locked;
            }
            if (Encounter != null)
            {
                LastError = "Finish or cancel the current encounter before visiting another location.";
                return NodeVisitResult.Locked;
            }
            if (!ReferenceEquals(GetCurrentNode(map), node))
            {
                LastError = "Travel to this location before entering its event.";
                return NodeVisitResult.Locked;
            }
            if (!HasNodeEvent(map, node))
            {
                LastError = _loadError ?? string.Empty;
                // A road landing of a retired main act is plain road: passing it still counts, quietly, for the original road order.
                if (node.Trigger == NodeTrigger.None && IsRetiredAdventureNode(map, node) && !Progress.HasCompleted(map.Id, node.Id)) CompleteNode(map, node);
                return NodeVisitResult.Empty;
            }
            // Earlier completed locations can replay after new stops are inserted into their route.
            if (!Progress.HasCompleted(map.Id, node.Id) && !IsUnlocked(map, node))
            {
                LastError = GetLockedReason(map, node);
                return NodeVisitResult.Locked;
            }

            if (node.Trigger == NodeTrigger.Wild && !node.HasValidWildFormConfiguration)
            {
                LastError = "This habitat has an invalid evolution form configuration.";
                return NodeVisitResult.Locked;
            }
            LastError = _loadError ?? string.Empty;
            if (!PreparePostgameInteraction(map, node)) return NodeVisitResult.Locked;
            if (!IsEndlessSlot(map, node) && ScenarioOwnsNode(map, node)) return VisitScenarioNode(map, node);
            switch (node.Trigger)
            {
                case NodeTrigger.None:
                    CompleteNode(map, node);
                    return NodeVisitResult.Empty;
                case NodeTrigger.Treasure:
                    return CompleteNode(map, node) ? NodeVisitResult.Empty : NodeVisitResult.Locked;
                case NodeTrigger.Portal:
                    return NodeVisitResult.Portal;
                case NodeTrigger.Npc:
                    return NodeVisitResult.Dialogue;
                case NodeTrigger.Trainer:
                case NodeTrigger.Boss:
                    if (!TryGetEncounterTeam(map, node, out var trainerTeam, out string trainerError))
                        throw new InvalidOperationException(trainerError);
                    Encounter = new EncounterContext(map, node, trainerTeam[0].Monster, trainerTeam[0].Level, savedStage: trainerTeam[0].Stage);
                    if (IsEndlessSlot(map, node)) Encounter.EndlessOccurrenceId = EndlessOccurrenceId(map, node);
                    return NodeVisitResult.Battle;
                case NodeTrigger.Wild:
                    var wild = GetWildPreview(map, node, seed);
                    if (wild == null) return NodeVisitResult.Empty;
                    var wildEncounter = CreateWildEncounter(map, node, wild);
                    Encounter = wildEncounter;
                    return NodeVisitResult.Battle;
                default:
                    throw new InvalidOperationException("The location trigger is unsupported.");
            }
        }

        public bool CompleteNode(MapDefinition map, MapNodeDefinition node)
        {
            ValidateNode(map, node);
            bool campaign = CampaignWorldIndex(map) >= 0;
            bool standalone = IsStandaloneGameplayNode(map, node);
            if ((campaign || standalone) && (node.Trigger == NodeTrigger.Boss || node.Trigger == NodeTrigger.Trainer || node.Trigger == NodeTrigger.Wild))
                return CommerceFail("Resolve the battle to complete this encounter.");
            bool campaignMilestone = node.Id == map.CampaignCompletionNodeId && campaign;
            if (campaignMilestone && (Progress.CurrentMapId != map.Id || GetCurrentNode(map) != node || node.Trigger == NodeTrigger.Portal))
                return CommerceFail("Reach the current chapter's completion location.");
            if (ScenariosEnabled && !IsEndlessSlot(map, node) && node.Trigger != NodeTrigger.None && node.Trigger != NodeTrigger.Portal &&
                (!standalone || ScenarioOwnsNode(map, node)))
                return CommerceFail("Complete the current scenario action to resolve this location.");
            if (node.Trigger == NodeTrigger.Treasure)
            {
                if (!ExplorationContent && !standalone) return CommerceFail("This chest is unavailable.");
                if (standalone && (Progress.CurrentMapId != map.Id || GetCurrentNode(map) != node))
                    return CommerceFail("Reach this chest before opening it.");
                if (!PreparePostgameInteraction(map, node)) return false;
                if (IsEndlessSlot(map, node) && !IsGameplayLocationCompleted(Progress, map, node) && !HasNodeEvent(map, node))
                    return CommerceFail("This chest is unavailable in the current convergence.");
            }
            if (!IsWorldUnlocked(map) ||
                (!Progress.HasCompleted(map.Id, node.Id) && !IsUnlocked(map, node)))
            {
                LastError = GetLockedReason(map, node);
                return false;
            }

            if (node.Trigger == NodeTrigger.Treasure && !IsGameplayLocationCompleted(Progress, map, node) &&
                !node.HasValidTreasureRewards(CommerceCatalog.Load()))
            {
                LastError = "This chest has invalid reward configuration.";
                return false;
            }

            WorldProgress updated = Progress.Copy();
            updated.SetCurrentMap(map.Id);
            NodeStoryPhase phase = GetActiveStoryPhase(map, node);
            bool newChestReward = node.Trigger == NodeTrigger.Treasure && !IsGameplayLocationCompleted(Progress, map, node);
            if (ScenariosEnabled && !standalone) updated.CompleteScenarioLocation(map.Id, node.Id);
            else CompleteConfiguredNode(updated, map, node);
            if (newChestReward) AddDevelopmentAdOffer(updated, Core.Advertising.AdOpportunity.ExplorationChest);
            if (phase != null) updated.GrantStoryFlag(phase.GrantedStoryFlag);
            if (!TrySave(updated))
                return false;
            Progress = updated;
            return true;
        }

        public bool ResolveEncounter(bool victory, bool captured)
            => HasPendingBattle || _activeBattle!=null && ReferenceEquals(Encounter,_activeBattleEncounter) ? CommerceFail("Resolve the authoritative battle result instead.") : ResolveEncounterCore(victory, captured, null);

        private bool ResolveEncounterCore(bool victory, bool captured, BattleState battle, WorldProgress prepared = null)
        {
            if (Encounter == null)
            {
                LastError = "There is no pending encounter to resolve.";
                return false;
            }
            if (!IsValidPendingEncounter())
            {
                LastError = "The pending encounter needs a valid world, location and monster.";
                return false;
            }
            if (!string.IsNullOrEmpty(Encounter.Node.ScenarioEncounterId) && battle == null)
                return CommerceFail("Scenario encounters require the authoritative battle result.");
            bool endless = IsEndlessSlot(Encounter.Map, Encounter.Node);
            if (battle == null && victory && (endless || Encounter.Node.Trigger == NodeTrigger.Boss &&
                CampaignWorldIndex(Encounter.Map) >= 0 || GameplayStory(Encounter.Map.Id)?.GameplayObjectives?.Length > 0))
                return CommerceFail("Finish the battle before recording gameplay progress.");
            if (captured && (!victory || Encounter.IsTrainer))
            {
                LastError = "Only a victorious wild capture can join the collection.";
                return false;
            }
            if (captured && Encounter.Enemy.IsRetired)
            {
                LastError = "This companion is unavailable.";
                return false;
            }
            var scenarioEncounter = ScenarioEncounterFor(Encounter.Map, Encounter.Node);
            if (!Encounter.Node.HasValidRespawnPolicy) return CommerceFail("This encounter has invalid respawn settings.");
            bool scenarioRewardClaimed = scenarioEncounter != null && Progress.HasScenarioEncounterResolved(scenarioEncounter.Id, Encounter.ScenarioOccurrenceId);
            bool firstVictory = scenarioEncounter != null ? !scenarioRewardClaimed : !IsGameplayLocationCompleted(Progress, Encounter.Map, Encounter.Node);
            bool rewardAllowed = scenarioEncounter != null ? !scenarioRewardClaimed : Encounter.Node.StandaloneGameplay ||
                !Progress.HasCommerceClaim("legacy-rewards-before-reset-retired");
            // An older replay checkpoint can outlive the conversion of this individual to a finite encounter.
            bool terminalEncounter = Encounter.Node.IsFiniteWild || Encounter.Node.RespawnPolicy == WildRespawnPolicy.Once;
            if (!endless && scenarioEncounter == null && terminalEncounter && Progress.HasCompleted(Encounter.Map.Id, Encounter.Node.Id))
            { victory = false; captured = false; }
            if (captured)
            {
                string capacity = CollectionCapacityError(Encounter.Enemy, Encounter.StarterId, _battleCollectionCatalog);
                if (capacity.Length > 0) { LastError = capacity; return false; }
            }

            WorldProgress updated = prepared ?? Progress.Copy();
            updated.SetCurrentMap(Encounter.Map.Id);
            updated.PendingItemBattle = null;
            updated.SetCurrentNode(Encounter.Map.Id, Encounter.Node.Id);
            updated.SeeMonster(Encounter.Enemy.Id);
            string completedBeat = null;
            if (victory)
            {
                if (battle != null && !UsesInterconnectedPostgame(Encounter.Map))
                    updated.RecordGameplayBattle(Encounter.Map.Id, Encounter.Node.Id, Encounter.Enemy.Id, !Encounter.IsTrainer, captured);
                if (!endless && scenarioEncounter == null && Encounter.Node.Trigger == NodeTrigger.Wild &&
                    Encounter.Node.RespawnPolicy == WildRespawnPolicy.Legacy)
                    updated.DepleteWild(Encounter.Map.Id, Encounter.Node.Id);
                if (!endless && scenarioEncounter == null && firstVictory && (Encounter.Node.IsFiniteWild || Encounter.Node.PracticeReserve))
                    updated.RecordWildOutcome(Encounter.Map.Id, Encounter.Node.Id, captured);
                if (scenarioEncounter != null && rewardAllowed)
                    updated.AddCoins(scenarioEncounter.RespawnPolicy == ScenarioEncounterRespawnPolicy.RepeatableTraining &&
                        Progress.GetScenarioCounter("encounter-resolved:" + scenarioEncounter.Id) > 0
                        ? RepeatEncounterCoins() : Math.Max(0, Encounter.Node.RewardCoins));
                if (!endless && scenarioEncounter == null && rewardAllowed && !firstVictory && !terminalEncounter)
                    updated.AddCoins(RepeatEncounterCoins());
                NodeStoryPhase phase = GetActiveStoryPhase(Encounter.Map, Encounter.Node);
                if (endless) CompleteEndlessSlot(updated, Encounter.Map, Encounter.Node, challenge: battle.Challenge);
                else if (scenarioEncounter != null) updated.CompleteScenarioLocation(Encounter.Map.Id, Encounter.Node.Id);
                else updated.Complete(Encounter.Map, Encounter.Node, rewardCoins: !rewardAllowed ? 0 : (int?)null);
                // A battle step of the main story finishes with this same save, before the world is judged complete.
                if (!endless && scenarioEncounter == null) completedBeat = GrantChallengeBeat(updated, Encounter.Map, Encounter.Node);
                if(!endless && scenarioEncounter == null && firstVictory && Encounter.Node.Trigger==NodeTrigger.Boss)
                {
                    updated.GrantStoryFlag(WorldUnlockEarnedFlag(Encounter.Map.Id,Encounter.Node.Id));
                    SnapshotWorldUnlockHistory(Progress,updated,Encounter.Map.Id,Encounter.Node.Id);
                    ClaimWorldCompletion(updated,Encounter.Map);
                }
                if (phase != null) updated.GrantStoryFlag(phase.GrantedStoryFlag);
                if (rewardAllowed && battle != null && battle.Victory)
                {
                    bool repeat = !firstVictory || scenarioEncounter != null &&
                        scenarioEncounter.RespawnPolicy == ScenarioEncounterRespawnPolicy.RepeatableTraining && Progress.GetScenarioCounter("encounter-resolved:" + scenarioEncounter.Id) > 0;
                    int reward = BattleExperienceDistribution.EncounterReward(battle, Encounter.Node.Trigger, repeat);
                    // Explicit first-win EXP budgets also belong to automatic gameplay objectives.
                    // Unconfigured encounters retain their ordinary reward in ForFirstVictory.
                    // A regenerated postgame slot cannot reclaim its lifetime campaign milestone.
                    if (reward > 0 && firstVictory && !repeat &&
                        (scenarioEncounter != null || !Progress.HasCompleted(Encounter.Map.Id, Encounter.Node.Id)))
                        reward = CampaignBattleExperience.ForFirstVictory(Encounter.Map, Encounter.Node,
                            Progress.GetMonsterExperience(battle.GetPartyMember(0).Id), reward, scenarioEncounter == null);
                    int[] shares = BattleExperienceDistribution.Calculate(reward, battle, Progress);
                    for (int i = 0; i < shares.Length; i++)
                        if (shares[i] > 0) updated.AddMonsterExperience(battle.GetPartyMember(i).Definition, shares[i]);
                }
            }
            if (captured)
            {
                // Any successful capture ends the first-capture lesson's target, in this same atomic save.
                updated.ClaimCommerce(TutorialCaptureClaim);
                // A starter or previously trained species retains its own progression when captured.
                bool newlyCaptured = updated.Capture(Encounter.Enemy.Id);
                if (newlyCaptured &&
                    Encounter.Enemy.Id != Encounter.CompanionId && Encounter.Enemy.Id != Encounter.StarterId)
                {
                    bool hasProgress = updated.MonsterExperience.ContainsKey(Encounter.Enemy.Id);
                    int acquiredLevel = Encounter.Enemy.ResolveAcquiredLevel(Encounter.Level);
                    updated.InitializeMonsterExperience(Encounter.Enemy.Id, acquiredLevel);
                    if (!hasProgress) updated.SetCapturedMonsterForm(Encounter.Enemy,
                        battle != null ? battle.EnemyStage : Encounter.Stage, acquiredLevel);
                }
            }
            if (captured && Encounter.Enemy.Id != Encounter.StarterId && !WasCaptured(Encounter.Enemy.Id))
            {
                var enemy = Encounter.Enemy;
                bool returning = enemy.Id == Encounter.CompanionId || Progress.HasSavedSkillSlots(enemy.Id) ||
                    Progress.MonsterExperience.ContainsKey(enemy.Id);
                if (!returning)
                {
                    int encounterSeed = battle?.EnemySkillSeed ?? 0;
                    updated.SetSkillSeed(enemy.Id, encounterSeed > 0 ? encounterSeed :
                        SkillLearning.Seed(updated.GetSkillSeed(enemy.Id), Encounter.Node.Id));
                    updated.InitializeInstanceSkills(enemy, battle?.EnemyInstanceSkillUnlocks);
                }
                updated.MaterializeSkills(enemy);
                if (!returning && battle != null) updated.SetCapturedSkillLoadout(enemy, battle.EnemySkills);
            }
            if (!ApplyScenarioBattleResult(updated, battle, victory, captured)) return false;
            if (battle != null)
                for (int i = 0; i < battle.PlayerPartyCount; i++)
                    updated.MaterializeSkills(battle.GetPartyMember(i).Definition);
            else updated.MaterializeSkills(Encounter.CompanionDefinition);
            if (battle != null && Encounter.CompanionDefinition != null)
                PersistBattleParty(updated,battle,true);
            // Derive presentation before committing, then publish only when the existing atomic save succeeds.
            // Only companions whose experience actually changed receive a progression presentation.
            var progression = new List<MonsterProgressionRecord>();
            if (victory && battle != null)
            {
                for (int i = 0; i < battle.PlayerPartyCount; i++)
                {
                    var member = battle.GetPartyMember(i);
                    if (member.Definition != null && updated.GetMonsterExperience(member.Id) > Progress.GetMonsterExperience(member.Id))
                        progression.Add(MonsterProgressionRecord.Create(member.Definition, Progress, updated));
                }
            }
            if(!endless && scenarioEncounter == null && !ApplyAdventureBattleResult(updated,Encounter,battle,victory,captured))return false;
            bool ordinaryAdBattle = battle != null && Encounter.Node.Trigger != NodeTrigger.Boss && Encounter.Enemy.Kind != MonsterKind.Divine;
            if (victory && !captured && rewardAllowed && ordinaryAdBattle)
                AddEarnedAdOffer(updated, Core.Advertising.AdOpportunity.BattleVictory, Math.Max(0, updated.Coins - Progress.Coins), battle);
            if (!endless && victory && (!Encounter.IsTrainer || Encounter.Node.RespawnPolicy != WildRespawnPolicy.Legacy))
                RecordEncounterRespawn(updated, Encounter);
            if (!TrySave(updated, battleCheckpoint: battle != null))
                return false;

            Progress = updated;
            if (battle != null) RecoveryRevision++;
            if (completedBeat != null) _pendingStoryChanges.Add(completedBeat);
            LastBattleProgression = progression.AsReadOnly();
            Encounter = null;
            if (victory && ordinaryAdBattle) AdBattleCompleted?.Invoke();
            return true;
        }

        /// <summary>Commits discovery only once an actual pending battle is shown.</summary>
        public bool RecordEncounterSeen()
        {
            if (!IsValidPendingEncounter())
            {
                LastError = "There is no valid pending encounter to discover.";
                return false;
            }
            if (Progress.HasSeenMonster(Encounter.Enemy.Id))
            {
                LastError = _loadError ?? string.Empty;
                return true;
            }
            WorldProgress updated = Progress.Copy();
            updated.SeeMonster(Encounter.Enemy.Id);
            if (!TrySave(updated)) return false;
            Progress = updated;
            return true;
        }

        /// <summary>Commits only valid species actually presented from this world's encounter pool.</summary>
        public bool RecordVisibleMonsters(MapDefinition map, IEnumerable<string> monsterIds)
        {
            ValidateMap(map);
            if (monsterIds == null)
            { LastError = "Visible companions must be supplied."; return false; }
            var visible = new HashSet<string>(StringComparer.Ordinal);
            foreach (string id in monsterIds)
            {
                bool belongs = false;
                if (ValidMonsterId(id) && map.EncounterPool != null)
                    foreach (MonsterDefinition monster in map.EncounterPool)
                        if (monster != null && monster.Id == id && monster.MaxHp > 0 && monster.Attack > 0)
                        { belongs = true; break; }
                if (!belongs)
                { LastError = "A visible companion must belong to this world's encounter pool."; return false; }
                visible.Add(id);
            }
            bool changed = false;
            foreach (string id in visible) changed |= !Progress.HasSeenMonster(id);
            if (!changed) { LastError = _loadError ?? string.Empty; return true; }
            WorldProgress updated = Progress.Copy();
            foreach (string id in visible) updated.SeeMonster(id);
            if (!TrySave(updated)) return false;
            Progress = updated;
            return true;
        }

        private int RepeatEncounterCoins()
        {
            int chapter=ScenarioCatalog.CampaignChapterIndex(Encounter.Map.Id)+1;
            return chapter>=1&&chapter<=GameBalance.CampaignChapterCount ?
                GameBalance.Current.CampaignCoins(chapter,Encounter.Node.Trigger) :
                GameBalance.Current.RepeatCoins(Encounter.IsTrainer,Encounter.Node.Trigger==NodeTrigger.Boss);
        }

        private bool IsValidPendingEncounter()
        {
            return Encounter != null && Encounter.Map != null && !string.IsNullOrWhiteSpace(Encounter.Map.Id) &&
                Encounter.Node != null && !string.IsNullOrWhiteSpace(Encounter.Node.Id) && Encounter.Enemy != null &&
                ValidMonsterId(Encounter.Enemy.Id) && Encounter.Enemy.MaxHp > 0 && Encounter.Enemy.Attack > 0 &&
                ReferenceEquals(FindNode(Encounter.Map, Encounter.Node.Id), Encounter.Node) && ValidateScenarioCheckpoint(Encounter) &&
                ValidateEndlessEncounter(Encounter) &&
                (Encounter.Node.Trigger == NodeTrigger.Wild || Encounter.Node.Trigger == NodeTrigger.Trainer ||
                 Encounter.Node.Trigger == NodeTrigger.Boss);
        }

        public void CancelEncounter()
        {
            _activeBattle?.CompleteHitPlayback();
            if(HasPendingItemBattle)
            {
                Encounter=null;_activeBattle=null;_activeBattleEncounter=null;
                LastError="Your battle is saved and will resume with your adventure.";return;
            }
            // Preserve injuries when an encounter view is interrupted before a final result.
            if (Encounter?.CompanionDefinition != null && IsMonsterInBattle(Encounter.CompanionId))
            {
                var updated = Progress.Copy();
                PersistBattleParty(updated, _activeBattle, true);
                if (!TrySave(updated)) return;
                Progress = updated;
                RecoveryRevision++;
            }
            Encounter = null;
            LastError = _loadError ?? string.Empty;
        }

        public bool Save()
        {
            return TrySave(Progress);
        }

        private bool TrySave(WorldProgress progress, bool recoveryCheckpoint = false, bool battleCheckpoint = false)
        {
            string recoveryError = _saveRecoveryCheck?.Invoke();
            if (!string.IsNullOrEmpty(recoveryError))
            {
                LastError = recoveryError;
                return false;
            }
            if (!_sessionExperienceCurve.SameCurve(GameBalance.Current.ExperienceCurve))
                return CommerceFail("Restart the journey session after changing the EXP curve. The current save is preserved.");
            if (!string.IsNullOrEmpty(_loadError))
            {
                LastError = _loadError;
                return false;
            }
            if (!ReferenceEquals(progress, Progress) && !TryApplyGameplayObjectives(progress)) return false;
            if (!WorldProgress.ValidScenarioSave(progress.ExportScenarios()))
                return CommerceFail("Scenario progress is invalid. The previous save is preserved.");
            if (_savePath == null)
            {
                LastError = string.Empty;
                return true;
            }

            string temporaryPath = JourneyFileReplacement.TemporarySiblingPath(_savePath);
#if AEVARETH_ADVENTURE_PROFILE
            double writeStarted = Core.AdventurePlaytestProfile.Now;
#endif
            try
            {
                string directory = Path.GetDirectoryName(_savePath);
                if (!string.IsNullOrEmpty(directory))
                    Directory.CreateDirectory(directory);
                var data = new ProgressData
                {
                    version = CurrentSaveVersion,
                    currentMapId = progress.CurrentMapId,
                    completedNodes = ToArray(progress.CompletedNodes),
                    storyFlags = ToArray(progress.StoryFlags),
                    capturedMonsterIds = ToArray(progress.CapturedMonsterIds),
                    seenMonsterIds = ToArray(progress.SeenMonsterIds),
                    depletedWildNodes = ToArray(progress.DepletedWildNodes),
                    coins = progress.Coins,
                    currentNodes = ToPositions(progress),
                    activeMonsterId = progress.ActiveMonsterId,
                    equippedMonsterIds = ToArray(progress.EquippedMonsterIds),
                    monsterExperience = ToExperience(progress.MonsterExperience),
                    monsterForms = new List<MonsterFormAnchor>(progress.MonsterForms).ToArray(),
                    wildEncounterGenerations = new List<WildEncounterGenerationData>(progress.WildEncounterGenerations).ToArray(),
                    divineCaptureFailures = new List<DivineCaptureFailureData>(progress.DivineCaptureFailures).ToArray(),
                    monsterHealth = ToHealth(progress),
                    farmSlots = progress.CopyFarmSlots(),
                    statAllocations = ToAllocations(progress),
                    learnedSkills = ToLearnedSkills(progress),
                    pendingProgression = new List<PendingMonsterProgression>(progress.PendingProgression.Values).ToArray(),
                    skillUses = ToSkillUses(progress),
                    equippedSkills = ToEquippedSkills(progress),
                    skillSeed = progress.SkillSeed,
                    monsterSkillSeeds = ToSkillSeeds(progress),
                    instanceSkillUnlocks = ToInstanceSkills(progress),
                    monsterRecovery = ToRecovery(progress),
                    inventory = ToInventory(progress),
                    commerceTransactions = ToCommerceTransactions(progress),
                    commerceClaims = new List<string>(progress.CommerceClaims).ToArray(),
                    pendingItemBattle = progress.PendingItemBattle?.Copy(),
                    hasPendingItemBattle = progress.PendingItemBattle != null,
                    periodicRewards = ToPeriodicData(progress.Periodic),
                    crystals = progress.Crystals,
                    scenarios = progress.ExportScenarios(),
                    endless = progress.Endless,
                    experienceCurve = _sessionExperienceCurve.Copy()
                };
                using (var stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write,
                           FileShare.None))
                {
                    using (var writer = new StreamWriter(stream, new UTF8Encoding(false), 1024, true))
                    {
                        writer.Write(JsonUtility.ToJson(data, true));
                        writer.Flush();
                    }
                    stream.Flush(true);
                }

                if (File.Exists(_savePath))
                {
                    if (_needsMigrationBackup && _migrationBackupPath == null)
                        _migrationBackupPath = JourneyFileReplacement.BackupRetained(_savePath, "migration");
                    if (battleCheckpoint || recoveryCheckpoint)
                        JourneyFileReplacement.CopyAtomic(_savePath, _savePath + (battleCheckpoint ? ".battle-backup" : ".recovery-backup"));
                    else JourneyFileReplacement.BackupAutosave(_savePath);
                    try { JourneyFileReplacement.ReplaceExisting(temporaryPath, _savePath); }
                    catch (PlatformNotSupportedException exception)
                    { throw new IOException("Atomic save replacement is unavailable. The previous journey has been preserved.", exception); }
                }
                else
                    File.Move(temporaryPath, _savePath);

                _needsMigrationBackup = false;
                LastSaveWriteFailed = false;
                LastError = string.Empty;
                return true;
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException ||
                                              exception is ArgumentException)
            {
                LastSaveWriteFailed = true;
                LastError = "World progress could not be saved: " + exception.Message;
                return false;
            }
            finally
            {
                try
                {
                    if (File.Exists(temporaryPath))
                        File.Delete(temporaryPath);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
#if AEVARETH_ADVENTURE_PROFILE
                Core.AdventurePlaytestProfile.Record(string.IsNullOrEmpty(LastError) ? "world-save" : "world-save-error",
                    progress.GetCurrentNodeId(progress.CurrentMapId), writeStarted, progress);
#endif
            }
        }

        private static void AddOwnedMonster(List<MonsterDefinition> owned, HashSet<string> ids,
            string monsterId, MonsterDefinition[] catalog)
        {
            if (!ValidMonsterId(monsterId) || catalog == null || ids.Contains(monsterId))
                return;
            foreach (MonsterDefinition monster in catalog)
                if (monster != null && !monster.IsRetired && monster.Id == monsterId && monster.MaxHp > 0 && monster.Attack > 0)
                {
                    ids.Add(monsterId);
                    owned.Add(monster);
                    return;
                }
        }

        private static bool ValidMonsterId(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return false;
            foreach (char character in id)
                if (char.IsControl(character)) return false;
            return true;
        }

        private static bool ValidValues(string[] values, bool nodeKeys)
        {
            if (values == null)
                return true;
            foreach (string value in values)
            {
                if (string.IsNullOrWhiteSpace(value))
                    return false;
                if (nodeKeys)
                {
                    int separator = value.IndexOf('/');
                    if (separator <= 0 || separator == value.Length - 1 || value.LastIndexOf('/') != separator)
                        return false;
                }
            }
            return true;
        }

        private static bool ValidPositions(PositionData[] positions)
        {
            if (positions == null) return true;
            var maps = new HashSet<string>(StringComparer.Ordinal);
            foreach (PositionData position in positions)
                if (position == null || string.IsNullOrWhiteSpace(position.mapId) ||
                    string.IsNullOrWhiteSpace(position.nodeId) || !maps.Add(position.mapId))
                    return false;
            return true;
        }

        private static bool ValidExperience(ExperienceData[] records, int maximumExperience)
        {
            if (records == null) return true;
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (ExperienceData record in records)
                if (record == null || !ValidMonsterId(record.monsterId) ||
                    record.experience < 0 || record.experience > maximumExperience ||
                    !ids.Add(record.monsterId))
                    return false;
            return true;
        }

        private static bool ValidSeenMonsters(string[] ids)
        {
            if (ids == null) return true;
            var unique = new HashSet<string>(StringComparer.Ordinal);
            foreach (string id in ids)
                if (!ValidMonsterId(id) || !unique.Add(id)) return false;
            return true;
        }

        private static bool ValidMonsterForms(MonsterFormAnchor[] records, ExperienceData[] experience,
            ExperienceCurveProfile sourceCurve)
        {
            if (records == null) return true;
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var record in records)
            {
                if (record == null || !ValidMonsterId(record.monsterId) || !ids.Add(record.monsterId) ||
                    record.stage < 1 || record.stage > 5 || record.level < 1 || record.level > MonsterGrowth.MaxLevel)
                    return false;
                var saved = Array.Find(experience ?? Array.Empty<ExperienceData>(), value => value.monsterId == record.monsterId);
                if (record.level > sourceCurve.LevelFromExperience(saved?.experience ?? 0)) return false;
            }
            return true;
        }

        private static bool ValidWildEncounterGenerations(WildEncounterGenerationData[] records)
        {
            if (records == null) return true;
            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var record in records)
                if (record == null || !ValidMonsterId(record.mapId) || !ValidMonsterId(record.nodeId) ||
                    record.generation < 0 || record.respawnAtUtcTicks < 0 || record.respawnAtUtcTicks > DateTime.MaxValue.Ticks ||
                    (record.awaitingWorldRevisit || record.respawnAtUtcTicks > 0) && record.generation == 0 ||
                    record.awaitingWorldRevisit && record.respawnAtUtcTicks > 0 ||
                    !keys.Add(WorldProgress.NodeKey(record.mapId, record.nodeId)))
                    return false;
            return true;
        }

        private static ExperienceData[] ToExperience(IEnumerable<KeyValuePair<string, int>> experience)
        {
            var data = new List<ExperienceData>();
            foreach (KeyValuePair<string, int> record in experience)
                data.Add(new ExperienceData { monsterId = record.Key, experience = record.Value });
            return data.ToArray();
        }

        private static PositionData[] ToPositions(WorldProgress progress)
        {
            var data = new List<PositionData>();
            foreach (KeyValuePair<string, string> position in progress.CurrentNodes)
                data.Add(new PositionData { mapId = position.Key, nodeId = position.Value, facing = (int)progress.GetFacing(position.Key) });
            return data.ToArray();
        }

        private static bool ValidFacings(PositionData[] positions)
        {
            if (positions == null) return true;
            foreach (PositionData position in positions)
                if (position == null || position.facing < 0 || position.facing > 3) return false;
            return true;
        }

        private static bool ValidDepleted(string[] keys)
        {
            if (!ValidValues(keys, true)) return false;
            if (keys == null) return true;
            var unique = new HashSet<string>(StringComparer.Ordinal);
            foreach (string key in keys) if (!ValidMonsterId(key) || !unique.Add(key)) return false;
            return true;
        }

        private static bool HasNeighbor(MapNodeDefinition node, string nodeId)
        {
            if (node.NeighborNodeIds != null)
                foreach (string neighbor in node.NeighborNodeIds)
                    if (neighbor == nodeId) return true;
            return false;
        }

        private static bool GrantsFlag(MapNodeDefinition node, string flag)
        {
            if (node.GrantedStoryFlag == flag) return true;
            if (node.StoryPhases != null)
                foreach (NodeStoryPhase phase in node.StoryPhases)
                    if (phase != null && phase.GrantedStoryFlag == flag) return true;
            return false;
        }

        private static string[] ToArray(IReadOnlyCollection<string> values)
        {
            var array = new string[values.Count];
            int index = 0;
            foreach (string value in values)
                array[index++] = value;
            return array;
        }

        private static void ValidateMap(MapDefinition map)
        {
            if (map == null)
                throw new ArgumentNullException(nameof(map));
            if (string.IsNullOrWhiteSpace(map.Id))
                throw new ArgumentException("The region needs an ID.", nameof(map));
        }

        private static void ValidateNode(MapDefinition map, MapNodeDefinition node)
        {
            ValidateMap(map);
            if (node == null)
                throw new ArgumentNullException(nameof(node));
            if (string.IsNullOrWhiteSpace(node.Id) || !ReferenceEquals(FindNode(map, node.Id), node))
                throw new ArgumentException("The location must belong to this region.", nameof(node));
        }

        private static MapNodeDefinition FindNode(MapDefinition map, string nodeId)
        {
            if (map.Nodes != null)
                foreach (MapNodeDefinition node in map.Nodes)
                    if (node != null && node.Id == nodeId)
                        return node;
            return null;
        }
    }
}

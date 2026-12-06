using System;
using System.Collections.Generic;
using System.Linq;

namespace Aevareth.Adventure
{
    public sealed partial class WorldSession
    {
        private RealmAdventureCatalog _gameplayValidationCatalog;
        private int _gameplayStoryRevision, _gameplayCatalogRevision;
        private readonly Dictionary<string, bool> _validGameplayWorlds = new Dictionary<string, bool>(StringComparer.Ordinal);

        private RealmWorldStory GameplayStory(string worldId) =>
            ScenarioCatalog?.WorldStories.FirstOrDefault(story => story != null && story.WorldId == worldId);

        private bool GameplayObjectivesValid(MapDefinition map)
        {
            var catalog = ScenarioCatalog;
            if (_gameplayValidationCatalog != catalog || _gameplayStoryRevision != RealmWorldStory.Revision ||
                _gameplayCatalogRevision != catalog.Revision)
            {
                _gameplayValidationCatalog = catalog;
                _gameplayStoryRevision = RealmWorldStory.Revision;
                _gameplayCatalogRevision = catalog.Revision;
                _validGameplayWorlds.Clear();
            }
            if (!_validGameplayWorlds.TryGetValue(map.Id, out bool valid))
                _validGameplayWorlds[map.Id] = valid = ScenarioValidation.ValidateGameplayObjectives(catalog, map.Id).Count == 0;
            return valid;
        }

        private static bool ObjectivePrerequisitesMet(GameplayObjectiveDefinition objective, string worldId, WorldProgress progress) =>
            (objective.PrerequisiteIds ?? Array.Empty<string>()).All(id => progress.HasGameplayObjective(worldId, id));

        internal bool RequiredGameplayObjectivesMet(MapDefinition map, WorldProgress progress)
        {
            var story = GameplayStory(map.Id);
            if (story?.GameplayObjectives == null || story.GameplayObjectives.Length == 0) return true;
            return GameplayObjectivesValid(map) && story.GameplayObjectives.All(objective =>
                objective.Kind != GameplayObjectiveKind.Main || progress.HasGameplayObjective(map.Id, objective.Id));
        }

        internal string GetGameplayObjective() =>
            GetGameplayObjective(Array.Find(CampaignWorlds, world => world != null && world.Id == Progress.CurrentMapId));

        internal string GetGameplayObjective(MapDefinition map)
        {
            var next = GetGameplayObjectives(map).FirstOrDefault(objective => !objective.Optional && !objective.Completed && objective.Available);
            return next.Title;
        }

        public IReadOnlyList<GameplayObjectiveView> GetGameplayObjectives(MapDefinition map)
        {
            var entries = new List<GameplayObjectiveView>();
            if (map == null || map.IsEndless) return entries;
            var story = GameplayStory(map.Id);
            bool authored = story?.GameplayObjectives?.Length > 0;
            if (!authored && (ExplorationContent || ScenariosEnabled || CampaignWorldIndex(map) < 0) ||
                authored && !GameplayObjectivesValid(map)) return entries;
            bool worldCompleted = IsCampaignWorldCompleted(map, Progress);
            foreach (var objective in story?.GameplayObjectives ?? Array.Empty<GameplayObjectiveDefinition>())
            {
                bool completed = Progress.HasGameplayObjective(map.Id, objective.Id) ||
                    worldCompleted && objective.Kind == GameplayObjectiveKind.Main;
                if (objective.Kind == GameplayObjectiveKind.Hidden && !completed) continue;
                entries.Add(new GameplayObjectiveView(objective.Id, objective.Title, completed,
                    IsWorldUnlocked(map) && ObjectivePrerequisitesMet(objective, map.Id, Progress),
                    objective.Kind != GameplayObjectiveKind.Main, ObjectiveLocation(map, objective), objective.RewardId));
            }
            var boss = CampaignBoss(map);
            if (boss != null)
                entries.Add(new GameplayObjectiveView("boss/" + boss.Id, "Defeat the world boss.",
                    worldCompleted || Progress.HasGameplayEncounterVictory(map.Id, boss.Id), IsWorldUnlocked(map), false, boss.Id));
            if (worldCompleted)
            {
                var destination = CampaignWorlds.FirstOrDefault(world => world != null &&
                    (world.IsEndless || !IsCampaignWorldCompleted(world, Progress)) && IsWorldUnlocked(world));
                string title = destination != null ? "Continue to " + destination.DisplayName + "." : "Explore " + map.DisplayName + ".";
                var passage = ObjectivePassage(map, destination);
                entries.Add(new GameplayObjectiveView("continue/" + (destination?.Id ?? map.Id), title, false, true, false, passage?.Id));
            }
            return entries;
        }

        private string ObjectiveLocation(MapDefinition map, GameplayObjectiveDefinition objective)
        {
            var requirements = objective.Requirements;
            var alternatives = requirements?.Any ?? Array.Empty<ScenarioCondition>();
            // Use the authored order until the player chooses an available alternative.
            foreach (var condition in (requirements?.All ?? Array.Empty<ScenarioCondition>()).Concat(alternatives))
            {
                if (condition.Kind == ScenarioConditionKind.DefeatedEncounter || condition.Kind == ScenarioConditionKind.ResolvedEncounter ||
                    condition.Kind == ScenarioConditionKind.OpenedTreasure || condition.Kind == ScenarioConditionKind.DiscoveredLocation)
                {
                    var node = FindNode(map, condition.Key);
                    if (alternatives.Length == 0 || node != null && IsUnlocked(map, node)) return node?.Id;
                }
                if (condition.Kind == ScenarioConditionKind.DistinctWildEncountersAtLeast)
                    return map.Nodes.FirstOrDefault(node => node != null && node.Trigger == NodeTrigger.Wild &&
                        !node.RequiresCapture && (node.StandaloneGameplay || node.StandaloneWildEncounter) &&
                        !Progress.HasResolvedGameplayWildEncounter(map.Id, node.Id) && HasNodeEvent(map, node) && IsUnlocked(map, node))?.Id;
            }
            return null;
        }

        private MapNodeDefinition ObjectivePassage(MapDefinition map, MapDefinition destination)
        {
            if (destination == null || destination == map) return null;
            int from = CampaignWorldIndex(map), to = CampaignWorldIndex(destination);
            return map.Nodes.FirstOrDefault(node => node != null && !node.IsRetired && node.Trigger == NodeTrigger.Portal &&
                node.TargetWorldId == destination.Id) ?? map.Nodes.FirstOrDefault(node =>
                {
                    if (node == null || node.IsRetired || node.Trigger != NodeTrigger.Portal) return false;
                    int index = Array.FindIndex(CampaignWorlds, world => world != null && world.Id == node.TargetWorldId);
                    return to > from ? index > from && index <= to : index >= to && index < from;
                });
        }

        internal bool TryGetGameplayObjectiveDestination(MapDefinition map, out string nodeId)
        {
            nodeId = GetGameplayObjectives(map).FirstOrDefault(objective => !objective.Optional &&
                !objective.Completed && objective.Available).LocationId;
            return !string.IsNullOrEmpty(nodeId);
        }

        internal bool TryGetCampaignRouteChoice(MapDefinition map, out string objectiveId, out string huntId, out string cacheId)
        {
            objectiveId = huntId = cacheId = null;
            if (map == null || ScenariosEnabled) return false;
            var next = GetGameplayObjectives(map).FirstOrDefault(objective =>
                !objective.Optional && !objective.Completed && objective.Available);
            if (string.IsNullOrEmpty(next.Id)) return false;
            var objective = GameplayStory(map.Id)?.GameplayObjectives.FirstOrDefault(entry => entry.Id == next.Id);
            var alternatives = objective?.Requirements?.Any;
            if (alternatives == null || alternatives.Length != 2) return false;

            foreach (var condition in alternatives)
            {
                var node = FindNode(map, condition.Key);
                if (node == null || !IsNodeVisible(map, node) || !HasNodeEvent(map, node) ||
                    !CanReachPlatformerLocation(map, node, out _)) return false;
                if (node.Trigger == NodeTrigger.Wild &&
                    (condition.Kind == ScenarioConditionKind.ResolvedEncounter || condition.Kind == ScenarioConditionKind.DefeatedEncounter))
                    huntId = node.Id;
                if (node.Trigger == NodeTrigger.Treasure && condition.Kind == ScenarioConditionKind.OpenedTreasure)
                    cacheId = node.Id;
            }
            objectiveId = next.Id;
            return huntId != null && cacheId != null;
        }

        private bool TryApplyGameplayObjectives(WorldProgress updated)
        {
            var story = GameplayStory(updated.CurrentMapId);
            if (story?.GameplayObjectives == null || story.GameplayObjectives.Length == 0) return true;
            var map = Array.Find(CampaignWorlds, world => world != null && world.Id == story.WorldId);
            if (map == null || !GameplayObjectivesValid(map)) return true;

            bool changed, any = false;
            do
            {
                changed = false;
                foreach (var objective in story.GameplayObjectives)
                {
                    if (updated.HasGameplayObjective(map.Id, objective.Id) ||
                        !ObjectivePrerequisitesMet(objective, map.Id, updated) ||
                        !ScenarioConditions.Evaluate(objective.Requirements, updated, _recoveryStarter, map.Id)) continue;
                    string entitlement = "gameplay-objective/" + WorldProgress.NodeKey(map.Id, objective.Id);
                    if (!ApplyScenarioReward(updated, objective.RewardId, entitlement)) return false;
                    updated.RecordGameplayObjective(map.Id, objective.Id);
                    AddEarnedAdOffer(updated, Core.Advertising.AdOpportunity.QuestCompletion);
                    changed = any = true;
                }
            } while (changed);

            if (any && !IsCampaignWorldCompleted(map, Progress)) ClaimWorldCompletion(updated, map);
            return true;
        }
    }

    public readonly struct GameplayObjectiveView
    {
        public readonly string Id, Title, LocationId, RewardId;
        public readonly bool Completed, Available, Optional;
        public GameplayObjectiveView(string id, string title, bool completed, bool available, bool optional, string locationId, string rewardId = null)
        { Id = id; Title = title; Completed = completed; Available = available; Optional = optional; LocationId = locationId; RewardId = rewardId; }
    }
}

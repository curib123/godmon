using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Aevareth.Adventure;
using Aevareth.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Aevareth.Tests.EditMode
{
    public sealed class CampaignFoundationTests
    {
        private string _directory, _path;
        private MapDefinition[] _worlds;
        private RealmAdventureCatalog _fixtureCatalog;
        private MapDefinition _fixtureOrigin;
        private MapDefinition _fixtureLegacyPredecessor;

        [SetUp]
        public void SetUp()
        {
            _directory = Path.Combine(Path.GetTempPath(), "aevareth-campaign-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_directory);
            _path = Path.Combine(_directory, "world.json");
            _worlds = RealmAdventureCatalog.Load().Worlds;
            Assert.That(_worlds, Has.Length.EqualTo(25));
        }

        [TearDown]
        public void TearDown()
        {
            if (_fixtureOrigin != null) Object.DestroyImmediate(_fixtureOrigin);
            if (_fixtureLegacyPredecessor != null) Object.DestroyImmediate(_fixtureLegacyPredecessor);
            if (_fixtureCatalog != null) Object.DestroyImmediate(_fixtureCatalog);
            Directory.Delete(_directory, true);
        }

        [Test]
        public void EveryCampaignWorldHasShortGodMonDialogue()
        {
            var catalog = Resources.Load<StoryDialogueCatalog>(StoryDialogueCatalog.ResourcePath);
            foreach (var world in _worlds.Where(world => !world.IsEndless))
            {
                var lines = catalog.Resolve("godmon/chapter/" + world.Id, null, null, null);
                Assert.That(lines.Length, Is.EqualTo(1), world.Id);
                Assert.That(lines[0].Speaker, Is.EqualTo("Lira"), world.Id);
                Assert.That(lines[0].Text.Length, Is.InRange(20, 220), world.Id);
            }
        }

        [Test]
        public void PresentationReceiptsPersistWithoutChangingWorldOrRewardState()
        {
            const string receipt = "first-atlas";
            var session = Open();
            Assert.That(Invoke(session, "TryAcknowledgeAdventurePresentation", "not a valid identifier"), Is.False);
            Assert.That(File.Exists(_path), Is.False);
            Assert.That(Invoke(session, "TryAcknowledgeAdventurePresentation", receipt), Is.True, session.LastError);
            session = Open();
            Assert.That(Invoke(session, "HasAdventurePresentation", receipt), Is.True);
            Assert.That(session.Progress.CurrentMapId, Is.Empty);
            Assert.That(session.Progress.CompletedNodes, Is.Empty);
            Assert.That(session.Progress.Coins, Is.Zero);
            Assert.That(session.Progress.Crystals, Is.Zero);
            Assert.That(session.IsWorldUnlocked(_worlds[1]), Is.False);
            string saved = File.ReadAllText(_path);
            Assert.That(Invoke(session, "TryAcknowledgeAdventurePresentation", receipt), Is.True);
            Assert.That(File.ReadAllText(_path), Is.EqualTo(saved));
        }

        [Test]
        public void FirstArrivalStaysPendingAcrossReloadAndDoesNotReplayOnAVisit()
        {
            var verdant = _worlds[0];
            var session = Open();
            Assert.That(Invoke(session, "HasPendingRealmArrival", verdant), Is.False);
            Assert.That(session.TryEnterWorld(verdant), Is.True, session.LastError);
            session = Open();
            Assert.That(Invoke(session, "HasPendingRealmArrival", verdant), Is.True);
            Assert.That(Invoke(session, "TryAcknowledgeAdventurePresentation", "first-visit-" + verdant.Id), Is.True, session.LastError);
            session = Open();
            Assert.That(session.TryEnterWorld(verdant), Is.True, session.LastError);
            Assert.That(Invoke(session, "HasPendingRealmArrival", verdant), Is.False);

            File.WriteAllText(_path, "{\"version\":22,\"currentMapId\":\"verdant-reach\"}");
            var returningSession = Open();
            Assert.That(returningSession.TryEnterWorld(verdant), Is.True, returningSession.LastError);
            Assert.That(Invoke(returningSession, "HasPendingRealmArrival", verdant), Is.False,
                "An already visited world in an existing save has no pending first arrival.");
        }

        [Test]
        public void EveryChapterRequiresAnAuthoritativeBossVictoryBeforeItsForwardPassage()
        {
            var session = Open();
            Assert.That(_worlds.Where(session.IsWorldUnlocked), Is.EqualTo(new[] { _worlds[0] }));
            Assert.That(session.TryEnterWorld(_worlds[0]), Is.True, session.LastError);
            var lead = ScriptableObject.CreateInstance<MonsterDefinition>();
            lead.Id = "campaign-fixture-lead";
            lead.DisplayName = "Campaign Lead";
            lead.MaxHp = 25000;
            lead.Attack = 5000;
            lead.Defence = 100;
            lead.SkillProgression = new[] { "grass-leaf-dart" };
            try
            {
                for (int index = 0; index < _worlds.Length - 1; index++)
                {
                    var current = _worlds[index];
                    var next = _worlds[index + 1];
                    var passage = current.Nodes.Single(node => node.Trigger == NodeTrigger.Portal && node.TargetWorldId == next.Id);
                    var boss = current.Nodes.Single(node => node.Id == current.GuardianChallengeNodeId);
                    Assert.That(session.IsWorldCompleted(current), Is.False, current.Id);
                    Assert.That(session.IsWorldUnlocked(next), Is.False, next.Id);
                    Assert.That(session.TryEnterWorld(next), Is.False, next.Id);
                    Assert.That(Invoke(session, "TryUsePortal", current, passage, next, true), Is.False, current.Id);
                    Assert.That(session.CompleteNode(current, boss), Is.False, current.Id);

                    Win(current, boss);
                    session = Open();
                    Assert.That(session.Progress.HasGameplayEncounterVictory(current.Id, boss.Id), Is.True, current.Id);
                    var objectives = RealmAdventureCatalog.Load().WorldStories.SingleOrDefault(story => story.WorldId == current.Id)
                        ?.GameplayObjectives.Where(objective => objective.Kind == GameplayObjectiveKind.Main).ToArray();
                    if (objectives?.Length > 0)
                    {
                        Assert.That(session.IsWorldCompleted(current), Is.False, current.Id + " also requires its gameplay objectives.");
                        Assert.That(Invoke(session, "TryUsePortal", current, passage, next, true), Is.False);
                        foreach (var objective in objectives)
                        foreach (var requirement in objective.Requirements.All.Concat(objective.Requirements.Any.Take(1)))
                        {
                            if (requirement.Kind == ScenarioConditionKind.DefeatedEncounter || requirement.Kind == ScenarioConditionKind.ResolvedEncounter)
                                Win(current, current.Nodes.Single(node => node.Id == requirement.Key));
                            else if (requirement.Kind == ScenarioConditionKind.DiscoveredLocation)
                                Reach(session, current, current.Nodes.Single(node => node.Id == requirement.Key));
                            else if (requirement.Kind == ScenarioConditionKind.DistinctWildEncountersAtLeast)
                            {
                                var wilds = current.Nodes.Where(node => node.Trigger == NodeTrigger.Wild && !node.RequiresCapture &&
                                    (node.StandaloneGameplay || node.StandaloneWildEncounter) && session.HasNodeEvent(current, node))
                                    .Take(requirement.Amount).ToArray();
                                Assert.That(wilds, Has.Length.EqualTo(requirement.Amount), current.Id);
                                foreach (var wild in wilds) Win(current, wild);
                            }
                            else Assert.Fail("The campaign simulation must exercise the authored requirement in " + current.Id + ": " + requirement.Kind);
                        }
                        session = Open();
                        Assert.That(objectives.All(objective => session.Progress.HasGameplayObjective(current.Id, objective.Id)), Is.True, current.Id);
                    }
                    Assert.That(session.IsWorldCompleted(current), Is.True, current.Id);
                    Assert.That(session.IsWorldUnlocked(next), Is.True, next.Id);
                    Assert.That(Invoke(session, "TryUsePortal", current, passage, next, true), Is.True,
                        current.Id + ": " + session.LastError);
                    Assert.That(session.Progress.CurrentMapId, Is.EqualTo(next.Id));
                }
            }
            finally { Object.DestroyImmediate(lead); }
            session = Open();
            Assert.That(session.CampaignCompleted, Is.True);
            Assert.That(session.IsWorldUnlocked(_worlds[24]), Is.True);
            Assert.That(session.IsWorldCompleted(_worlds[24]), Is.False);

            void Win(MapDefinition map, MapNodeDefinition node)
            {
                Reach(session, map, node);
                Assert.That(session.VisitNode(map, node.Id, 1), Is.EqualTo(NodeVisitResult.Battle), session.LastError);
                Assert.That(session.ResolveEncounter(true, false), Is.False, map.Id);
                var battle = session.CreateBattle(lead.Id, new[] { lead }, 1);
                for (int turn = 0; turn < 10 && !battle.IsOver; turn++)
                    Assert.That(session.TryBattleAttack(battle), Is.True, map.Id + ": " + session.LastError);
                Assert.That(battle.IsOver && battle.Victory, Is.True, map.Id);
            }
        }

        [Test]
        public void LegacySaveKeepsVisitedWorldsAndOriginalCrossingsByStableId()
        {
            const string oldSave = "{\"version\":17,\"currentMapId\":\"twinfold-confluence\",\"coins\":127," +
                "\"completedNodes\":[\"verdant-reach/guardian\"],\"currentNodes\":[" +
                "{\"mapId\":\"tideglass-coast\",\"nodeId\":\"sigil-passage\"}," +
                "{\"mapId\":\"twinfold-confluence\",\"nodeId\":\"arrival\"}]}";
            File.WriteAllText(_path, oldSave);
            var session = Open();
            Assert.That(session.LastError, Is.Empty);
            Assert.That(session.Progress.CurrentMapId, Is.EqualTo(_worlds[21].Id));
            Assert.That(session.IsWorldUnlocked(_worlds[21]), Is.True);
            Assert.That(session.IsWorldCompleted(_worlds[0]), Is.True);
            Assert.That(session.IsWorldUnlocked(_worlds[2]), Is.True);
            Assert.That(session.IsWorldCompleted(_worlds[2]), Is.False, "A saved passage position is evidence of access.");
            Assert.That(session.Progress.CompletedNodes, Is.EqualTo(new[] { "verdant-reach/guardian" }));
            Assert.That(session.IsWorldUnlocked(_worlds[20]), Is.False);
            Assert.That(session.IsWorldUnlocked(_worlds[22]), Is.False);
            Assert.That(session.IsWorldUnlocked(_worlds[24]), Is.False);
            Assert.That(session.Progress.Endless, Is.Null);
            Assert.That(File.ReadAllText(_path), Is.EqualTo(oldSave));
            Assert.That(session.Save(), Is.True, session.LastError);
            session = Open();
            Assert.That(session.IsWorldUnlocked(_worlds[21]), Is.True);
            Assert.That(session.Progress.GetCurrentNodeId(_worlds[2].Id), Is.EqualTo("sigil-passage"));
            Assert.That(session.Progress.Coins, Is.EqualTo(127));
            Assert.That(session.LoadedSaveVersion, Is.EqualTo(WorldSession.CurrentSaveVersion));
        }

        [Test]
        public void LegacyConcordVictoryAndEarlyScenarioGrantsCannotUnlockTheEndlessWorld()
        {
            string guardians = string.Join(",", PostgameRules.WorldIds.Select(id => "\"" + id + "/guardian\""));
            File.WriteAllText(_path, "{\"version\":17,\"completedNodes\":[" + guardians +
                "],\"scenarios\":{\"unlockedWorlds\":[\"eclipse-eternum\",\"aevareth-origin-realm\"]," +
                "\"completedWorlds\":[\"eclipse-eternum\"]}}");
            var session = Open();
            Assert.That(PostgameRules.LegacyAdventureComplete(session.Progress), Is.True);
            Assert.That(session.IsWorldUnlocked(_worlds[24]), Is.False);
            var scenarioCatalog = Object.Instantiate(RealmAdventureCatalog.Load());
            try
            {
                scenarioCatalog.ScenariosEnabled = true;
                typeof(WorldSession).GetField("_adventureCatalog", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(session, scenarioCatalog);
                Assert.That(session.IsWorldUnlocked(_worlds[23]), Is.False);
                Assert.That(session.IsWorldCompleted(_worlds[23]), Is.False);
                Assert.That(session.CampaignCompleted, Is.False);
                Assert.That(session.IsWorldUnlocked(_worlds[24]), Is.False);
            }
            finally { Object.DestroyImmediate(scenarioCatalog); }
        }

        [Test]
        public void HistoricalBossWinKeepsItsEvidenceWhenTheOldPassageWasNeverUsed()
        {
            const string world = "twinfold-confluence";
            const string boss = "guardian";
            const string saved = "{\"version\":22,\"currentMapId\":\"" + world +
                "\",\"coins\":73,\"completedNodes\":[\"" + world + "/" + boss +
                "\"],\"storyFlags\":[\"atlas-unlock-earned-" + world + "-" + boss + "\"]}";
            File.WriteAllText(_path, saved);
            var session = Open();
            Assert.That(session.Progress.HasGameplayEncounterVictory(world, boss), Is.True);
            Assert.That(session.Progress.CompletedNodes, Is.EqualTo(new[] { world + "/" + boss }));
            Assert.That(session.Progress.Coins, Is.EqualTo(73));
            Assert.That(File.ReadAllText(_path), Is.EqualTo(saved));
            Assert.That(session.Save(), Is.True, session.LastError);
            Assert.That(Open().Progress.HasGameplayEncounterVictory(world, boss), Is.True);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void AuthenticatedCompletionKeepsAccessAfterAnObjectiveRevision(bool bossVictory)
        {
            var map = _worlds[0];
            Assert.That(RealmAdventureCatalog.Load().WorldStories.Single(story => story.WorldId == map.Id)
                .GameplayObjectives.Any(objective => objective.Id == "verdant-hunt" && objective.Kind == GameplayObjectiveKind.Main), Is.True);
            string proof = bossVictory ? "[\"gameplay-proof/victory/verdant-reach/guardian\"]" : "[]";
            File.WriteAllText(_path, "{\"version\":24,\"currentMapId\":\"verdant-reach\",\"crystals\":20," +
                "\"completedNodes\":[\"verdant-reach/guardian\"],\"commerceClaims\":[\"world-complete:verdant-reach\"]," +
                "\"scenarios\":{\"achievements\":" + proof + "}}");
            var session = Open();
            Assert.That(session.LastError, Is.Empty);
            Assert.That(session.Progress.HasGameplayObjective(map.Id, "verdant-hunt"), Is.False);
            Assert.That(session.IsWorldCompleted(map), Is.EqualTo(bossVictory));
            Assert.That(session.IsWorldUnlocked(_worlds[1]), Is.EqualTo(bossVictory));
            Assert.That(session.Save(), Is.True, session.LastError);
            Assert.That(Open().Progress.Crystals, Is.EqualTo(20));
        }

        [Test]
        public void EndlessCheckpointRoundTripsAndBestDepthSurvivesAnotherRun()
        {
            var origin = UseUnpublishedOrigin();
            var session = Open();
            Assert.That(Invoke(session, "TrySaveEndlessCheckpoint", origin, 179, 15, "fire/bridge"), Is.False);
            string priorFinishes = string.Join(",", _worlds.Take(24).Select(map =>
                "\"" + map.Id + "/" + map.CampaignCompletionNodeId + "\""));
            File.WriteAllText(_path, "{\"version\":22,\"completedNodes\":[" + priorFinishes + "]}");
            session = Open();
            Assert.That(session.TryEnterWorld(origin), Is.True, session.LastError);
            Assert.That(Invoke(session, "TrySaveEndlessCheckpoint", origin, 179, 15, "fire/bridge"), Is.True, session.LastError);
            session = Open();
            Assert.That(session.Progress.Endless, Is.Not.Null, session.LastError);
            Assert.That(session.Progress.Endless.RunSeed, Is.EqualTo(179));
            Assert.That(session.Progress.Endless.Depth, Is.EqualTo(15));
            Assert.That(session.Progress.Endless.CheckpointId, Is.EqualTo("fire/bridge"));
            Assert.That(Invoke(session, "TrySaveEndlessCheckpoint", origin, 195, 3, "ice/landing"), Is.True, session.LastError);
            session = Open();
            Assert.That(session.Progress.Endless.RunSeed, Is.EqualTo(195));
            Assert.That(session.Progress.Endless.Depth, Is.EqualTo(3));
            Assert.That(session.Progress.Endless.BestDepth, Is.EqualTo(15));
            Assert.That(session.CampaignCompleted, Is.True);
            Assert.That(session.IsWorldCompleted(origin), Is.False);
            Assert.That(session.Progress.CompletedNodes, Has.Count.EqualTo(24));
            Assert.That(session.Progress.HasGameplayEncounterVictory(_worlds[23].Id, _worlds[23].GuardianChallengeNodeId), Is.False);
            Assert.That(Invoke(session, "TrySaveEndlessCheckpoint", origin, 0, 100, "bad"), Is.False);
            Assert.That(Open().Progress.Endless.BestDepth, Is.EqualTo(15));
        }

        [Test]
        public void InvalidEndlessSaveIsPreservedForRecovery()
        {
            string document = "{\"version\":" + WorldSession.CurrentSaveVersion +
                ",\"endless\":{\"runSeed\":17,\"depth\":8,\"bestDepth\":5,\"checkpointId\":\"bad\"}}";
            File.WriteAllText(_path, document);
            var session = Open();
            Assert.That(session.LastError, Is.Not.Empty);
            Assert.That(session.Save(), Is.False);
            Assert.That(File.ReadAllText(_path), Is.EqualTo(document));
        }

        [TestCase(22)]
        [TestCase(23)]
        public void ReachingTheAuthoredConvergenceMilestonePreservesTheCheckpointWithoutUnlockingTheNextWorld(int index)
        {
            WriteFinishes(index);
            var session = Open();
            var map = _worlds[index];
            Assert.That(session.TryEnterWorld(map), Is.True, session.LastError);
            var ownerObject = new GameObject("Convergence owner");
            ownerObject.SetActive(false);
            try
            {
                var owner = ownerObject.AddComponent<WorldMapScreen>();
                const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
                typeof(WorldMapScreen).GetField("_session", fields).SetValue(owner, session);
                typeof(WorldMapScreen).GetField("_currentMap", fields).SetValue(owner, map);
                Assert.That(owner.TryEnterPlatformerLocation("arrival"), Is.True);
                Assert.That(session.IsWorldCompleted(map), Is.False, "Entering the world is not chapter completion.");
                Assert.That(session.HasNodeEvent(map, CompletionNode(map)), Is.False, "The exploration reset stays quiet.");
                Assert.That(owner.TryEnterPlatformerLocation(map.CampaignCompletionNodeId, null, out bool interaction), Is.True);
                Assert.That(interaction, Is.False);
                Assert.That(session.IsWorldCompleted(map), Is.False);
                Assert.That(Open().IsWorldUnlocked(_worlds[index + 1]), Is.False);
                Assert.That(Open().Progress.GetCurrentNodeId(map.Id), Is.EqualTo(map.CampaignCompletionNodeId));
                Assert.That(owner.TryEnterPlatformerLocation(map.CampaignCompletionNodeId), Is.True, "A restored milestone is safe to revisit.");
            }
            finally { Object.DestroyImmediate(ownerObject); }
        }

        [Test]
        public void EndlessGateCommitsDepthAndLandingTogetherAndPreservesThemWhenSavingFails()
        {
            var origin = UseUnpublishedOrigin();
            WriteFinishes(24);
            var session = Open();
            var gate = origin.Nodes.Single(node => node.Id == "convergence-gate");
            Assert.That(session.TryEnterWorld(origin), Is.True, session.LastError);
            Assert.That(session.TryUsePortal(origin, gate, origin), Is.False, "Only the authored platformer gate loops within a world.");
            Assert.That(Invoke(session, "TryUsePortal", origin, gate, origin, true), Is.True, session.LastError);
            session = Open();
            Assert.That(session.Progress.Endless.Depth, Is.EqualTo(1));
            Assert.That(session.Progress.Endless.RunSeed, Is.EqualTo(SkillLearning.Seed(735, origin.Id)));
            Assert.That(session.Progress.Endless.CheckpointId, Is.EqualTo("arrival"));
            Assert.That(session.Progress.GetCurrentNodeId(origin.Id), Is.EqualTo("arrival"));
            Assert.That(session.IsWorldCompleted(origin), Is.False);
            var ownerObject = new GameObject("Endless gate owner");
            ownerObject.SetActive(false);
            try
            {
                var owner = ownerObject.AddComponent<WorldMapScreen>();
                const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
                typeof(WorldMapScreen).GetField("_session", fields).SetValue(owner, session);
                typeof(WorldMapScreen).GetField("_currentMap", fields).SetValue(owner, origin);
                typeof(WorldMapScreen).GetField("_maps", fields).SetValue(owner, _worlds);
                var serialized = new SerializedObject(owner);
                var courses = serialized.FindProperty("_courseScenes");
                courses.arraySize = 1;
                var course = courses.GetArrayElementAtIndex(0);
                course.FindPropertyRelative("Map").objectReferenceValue = origin;
                Aevareth.Editor.PlatformerWorldSceneAuthoring.SetCourseTemplate(course, AssetDatabase.LoadAssetAtPath<GameObject>(
                    "Assets/_Aevareth_Monster_Realm/Prefabs/AevarethOriginRealmCourse.prefab").GetComponent<PlatformerAdventureView>());
                course.FindPropertyRelative("ScenePath").stringValue = "Assets/_Aevareth_Monster_Realm/Scenes/Platformer/Aevareth Origin Realm.unity";
                serialized.ApplyModifiedPropertiesWithoutUndo();
                var arguments = new object[] { origin.Id, gate.Id, null, null };
                Assert.That(typeof(WorldMapScreen).GetMethod("TryDescribePlatformerPassage", fields).Invoke(owner, arguments), Is.True);
                Assert.That(arguments[2], Is.EqualTo("Convergence 2"));
                Assert.That(arguments[3].ToString(), Is.EqualTo("Ready"));
            }
            finally { Object.DestroyImmediate(ownerObject); }
            string saved = File.ReadAllText(_path);
            var before = session.Progress;
            File.Delete(_path);
            Directory.CreateDirectory(_path);
            Assert.That(Invoke(session, "TryUsePortal", origin, gate, origin, true), Is.False);
            Assert.That(session.Progress, Is.SameAs(before));
            Assert.That(session.Progress.Endless.Depth, Is.EqualTo(1));
            Directory.Delete(_path);
            File.WriteAllText(_path, saved);
            Assert.That(Invoke(session, "TryUsePortal", origin, gate, origin, true), Is.True, session.LastError);
            session = Open();
            Assert.That(session.Progress.Endless.Depth, Is.EqualTo(2));
            Assert.That(session.Progress.Endless.BestDepth, Is.EqualTo(2));
            Assert.That(session.Progress.Endless.RunSeed, Is.EqualTo(before.Endless.RunSeed));
            Assert.That(session.TryEnterWorld(origin), Is.True, session.LastError);
            Assert.That(Open().Progress.Endless.Depth, Is.EqualTo(2), "Home or Atlas continuation does not advance a run.");
        }

        [Test]
        public void EndlessGateRejectsAnUnfinishedCampaignAndDepthOverflowWithoutChangingTheSave()
        {
            var origin = UseUnpublishedOrigin();
            var gate = origin.Nodes.Single(node => node.Id == "convergence-gate");
            File.WriteAllText(_path, "{\"version\":" + WorldSession.CurrentSaveVersion + ",\"currentMapId\":\"" + origin.Id + "\"}");
            var session = Open();
            string saved = File.ReadAllText(_path);
            Assert.That(Invoke(session, "TryUsePortal", origin, gate, origin, true), Is.False);
            Assert.That(session.Progress.Endless, Is.Null);
            Assert.That(File.ReadAllText(_path), Is.EqualTo(saved));
            WriteFinishes(24);
            session = Open();
            Assert.That(session.TryEnterWorld(origin), Is.True, session.LastError);
            Assert.That(Invoke(session, "TrySaveEndlessCheckpoint", origin, 91, int.MaxValue - 1, "arrival"), Is.True);
            Assert.That(Invoke(session, "TryUsePortal", origin, gate, origin, true), Is.True, session.LastError);
            Assert.That(session.Progress.Endless.Depth, Is.EqualTo(int.MaxValue));
            saved = File.ReadAllText(_path);
            Assert.That(Invoke(session, "TryUsePortal", origin, gate, origin, true), Is.False);
            Assert.That(session.Progress.Endless.BestDepth, Is.EqualTo(int.MaxValue));
            Assert.That(File.ReadAllText(_path), Is.EqualTo(saved));
        }

        [Test]
        public void MarkedEndlessSlotsClaimOncePerDepthAndRestoreTheExactBossTeam()
        {
            var origin = UseUnpublishedOrigin();
            _fixtureLegacyPredecessor = Object.Instantiate(_worlds[23]);
            _fixtureLegacyPredecessor.Nodes = _fixtureLegacyPredecessor.Nodes
                .Where(node => node != null && !node.PostgameGameplay && !node.EndlessGameplay).ToArray();
            _fixtureCatalog.Worlds = new[] { _fixtureLegacyPredecessor, origin };
            var gate = origin.Nodes.Single(node => node.Id == "convergence-gate");
            var wild = Slot("fixture-wild", NodeTrigger.Wild);
            var trainer = Slot("fixture-trainer", NodeTrigger.Trainer);
            var boss = Slot("fixture-boss", NodeTrigger.Boss);
            var chest = Slot("fixture-chest", NodeTrigger.Treasure);
            var divine = Slot("fixture-divine", NodeTrigger.Wild);
            divine.RequiresCapture = true;
            chest.UseCustomTreasureRewards = true;
            origin.GuardianChallengeNodeId = boss.Id;
            origin.Nodes = origin.Nodes.Concat(new[] { wild, trainer, boss, chest, divine }).ToArray();
            origin.EncounterPool = _worlds.Take(24).SelectMany(map => map.EncounterPool)
                .Where(monster => monster != null && !monster.IsRetired && monster.Kind == MonsterKind.Wild)
                .Distinct().Take(12).ToArray();
            var lead = ScriptableObject.CreateInstance<MonsterDefinition>();
            lead.Id = "origin-fixture-lead";
            lead.MaxHp = 25000;
            lead.Attack = 5000;
            lead.Defence = 100;
            lead.SkillProgression = new[] { "grass-leaf-dart" };
            var firstDivine = Object.Instantiate(lead);
            var secondDivine = Object.Instantiate(lead);
            firstDivine.Id = "origin-divine-one";
            secondDivine.Id = "origin-divine-two";
            firstDivine.Kind = secondDivine.Kind = MonsterKind.Divine;
            divine.WildPool = new[] { firstDivine, secondDivine };
            origin.EncounterPool = origin.EncounterPool.Concat(divine.WildPool).ToArray();
            var roster = origin.EncounterPool.Append(lead).ToArray();
            try
            {
                WriteFinishes(24);
                var session = Open();
                Assert.That(session.TryEnterWorld(origin), Is.True, session.LastError);
                Assert.That(Invoke(session, "TryUsePortal", origin, gate, origin, true), Is.False);
                Assert.That(session.LastError, Does.Contain("boss"));
                Assert.That(session.GetQuestObjective(), Does.Contain("boss"));
                Reach(session, origin, chest);
                int beforeChest = session.Progress.Coins;
                Assert.That(session.CompleteNode(origin, chest), Is.True, session.LastError);
                session = Open();
                Assert.That(session.CompleteNode(origin, chest), Is.True, session.LastError);
                Assert.That(session.Progress.Coins, Is.EqualTo(beforeChest + chest.RewardCoins));
                Assert.That(session.HasNodeEvent(origin, chest), Is.False);
                Assert.That(session.Progress.HasCompleted(origin.Id, chest.Id), Is.False);

                Assert.That(session.TryGetWildEncounterPreview(origin, wild, out var species, out int level, out int form), Is.True);
                Assert.That(species.Kind, Is.EqualTo(MonsterKind.Wild));
                Assert.That(session.TryGetWildEncounterPreview(origin, divine, out var divineAtFirstDepth, out _, out _), Is.True);
                Assert.That(divine.WildPool, Does.Contain(divineAtFirstDepth));
                Reach(session, origin, wild);
                Assert.That(session.VisitNode(origin, wild.Id, 91), Is.EqualTo(NodeVisitResult.Battle));
                Assert.That((session.Encounter.Enemy, session.Encounter.Level, session.Encounter.Stage), Is.EqualTo((species, level, form)));
                session.CancelEncounter();
                session = Open();
                Assert.That(session.VisitNode(origin, wild.Id, 17), Is.EqualTo(NodeVisitResult.Battle));
                Assert.That((session.Encounter.Enemy, session.Encounter.Level, session.Encounter.Stage), Is.EqualTo((species, level, form)));
                Win(session.CreateBattle(lead.Id, roster, 17), session);
                Assert.That(session.HasNodeEvent(origin, wild), Is.False);

                Reach(session, origin, trainer);
                Assert.That(session.VisitNode(origin, trainer.Id, 4), Is.EqualTo(NodeVisitResult.Battle));
                Win(session.CreateBattle(lead.Id, roster, 4), session);
                Assert.That(session.HasNodeEvent(origin, trainer), Is.False);

                Reach(session, origin, boss);
                Assert.That(session.VisitNode(origin, boss.Id, 238), Is.EqualTo(NodeVisitResult.Battle));
                Assert.That(session.ResolveEncounter(true, false), Is.False);
                var battle = session.CreateBattle(lead.Id, roster, 238);
                Assert.That(battle.EnemyTeamCount, Is.EqualTo(2));
                var original = Team(battle);
                session = Open();
                boss.WildPool = new[] { battle.GetEnemyTeamMember(0).Definition };
                Assert.That(session.TryResumeItemBattle(_worlds, roster, lead.Id), Is.True, session.LastError);
                var resumed = session.CreateBattle(lead.Id, roster, 18);
                Assert.That(Team(resumed), Is.EqualTo(original));
                boss.WildPool = Array.Empty<MonsterDefinition>();
                Win(resumed, session);

                session = Open();
                Assert.That(session.HasNodeEvent(origin, boss), Is.False);
                Assert.That(session.GetQuestObjective(), Does.Contain("gate"));
                Assert.That(Invoke(session, "TryUsePortal", origin, gate, origin, true), Is.True, session.LastError);
                session = Open();
                Assert.That(session.Progress.Endless.Depth, Is.EqualTo(1));
                Assert.That(session.TryGetWildEncounterPreview(origin, divine, out var divineAtSecondDepth, out _, out _), Is.True);
                Assert.That(divineAtSecondDepth, Is.Not.SameAs(divineAtFirstDepth));
                typeof(WorldProgress).GetMethod("Capture", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(session.Progress, new object[] { divineAtSecondDepth.Id });
                Assert.That(session.HasNodeEvent(origin, divine), Is.False);
                Assert.That(session.IsWorldCompleted(origin), Is.False);
                Assert.That(session.HasNodeEvent(origin, wild) && session.HasNodeEvent(origin, trainer) &&
                    session.HasNodeEvent(origin, chest) && session.HasNodeEvent(origin, boss), Is.True);
                Assert.That(Invoke(session, "TryUsePortal", origin, gate, origin, true), Is.False);
                Reach(session, origin, chest);
                beforeChest = session.Progress.Coins;
                Assert.That(session.CompleteNode(origin, chest), Is.True, session.LastError);
                Assert.That(session.Progress.Coins, Is.EqualTo(beforeChest + chest.RewardCoins));
            }
            finally
            {
                Object.DestroyImmediate(secondDivine);
                Object.DestroyImmediate(firstDivine);
                Object.DestroyImmediate(lead);
            }

            static MapNodeDefinition Slot(string id, NodeTrigger trigger) => new MapNodeDefinition
            {
                Id = id, Trigger = trigger, StandaloneGameplay = true, EndlessGameplay = true, Level = 48, RewardCoins = 17
            };

            static (string Id, int Level, int Stage)[] Team(BattleState battle) =>
                Enumerable.Range(0, battle.EnemyTeamCount).Select(battle.GetEnemyTeamMember)
                    .Select(member => (member.Definition.Id, member.Level, member.Stage)).ToArray();

            static void Win(BattleState battle, WorldSession session)
            {
                for (int turn = 0; turn < 16 && !battle.IsOver; turn++)
                    Assert.That(session.TryBattleAttack(battle), Is.True, session.LastError);
                Assert.That(battle.Victory, Is.True, session.LastError);
            }
        }

        [Test]
        public void AcceptedRegionalWildBattleKeepsItsGenerationAndRewardAfterRetuning()
        {
            var origin = UseUnpublishedOrigin();
            var map = Object.Instantiate(_worlds[0]);
            var first = Object.Instantiate(_worlds[0].EncounterPool[0]);
            var replacement = Object.Instantiate(_worlds[0].EncounterPool[1]);
            var lead = Object.Instantiate(first);
            try
            {
                lead.Id = "fixture-resume-lead";
                lead.MaxHp = 25000;
                lead.Attack = 5000;
                first.EncounterLevelRule = EncounterLevelPolicy.Fixed;
                first.EncounterLevelOverride = 75;
                var wild = new MapNodeDefinition { Id = "retuned-habitat", Trigger = NodeTrigger.Wild, StandaloneGameplay = true,
                    PostgameGameplay = true, PostgameRegeneration = PostgameRegenerationPolicy.WorldRevisit, RewardCoins = 25 };
                map.Nodes = map.Nodes.Append(wild).ToArray();
                map.EncounterPool = map.PostgameRoster = new[] { first };
                _worlds[0] = map;
                _fixtureCatalog.Worlds = _worlds;
                origin.GuardianChallengeNodeId = "fixture-postgame-boss";
                origin.Nodes = origin.Nodes.Append(new MapNodeDefinition { Id = origin.GuardianChallengeNodeId, Trigger = NodeTrigger.Boss,
                    StandaloneGameplay = true, EndlessGameplay = true }).ToArray();
                var roster = new[] { first, replacement, lead };

                WriteFinishes(24);
                var session = Open();
                Assert.That(session.TryEnterWorld(origin), Is.True, session.LastError);
                Assert.That(session.IsPostgameAdventureActive, Is.True);
                Assert.That(session.TryEnterWorld(map), Is.True, session.LastError);
                Reach(session, map, wild);
                Assert.That(session.VisitNode(map, wild.Id, 9), Is.EqualTo(NodeVisitResult.Battle));
                var battle = session.CreateBattle(lead.Id, roster, 9);
                int stage = battle.EnemyStage;
                string accepted = File.ReadAllText(_path);

                first.EncounterLevelOverride = 100;
                map.PostgameRoster = new[] { replacement };
                wild.EndlessSpawnChancePercent = 0;
                string wrongOccurrence = Regex.Replace(accepted, "(\"endlessOccurrenceId\"\\s*:\\s*\"[0-9]+:)[0-9]+\"", "${1}999\"");
                Assert.That(wrongOccurrence, Is.Not.EqualTo(accepted));
                File.WriteAllText(_path, wrongOccurrence);
                session = Open();
                Assert.That(session.TryResumeItemBattle(_worlds, roster, lead.Id), Is.False);
                Assert.That(File.ReadAllText(_path), Is.EqualTo(wrongOccurrence));
                File.WriteAllText(_path, accepted);

                session = Open();
                Assert.That(session.TryGetWildEncounterPreview(map, wild, out var preview, out int previewLevel, out int previewStage), Is.True);
                Assert.That((preview, previewLevel, previewStage), Is.EqualTo((first, 75, stage)));
                Assert.That(session.TryResumeItemBattle(_worlds, roster, lead.Id), Is.True, session.LastError);
                var resumed = session.CreateBattle(lead.Id, roster, 39);
                Assert.That((resumed.EnemyMonster, resumed.EnemyLevel, resumed.EnemyStage), Is.EqualTo((first, 75, stage)));
                Assert.That(File.ReadAllText(_path), Is.EqualTo(accepted));
                int before = session.Progress.Coins;
                for (int turn = 0; turn < 16 && !resumed.IsOver; turn++)
                    Assert.That(session.TryBattleAttack(resumed), Is.True, session.LastError);
                Assert.That(resumed.Victory, Is.True, session.LastError);
                Assert.That(session.Progress.Coins, Is.EqualTo(before + wild.RewardCoins));

                wild.EndlessSpawnChancePercent = 100;
                session = Open();
                Assert.That(session.HasPendingBattle, Is.False);
                Assert.That(session.HasNodeEvent(map, wild), Is.False, "The accepted generation was consumed once.");
                Assert.That(session.Progress.Coins, Is.EqualTo(before + wild.RewardCoins));
            }
            finally
            {
                Object.DestroyImmediate(lead);
                Object.DestroyImmediate(replacement);
                Object.DestroyImmediate(first);
                Object.DestroyImmediate(map);
            }
        }

        private MapDefinition UseUnpublishedOrigin()
        {
            _fixtureCatalog = Object.Instantiate(RealmAdventureCatalog.Load());
            _worlds = (MapDefinition[])_fixtureCatalog.Worlds.Clone();
            _fixtureOrigin = Object.Instantiate(_worlds[24]);
            _fixtureOrigin.Nodes = _fixtureOrigin.Nodes.Where(node => !node.EndlessGameplay).ToArray();
            _fixtureOrigin.EndlessRoute = System.Array.Empty<string>();
            _fixtureOrigin.GuardianChallengeNodeId = null;
            _worlds[24] = _fixtureOrigin;
            _fixtureCatalog.Worlds = _worlds;
            return _fixtureOrigin;
        }

        private void WriteFinishes(int count)
        {
            string finishes = string.Join(",", _worlds.Take(count).Select(map =>
                "\"" + map.Id + "/" + map.CampaignCompletionNodeId + "\""));
            File.WriteAllText(_path, "{\"version\":22,\"skillSeed\":735,\"completedNodes\":[" + finishes + "]}");
        }

        private WorldSession Open()
        {
            var session = new WorldSession(_path) { ExplorationContent = false };
            if (_fixtureCatalog != null)
                typeof(WorldSession).GetField("_adventureCatalog", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(session, _fixtureCatalog);
            return session;
        }

        private static MapNodeDefinition CompletionNode(MapDefinition map) => map.Nodes.Single(node => node.Id == map.CampaignCompletionNodeId);

        private static bool Invoke(WorldSession session, string method, params object[] args) =>
            (bool)typeof(WorldSession).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(session, args);

        private static void Reach(WorldSession session, MapDefinition map, MapNodeDefinition node)
        {
            Assert.That(session.TryBeginPlatformerTravel(map, node.Id), Is.True, session.LastError);
            Assert.That(session.ArriveAtNode(), Is.True, session.LastError);
        }
    }
}

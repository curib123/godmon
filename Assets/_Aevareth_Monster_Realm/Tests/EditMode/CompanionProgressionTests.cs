using System;
using System.Collections.Generic;
using System.IO;
using Aevareth.Adventure;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Aevareth.Tests.EditMode
{
    public sealed class CompanionProgressionTests
    {
        private readonly List<ScriptableObject> _assets = new List<ScriptableObject>();
        private string _directory;
        private string _savePath;

        [SetUp]
        public void SetUp()
        {
            _directory = Path.Combine(Path.GetTempPath(), "aevareth-progression-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_directory);
            _savePath = Path.Combine(_directory, "world-progress.json");
        }

        [TearDown]
        public void TearDown()
        {
            foreach (ScriptableObject asset in _assets)
                Object.DestroyImmediate(asset);
            _assets.Clear();
            if (Directory.Exists(_savePath)) Directory.Delete(_savePath);
            foreach (string path in Directory.GetFiles(_directory)) File.Delete(path);
            Directory.Delete(_directory);
        }

        [Test]
        public void NewSpeciesAndMissingIdsStartAtLevelOneWithoutSaving()
        {
            var session = new WorldSession(_savePath);

            Assert.That(session.Progress.GetMonsterExperience("leafkit"), Is.Zero);
            Assert.That(session.Progress.GetMonsterExperience(null), Is.Zero);
            Assert.That(session.Progress.GetMonsterLevel("leafkit"), Is.EqualTo(1));
            Assert.That(session.Progress.GetMonsterLevel(string.Empty), Is.EqualTo(1));
            Assert.That(session.Progress.MonsterExperience, Is.Empty);
            Assert.That(File.Exists(_savePath), Is.False);
        }

        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        public void LegacyLoadDoesNotRewriteAndUpgradePreservesExistingProgress(int version)
        {
            string document = "{\"version\":" + version + ",\"currentMapId\":\"meadow\"," +
                "\"completedNodes\":[\"meadow/guide\"],\"storyFlags\":[\"guide-met\"]," +
                "\"capturedMonsterIds\":[\"future-species\"],\"coins\":47," +
                "\"currentNodes\":[{\"mapId\":\"meadow\",\"nodeId\":\"guide\"}]," +
                "\"activeMonsterId\":\"future-species\"}";
            File.WriteAllText(_savePath, document);
            var session = new WorldSession(_savePath);

            Assert.That(session.LastError, Is.Empty);
            Assert.That(session.Progress.GetMonsterExperience("future-species"), Is.Zero);
            Assert.That(session.Progress.GetMonsterLevel("future-species"), Is.EqualTo(1));
            Assert.That(File.ReadAllText(_savePath), Is.EqualTo(document));
            Assert.That(session.Save(), Is.True);

            Assert.That(JsonUtility.FromJson<SaveHeader>(File.ReadAllText(_savePath)).version, Is.EqualTo(WorldSession.CurrentSaveVersion));
            var loaded = new WorldSession(_savePath);
            Assert.That(loaded.Progress.CurrentMapId, Is.EqualTo("meadow"));
            Assert.That(loaded.Progress.HasCompleted("meadow", "guide"), Is.True);
            Assert.That(loaded.Progress.HasStoryFlag("guide-met"), Is.True);
            Assert.That(loaded.Progress.CapturedMonsterIds, Does.Contain("future-species"));
            Assert.That(loaded.Progress.Coins, Is.EqualTo(version >= 2 ? 47 : 0));
            Assert.That(loaded.Progress.GetCurrentNodeId("meadow"), Is.EqualTo(version >= 2 ? "guide" : ""));
            Assert.That(loaded.Progress.ActiveMonsterId, Is.EqualTo(version >= 3 ? "future-species" : ""));
        }

        [TestCase("{\"version\":4}")]
        [TestCase("{\"version\":4,\"monsterExperience\":null}")]
        public void SchemaFourWithoutExperienceUsesLevelOneWithoutRewriting(string document)
        {
            File.WriteAllText(_savePath, document);
            var session = new WorldSession(_savePath);

            Assert.That(session.LastError, Is.Empty);
            Assert.That(session.Progress.GetMonsterLevel("leafkit"), Is.EqualTo(1));
            Assert.That(File.ReadAllText(_savePath), Is.EqualTo(document));
        }

        [Test]
        public void UnknownExperienceRecordsSurviveCopiesAndRoundTripWithoutGrantingOwnership()
        {
            WriteSave("{\"monsterId\":\"future-species\",\"experience\":321}");
            string document = File.ReadAllText(_savePath);
            var session = new WorldSession(_savePath);
            MonsterDefinition starter = Monster("leafkit");

            Assert.That(session.Progress.GetMonsterExperience("future-species"), Is.EqualTo(251));
            Assert.That(session.GetOwnedMonsters(starter.Id, new[] { starter, Monster("future-species") }),
                Is.EqualTo(new[] { starter }));
            Assert.That(File.ReadAllText(_savePath), Is.EqualTo(document));
            Assert.That(session.TrySetActiveMonster(starter.Id, starter.Id, new[] { starter }), Is.True);

            var loaded = new WorldSession(_savePath);
            Assert.That(loaded.Progress.GetMonsterExperience("future-species"), Is.EqualTo(251));
            Assert.That(loaded.Progress.ActiveMonsterId, Is.EqualTo(starter.Id));
            Assert.That(loaded.Progress.MonsterExperience.Count, Is.EqualTo(1));
        }

        [TestCase("null")]
        [TestCase("{}")]
        [TestCase("{\"monsterId\":null,\"experience\":0}")]
        [TestCase("{\"monsterId\":\"\",\"experience\":0}")]
        [TestCase("{\"monsterId\":\"   \",\"experience\":0}")]
        [TestCase("{\"monsterId\":\"leaf\\nkit\",\"experience\":0}")]
        [TestCase("{\"monsterId\":\"leafkit\",\"experience\":-1}")]
        [TestCase("{\"monsterId\":\"leafkit\",\"experience\":0},{\"monsterId\":\"leafkit\",\"experience\":1}")]
        public void InvalidExperienceRecordsBlockWritesAndPreserveTheOriginalDocument(string records)
        {
            WriteSave(records);
            AssertProtectedDocument();
        }

        [TestCase(15, 100981)]
        [TestCase(WorldSession.CurrentSaveVersion, 82657)]
        public void ExperienceAboveTheLevelOneHundredCapProtectsTheOriginalDocument(int version, int experience)
        {
            File.WriteAllText(_savePath, "{\"version\":" + version +
                ",\"monsterExperience\":[{\"monsterId\":\"leafkit\",\"experience\":" + experience + "}]}");
            AssertProtectedDocument();
        }

        [Test]
        public void ExperienceAboveTheFormerLevelTwentyCeilingRemainsValidAcrossUpgrade()
        {
            int experience = MonsterGrowth.ExperienceForLevel(20) + 1;
            WriteSave("{\"monsterId\":\"leafkit\",\"experience\":4182}");
            string document = File.ReadAllText(_savePath);
            var session = new WorldSession(_savePath);
            Assert.That(session.LastError, Is.Empty);
            Assert.That(session.Progress.GetMonsterExperience("leafkit"), Is.EqualTo(experience));
            Assert.That(File.ReadAllText(_savePath), Is.EqualTo(document));
            Assert.That(session.Save(), Is.True);
            Assert.That(new WorldSession(_savePath).Progress.GetMonsterExperience("leafkit"), Is.EqualTo(experience));
        }

        [Test]
        public void VersionFifteenPreservesLevelsFractionalProgressAndPendingEvolutionThroughOneUpgrade()
        {
            const string document = "{\"version\":15,\"capturedMonsterIds\":[\"aquafin\"]," +
                "\"monsterExperience\":[{\"monsterId\":\"leafkit\",\"experience\":1190},{\"monsterId\":\"aquafin\",\"experience\":100980}]," +
                "\"statAllocations\":[{\"monsterId\":\"leafkit\",\"offence\":2}]," +
                "\"pendingProgression\":[{\"monsterId\":\"leafkit\",\"beforeExperience\":1030,\"afterExperience\":1190," +
                "\"evolutionStages\":[2],\"skillUnlocks\":[],\"growthPresented\":true}]}";
            File.WriteAllText(_savePath, document);
            var session = new WorldSession(_savePath);
            MonsterDefinition monster = AssetDatabase.LoadAssetAtPath<MonsterDefinition>(
                "Assets/_Aevareth_Monster_Realm/Data/Adventure/Monsters/leafkit.asset");

            Assert.That(session.LastError, Is.Empty);
            Assert.That(session.LoadedSaveVersion, Is.EqualTo(15));
            Assert.That(session.Progress.GetMonsterLevel("leafkit"), Is.EqualTo(10));
            Assert.That(session.Progress.GetMonsterExperience("leafkit"), Is.EqualTo(899));
            Assert.That(session.Progress.GetMonsterExperience("aquafin"), Is.EqualTo(MonsterGrowth.MaxExperience));
            Assert.That(session.Progress.GetAllocation("leafkit").Offence, Is.EqualTo(2));
            Assert.That(session.Progress.GetMonsterStage(monster), Is.EqualTo(2), "Migration retains the earned form.");
            var receipts = session.GetPendingProgression(new[] { monster });
            Assert.That(receipts, Has.Count.EqualTo(1), "Migration also retains the pending reveal.");
            var receipt = receipts[0];
            Assert.That(receipt.BeforeLevel, Is.EqualTo(9));
            Assert.That(receipt.BeforeExperience, Is.EqualTo(780));
            Assert.That(receipt.AfterExperience, Is.EqualTo(899));
            Assert.That(receipt.GrowthPresented, Is.True);
            Assert.That(receipt.InitialStage, Is.EqualTo(1));
            Assert.That(receipt.FinalStage, Is.EqualTo(2));
            Assert.That(receipt.Evolutions, Has.Count.EqualTo(1));
            Assert.That(receipt.Evolutions[0].Stage, Is.EqualTo(2));
            Assert.That(receipt.Evolutions[0].Level, Is.EqualTo(10));
            Assert.That(File.ReadAllText(_savePath), Is.EqualTo(document));

            Assert.That(session.Save(), Is.True, session.LastError);
            var reopened = new WorldSession(_savePath);
            Assert.That(reopened.LoadedSaveVersion, Is.EqualTo(WorldSession.CurrentSaveVersion));
            Assert.That(reopened.Progress.GetMonsterExperience("leafkit"), Is.EqualTo(899));
            var reopenedReceipts = reopened.GetPendingProgression(new[] { monster });
            Assert.That(reopenedReceipts, Has.Count.EqualTo(1));
            Assert.That(reopenedReceipts[0].BeforeExperience, Is.EqualTo(780));
            Assert.That(reopenedReceipts[0].Evolutions[0].Level, Is.EqualTo(10));
        }

        [TestCase("{ interrupted save")]
        [TestCase("{\"version\":2147483647,\"monsterExperience\":[{\"monsterId\":\"future\",\"experience\":0}]}")]
        [TestCase("{\"version\":4,\"activeMonsterId\":\"leaf\\nkit\"}")]
        public void CorruptFutureAndInvalidVersionFourSelectionCannotBeOverwritten(string document)
        {
            File.WriteAllText(_savePath, document);
            AssertProtectedDocument();
        }

        [Test]
        public void BindingRequiresAPendingEncounterAndAnOwnedHealthyCatalogCompanion()
        {
            MonsterDefinition starter = Monster("leafkit");
            MonsterDefinition enemy = Monster("aquafin");
            var session = new WorldSession(_savePath);
            var catalog = new[] { starter, enemy, Monster("invalid", 0) };
            Assert.That(session.TryBindEncounterCompanion(starter.Id, starter.Id, catalog), Is.False);
            Begin(session, Map(enemy));

            Assert.That(session.TryBindEncounterCompanion(null, starter.Id, catalog), Is.False);
            Assert.That(session.TryBindEncounterCompanion(enemy.Id, starter.Id, catalog), Is.False);
            Assert.That(session.TryBindEncounterCompanion("invalid", "invalid", catalog), Is.False);
            Assert.That(session.TryBindEncounterCompanion(starter.Id, starter.Id, null), Is.False);
            Assert.That(session.Encounter.CompanionId, Is.Empty);
            Assert.That(session.TryBindEncounterCompanion(starter.Id, starter.Id, catalog), Is.True);
            Assert.That(session.Encounter.CompanionId, Is.EqualTo(starter.Id));
            Assert.That(session.Progress.MonsterExperience, Is.Empty);
            Assert.That(File.Exists(_savePath), Is.False);
        }

        [Test]
        public void BindingIsIdempotentAndCannotSwitchTheParticipantOrRewriteTheSave()
        {
            MonsterDefinition starter = Monster("leafkit");
            MonsterDefinition captured = Monster("aquafin");
            WriteSave("", "aquafin", "aquafin");
            var session = new WorldSession(_savePath);
            var catalog = new[] { starter, captured };
            Assert.That(session.TryEquipMonster(starter.Id, starter.Id, catalog), Is.True, session.LastError);
            string document = File.ReadAllText(_savePath);
            Begin(session, Map(Monster("rillkit")));

            Assert.That(session.TryBindEncounterCompanion(starter.Id, starter.Id, catalog), Is.True, session.LastError);
            Assert.That(session.TryBindEncounterCompanion(starter.Id, starter.Id, catalog), Is.True);
            Assert.That(session.TryBindEncounterCompanion(captured.Id, starter.Id, catalog), Is.False);
            Assert.That(session.Encounter.CompanionId, Is.EqualTo(starter.Id));
            Assert.That(session.Progress.ActiveMonsterId, Is.EqualTo(captured.Id));
            Assert.That(File.ReadAllText(_savePath), Is.EqualTo(document));
            Assert.That(session.ResolveEncounter(true, false), Is.True);
            Assert.That(session.Progress.GetMonsterExperience(starter.Id), Is.Zero, "Binding does not substitute for a played battle.");
            Assert.That(session.LastBattleProgression, Is.Empty);
            Assert.That(session.Progress.GetMonsterExperience(captured.Id), Is.Zero);
        }

        [TestCase(NodeTrigger.Wild)]
        [TestCase(NodeTrigger.Trainer)]
        [TestCase(NodeTrigger.Boss)]
        public void EveryVictoryAwardsDifficultyAdjustedExperienceAndRepeatIncomeWithoutRepeatingFirstReward(NodeTrigger trigger)
        {
            // Repeat income is tuned in one balance asset (docs/economy-balance.md), so this test follows it instead of copying the numbers.
            var balance=GameBalance.Current;
            int repeatCoins=trigger==NodeTrigger.Wild?balance.RepeatWildCoins:trigger==NodeTrigger.Trainer?balance.RepeatTrainerCoins:balance.RepeatBossCoins;
            MonsterDefinition starter = Monster("leafkit");
            MapDefinition map = Map(Monster("aquafin"), 5, trigger);
            map.Nodes[0].DifficultyTier = 2;
            var session = new WorldSession(_savePath);
            int totalExperience = 0;
            for (int visit = 1; visit <= 2; visit++)
            {
                if (visit > 1 && trigger == NodeTrigger.Wild)
                {
                    Assert.That(session.TryBeginTravel(map, "rest"), Is.True);
                    Assert.That(session.ArriveAtNode(), Is.True);
                    Assert.That(session.TryBeginTravel(map, "battle"), Is.True);
                    Assert.That(session.ArriveAtNode(), Is.True);
                }
                Begin(session, map);
                var battle = CreateWinningBattle(session, starter);
                totalExperience += MonsterGrowth.RewardExperience(battle.EnemyLevel, trigger != NodeTrigger.Wild,
                    trigger == NodeTrigger.Boss, battle.PlayerLevel, battle.DifficultyTier);
                Assert.That(session.TryBattleAttack(battle), Is.True, session.LastError);
                Assert.That(battle.Victory, Is.True);
                Assert.That(session.ResolveBattle(battle), Is.True, session.LastError);
                Assert.That(session.Progress.GetMonsterExperience(starter.Id), Is.EqualTo(totalExperience));
                Assert.That(session.Progress.Coins, Is.EqualTo(11+(visit-1)*repeatCoins));
                Assert.That(session.Progress.HasCompleted(map.Id, "battle"), Is.True);
            }
            Assert.That(new WorldSession(_savePath).Progress.GetMonsterExperience(starter.Id), Is.EqualTo(totalExperience));
            Assert.That(session.ResolveEncounter(true, false), Is.False);
            Assert.That(session.Progress.GetMonsterExperience(starter.Id), Is.EqualTo(totalExperience));
        }

        [Test]
        public void DefeatCancellationAndLegacyUnboundVictoryDoNotAwardParticipantExperience()
        {
            MonsterDefinition starter = Monster("leafkit");
            MapDefinition map = Map(Monster("aquafin"));
            var session = new WorldSession(_savePath);
            Begin(session, map);
            Assert.That(session.TryBindEncounterCompanion(starter.Id, starter.Id, new[] { starter }), Is.True);
            Assert.That(session.ResolveEncounter(false, false), Is.True);
            Assert.That(session.LastBattleProgression, Is.Empty);
            Assert.That(session.Progress.GetMonsterExperience(starter.Id), Is.Zero);
            Assert.That(session.Progress.Coins, Is.Zero);
            Assert.That(session.Progress.HasCompleted(map.Id, "battle"), Is.False);

            Begin(session, map);
            Assert.That(session.TryBindEncounterCompanion(starter.Id, starter.Id, new[] { starter }), Is.True);
            session.CancelEncounter();
            Assert.That(session.ResolveEncounter(true, false), Is.False);
            Assert.That(session.LastBattleProgression, Is.Empty);
            Begin(session, map);
            Assert.That(session.ResolveEncounter(true, false), Is.True);
            Assert.That(session.Progress.MonsterExperience, Is.Empty);
            Assert.That(session.LastBattleProgression, Is.Empty, "An unbound legacy victory has no eligible participant.");
            Assert.That(session.Progress.Coins, Is.EqualTo(11));
        }

        [Test]
        public void FailedResolutionPreservesAllProgressAndBoundEncounterUntilExactlyOneSuccessfulRetry()
        {
            MonsterDefinition starter = Monster("leafkit");
            MonsterDefinition enemy = Monster("aquafin");
            MapDefinition map = Map(enemy);
            var session = new WorldSession(_savePath);
            Begin(session, map);
            Assert.That(session.TryBindEncounterCompanion(starter.Id, starter.Id, new[] { starter }), Is.True);
            EncounterContext encounter = session.Encounter;
            WorldProgress progress = session.Progress;
            Directory.CreateDirectory(_savePath);

            Assert.That(session.ResolveEncounter(true, true), Is.False);
            Assert.That(session.LastBattleProgression, Is.Empty, "Failed writes cannot publish an earned reward for animation.");
            Assert.That(session.Progress, Is.SameAs(progress));
            Assert.That(session.Encounter, Is.SameAs(encounter));
            Assert.That(session.Encounter.CompanionId, Is.EqualTo(starter.Id));
            Assert.That(session.Progress.GetMonsterExperience(starter.Id), Is.Zero);
            Assert.That(session.Progress.GetMonsterExperience(enemy.Id), Is.Zero);
            Assert.That(session.Progress.CapturedMonsterIds, Is.Empty);
            Assert.That(session.Progress.Coins, Is.Zero);
            Assert.That(session.Progress.HasCompleted(map.Id, "battle"), Is.False);
            Assert.That(session.LastError, Is.Not.Empty);

            Directory.Delete(_savePath);
            Assert.That(session.ResolveEncounter(true, true), Is.True);
            Assert.That(session.Encounter, Is.Null);
            Assert.That(session.LastBattleProgression, Is.Empty, "Capture initialization is not participant EXP.");
            Assert.That(session.Progress.GetMonsterExperience(starter.Id), Is.Zero);
            Assert.That(session.Progress.GetMonsterExperience(enemy.Id), Is.EqualTo(MonsterGrowth.ExperienceForLevel(5)));
            Assert.That(session.Progress.CapturedMonsterIds, Is.EqualTo(new[] { enemy.Id }));
            Assert.That(session.Progress.Coins, Is.EqualTo(11));
            Assert.That(session.Progress.HasCompleted(map.Id, "battle"), Is.True);
            Assert.That(session.ResolveEncounter(true, true), Is.False);
            Assert.That(session.LastBattleProgression, Is.Empty);
            Assert.That(new WorldSession(_savePath).Progress.GetMonsterExperience(starter.Id), Is.Zero);
            Assert.That(Directory.GetFiles(_directory, "*.tmp-*").Length, Is.Zero);
        }

        [TestCase(1, 1)]
        [TestCase(5, 5)]
        [TestCase(99, 99)]
        [TestCase(150, 100)]
        public void NewCaptureStartsAtTheEncounterLevelClampedToTheCap(int encounterLevel, int expectedLevel)
        {
            MonsterDefinition starter = Monster("leafkit");
            MonsterDefinition enemy = Monster("aquafin");
            var session = new WorldSession(_savePath);
            Begin(session, Map(enemy, encounterLevel));
            Assert.That(session.TryBindEncounterCompanion(starter.Id, starter.Id, new[] { starter }), Is.True);

            Assert.That(session.ResolveEncounter(true, true), Is.True);

            var loaded = new WorldSession(_savePath);
            Assert.That(loaded.Progress.GetMonsterLevel(enemy.Id), Is.EqualTo(expectedLevel));
            Assert.That(loaded.Progress.GetMonsterExperience(enemy.Id), Is.EqualTo(MonsterGrowth.ExperienceForLevel(expectedLevel)));
        }

        [TestCase(0)]
        [TestCase(15)]
        [TestCase(2000)]
        public void DuplicateCaptureNeverResetsOrBoostsItsExistingExperience(int experience)
        {
            MonsterDefinition starter = Monster("leafkit");
            MonsterDefinition enemy = Monster("aquafin");
            WriteSave("{\"monsterId\":\"aquafin\",\"experience\":" + experience + "}", enemy.Id, version: WorldSession.CurrentSaveVersion);
            var session = new WorldSession(_savePath);
            Begin(session, Map(enemy, 15));
            Assert.That(session.TryBindEncounterCompanion(starter.Id, starter.Id, new[] { starter }), Is.True);

            Assert.That(session.ResolveEncounter(true, true), Is.True);

            Assert.That(session.Progress.GetMonsterExperience(enemy.Id), Is.EqualTo(experience));
            Assert.That(session.Progress.CapturedMonsterIds, Is.EqualTo(new[] { enemy.Id }));
        }

        [Test]
        public void LegacyDuplicateCaptureWithNoExperienceRecordRemainsLevelOne()
        {
            WriteSave("", "aquafin");
            var session = new WorldSession(_savePath);
            Begin(session, Map(Monster("aquafin"), 15));

            Assert.That(session.ResolveEncounter(true, true), Is.True);

            Assert.That(session.Progress.GetMonsterExperience("aquafin"), Is.Zero);
            Assert.That(session.Progress.GetMonsterLevel("aquafin"), Is.EqualTo(1));
        }

        [Test]
        public void ResolvingACaptureOfTheParticipantStarterDoesNotInitializeItsExperience()
        {
            MonsterDefinition starter = Monster("leafkit");
            var session = new WorldSession(_savePath);
            Begin(session, Map(starter, 15));
            Assert.That(session.TryBindEncounterCompanion(starter.Id, starter.Id, new[] { starter }), Is.True);

            Assert.That(session.ResolveEncounter(true, true), Is.True);

            Assert.That(session.Progress.GetMonsterExperience(starter.Id), Is.Zero);
            Assert.That(session.Progress.CapturedMonsterIds, Does.Contain(starter.Id));
        }

        [Test]
        public void CapturingTheCurrentStarterWhileAnotherSpeciesParticipatesDoesNotBoostTheStarter()
        {
            MonsterDefinition starter = Monster("leafkit");
            MonsterDefinition participant = Monster("aquafin");
            WriteSave("", participant.Id, participant.Id);
            var session = new WorldSession(_savePath);
            Begin(session, Map(starter, 15));
            Assert.That(session.TryBindEncounterCompanion(participant.Id, starter.Id, new[] { starter, participant }), Is.True);

            Assert.That(session.ResolveEncounter(true, true), Is.True);

            Assert.That(session.Progress.GetMonsterExperience(starter.Id), Is.Zero);
            Assert.That(session.Progress.GetMonsterExperience(participant.Id), Is.Zero);
        }

        [TestCase(0)]
        [TestCase(15)]
        public void PreviouslyTrainedSpeciesRetainsExperienceWhenFirstCapturedAfterAStarterChange(int experience)
        {
            MonsterDefinition starter = Monster("flampio");
            MonsterDefinition formerStarter = Monster("leafkit");
            WriteSave("{\"monsterId\":\"leafkit\",\"experience\":" + experience + "}", version: WorldSession.CurrentSaveVersion);
            var session = new WorldSession(_savePath);
            Begin(session, Map(formerStarter, 15));
            Assert.That(session.TryBindEncounterCompanion(starter.Id, starter.Id, new[] { starter }), Is.True);

            Assert.That(session.ResolveEncounter(true, true), Is.True);

            Assert.That(session.Progress.GetMonsterExperience(formerStarter.Id), Is.EqualTo(experience));
            Assert.That(session.Progress.CapturedMonsterIds, Does.Contain(formerStarter.Id));
        }

        [Test]
        public void RepeatedVictoriesAtTheExperienceCapRemainSuccessfulAndDoNotOverflow()
        {
            MonsterDefinition starter = Monster("leafkit");
            WriteSave("{\"monsterId\":\"leafkit\",\"experience\":" + (MonsterGrowth.MaxExperience - 1) + "}",
                version: WorldSession.CurrentSaveVersion);
            var session = new WorldSession(_savePath);
            MapDefinition map = Map(Monster("aquafin"), int.MaxValue, NodeTrigger.Boss);
            for (int visit = 0; visit < 2; visit++)
            {
                Begin(session, map);
                var battle = CreateWinningBattle(session, starter);
                Assert.That(session.TryBattleAttack(battle), Is.True, session.LastError);
                Assert.That(battle.Victory, Is.True);
                Assert.That(session.Progress.GetMonsterExperience(starter.Id), Is.EqualTo(MonsterGrowth.MaxExperience));
                Assert.That(session.Progress.GetMonsterLevel(starter.Id), Is.EqualTo(MonsterGrowth.MaxLevel));
            }
            Assert.That(new WorldSession(_savePath).Progress.GetMonsterExperience(starter.Id), Is.EqualTo(MonsterGrowth.MaxExperience));
        }

        [TestCase("leafkit", 13, 7)]
        [TestCase("aquafin", 12, 8)]
        [TestCase("flampio", 15, 6)]
        public void ANewJourneyBeginsItsFirstBondAtTheConfiguredStarterLevelWithFullHealth(string id, int offence, int defence)
        {
            const int startingLevel = 5;
            Assert.That(GameBalance.Current.StarterLevel, Is.EqualTo(startingLevel));
            const string definitions = "Assets/_Aevareth_Monster_Realm/Data/Adventure/Monsters/";
            var starter = AssetDatabase.LoadAssetAtPath<MonsterDefinition>(definitions + id + ".asset");
            Assert.That(starter, Is.Not.Null, id);
            var session = new WorldSession(_savePath);
            Assert.That(session.EnsureStarterLevel(id, new[] { starter }, startingJourney: true), Is.True, session.LastError);

            Assert.That(session.Progress.GetMonsterLevel(id), Is.EqualTo(startingLevel));
            Assert.That(session.Progress.GetMonsterExperience(id), Is.EqualTo(MonsterGrowth.ExperienceForLevel(startingLevel)));
            var startingStats = session.Progress.GetMonsterStats(starter);
            var previousStats = MonsterStats.For(starter, 3);
            Assert.That(startingStats, Is.EqualTo(MonsterStats.For(starter, startingLevel)));
            Assert.That((startingStats.Offence, startingStats.Defence), Is.EqualTo((offence, defence)));
            Assert.That(startingStats.MaxHp, Is.GreaterThan(previousStats.MaxHp));
            Assert.That(startingStats.Offence, Is.GreaterThanOrEqualTo(previousStats.Offence));
            Assert.That(startingStats.Defence, Is.GreaterThan(previousStats.Defence));
            Assert.That(startingStats.CriticalChance, Is.GreaterThan(previousStats.CriticalChance));
            Assert.That(session.Progress.GetMonsterHp(starter), Is.EqualTo(startingStats.MaxHp));
            Assert.That(session.Progress.GetFreeStatPoints(starter), Is.EqualTo(MonsterGrowth.PointBudget(startingLevel)));
            var reloaded = new WorldSession(_savePath);
            Assert.That(reloaded.Progress.GetMonsterLevel(id), Is.EqualTo(startingLevel));
            Assert.That(reloaded.Progress.GetMonsterHp(starter), Is.EqualTo(reloaded.Progress.GetMonsterStats(starter).MaxHp));

            string saved = File.ReadAllText(_savePath);
            Assert.That(reloaded.EnsureStarterLevel(id, new[] { starter }, startingJourney: true), Is.True);
            Assert.That(File.ReadAllText(_savePath), Is.EqualTo(saved), "Repeating initialization must not rewrite the save.");
        }

        [TestCase(0, 3)]
        [TestCase(60, 3)]
        [TestCase(100, 3)]
        [TestCase(181, 4)]
        [TestCase(500, 7)]
        public void ReturningStartersKeepTheirExistingLevelFloor(int experience, int expected)
        {
            MonsterDefinition starter = Monster("leafkit");
            MonsterDefinition companion = Monster("aquafin");
            // Current-curve EXP; legacy conversion is covered by VersionFifteenPreservesLevels...
            WriteSave("{\"monsterId\":\"leafkit\",\"experience\":" + experience + "}", companion.Id,
                version: WorldSession.CurrentSaveVersion);
            var session = new WorldSession(_savePath);
            string saved = File.ReadAllText(_savePath);
            int legacyFloor = MonsterGrowth.ExperienceForLevel(3);
            Assert.That(session.EnsureStarterLevel(starter.Id, new[] { starter, companion }), Is.True, session.LastError);

            Assert.That(session.Progress.GetMonsterLevel(starter.Id), Is.EqualTo(expected));
            Assert.That(session.Progress.GetMonsterExperience(starter.Id),
                Is.EqualTo(Math.Max(experience, legacyFloor)));
            if (experience >= legacyFloor) Assert.That(File.ReadAllText(_savePath), Is.EqualTo(saved));
            Assert.That(session.Progress.GetMonsterLevel(companion.Id), Is.EqualTo(1), "Only the first bond receives the starting level.");
        }

        [Test]
        public void StarterLevelWaitsForAPendingEncounterAndKeepsAnInjuredStartersHealth()
        {
            MonsterDefinition starter = Monster("leafkit");
            WriteSave("");
            File.WriteAllText(_savePath, File.ReadAllText(_savePath).Replace("\"version\":4", "\"version\":7")
                .Replace("\"monsterExperience\":[]", "\"monsterExperience\":[],\"monsterHealth\":[{\"monsterId\":\"leafkit\",\"hp\":20}]"));
            var session = new WorldSession(_savePath);
            Assert.That(session.LastError, Is.Empty);
            Assert.That(session.Progress.GetMonsterHp(starter), Is.EqualTo(20));

            Begin(session, Map(Monster("aquafin")));
            string pending = File.Exists(_savePath) ? File.ReadAllText(_savePath) : string.Empty;
            Assert.That(session.EnsureStarterLevel(starter.Id, new[] { starter }), Is.True);
            Assert.That(session.Progress.GetMonsterLevel(starter.Id), Is.EqualTo(1), "An encounter in progress keeps its level.");
            Assert.That(File.Exists(_savePath) ? File.ReadAllText(_savePath) : string.Empty, Is.EqualTo(pending));

            var idle = new WorldSession(_savePath);
            Assert.That(idle.EnsureStarterLevel(starter.Id, new[] { starter }), Is.True, idle.LastError);
            Assert.That(idle.Progress.GetMonsterLevel(starter.Id), Is.EqualTo(3));
            Assert.That(idle.Progress.GetMonsterHp(starter), Is.EqualTo(20));
        }

        [Test]
        public void UnreadableSavesAreNotRewrittenByTheStarterLevel()
        {
            File.WriteAllText(_savePath, "{\"version\":4,\"monsterExperience\":[{\"monsterId\":\"leafkit\",\"experience\":-1}]}");
            string document = File.ReadAllText(_savePath);
            var session = new WorldSession(_savePath);
            Assert.That(session.EnsureStarterLevel("leafkit", new[] { Monster("leafkit") }), Is.False);
            Assert.That(File.ReadAllText(_savePath), Is.EqualTo(document));
        }

        private void AssertProtectedDocument()
        {
            string document = File.ReadAllText(_savePath);
            MonsterDefinition starter = Monster("leafkit");
            var session = new WorldSession(_savePath);
            Assert.That(session.LastError, Is.Not.Empty);
            Assert.That(session.Progress.MonsterExperience, Is.Empty);
            Assert.That(session.Save(), Is.False);
            Assert.That(session.TrySetActiveMonster(starter.Id, starter.Id, new[] { starter }), Is.False);
            Assert.That(File.ReadAllText(_savePath), Is.EqualTo(document));
        }

        private void WriteSave(string records, string capturedId = null, string activeId = "", int version = 4)
        {
            File.WriteAllText(_savePath, "{\"version\":" + version + ",\"capturedMonsterIds\":[" +
                (capturedId == null ? "" : "\"" + capturedId + "\"") + "],\"activeMonsterId\":\"" + activeId +
                "\",\"monsterExperience\":[" + records + "]}");
        }

        private static void Begin(WorldSession session, MapDefinition map)
        {
            Assert.That(session.VisitNode(map, "battle", 0), Is.EqualTo(NodeVisitResult.Battle));
        }

        private static BattleState CreateWinningBattle(WorldSession session, MonsterDefinition starter)
        {
            starter.Attack = 10000;
            var catalog = new[] { starter };
            Assert.That(session.TryBindEncounterCompanion(starter.Id, starter.Id, catalog), Is.True, session.LastError);
            return session.CreateBattle(starter.Id, catalog, 42);
        }

        private MapDefinition Map(MonsterDefinition enemy, int level = 5, NodeTrigger trigger = NodeTrigger.Wild)
        {
            var map = ScriptableObject.CreateInstance<MapDefinition>();
            _assets.Add(map);
            map.Id = "meadow";
            map.EncounterPool = new[] { enemy };
            map.Nodes = new[]
            {
                new MapNodeDefinition
                {
                    Id = "battle", Trigger = trigger, Level = level, TrainerMonster = enemy,
                    AllowReplay = true, RewardCoins = 11, NeighborNodeIds = new[] { "rest" }
                },
                new MapNodeDefinition { Id = "rest", NeighborNodeIds = new[] { "battle" } }
            };
            return map;
        }

        private MonsterDefinition Monster(string id, int hp = 60)
        {
            var monster = ScriptableObject.CreateInstance<MonsterDefinition>();
            _assets.Add(monster);
            monster.Id = id;
            monster.DisplayName = id;
            monster.MaxHp = hp;
            monster.SkillProgression = new[] { BattleSkills.ForElement(monster.Element)[0].Id };
            return monster;
        }

        [Serializable]
        private sealed class SaveHeader
        {
            public int version;
        }
    }
}

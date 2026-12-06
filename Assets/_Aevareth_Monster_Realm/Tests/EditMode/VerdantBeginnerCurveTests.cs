using System;
using System.IO;
using System.Linq;
using Aevareth.Adventure;
using Aevareth.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;

namespace Aevareth.Tests.EditMode
{
    /// <summary>Exercise the saved guide → first wild → Guardian route, including its battle-earned preparation budget.</summary>
    public sealed class VerdantBeginnerCurveTests
    {
        private const string Root = "Assets/_Aevareth_Monster_Realm/Data/Adventure/";
        private const int Seeds = 12;
        private const int OpeningVictoryLevel = 5;

        [TestCase("leafkit")] [TestCase("aquafin")] [TestCase("flampio")]
        public void CurrentGameplayRouteAwardsItsBattlePreparationBudgetForEveryStarter(string starterId)
        {
            var catalog = AssetDatabase.FindAssets("t:MonsterDefinition", new[] { Root + "Monsters" })
                .Select(guid => AssetDatabase.LoadAssetAtPath<MonsterDefinition>(AssetDatabase.GUIDToAssetPath(guid))).ToArray();
            var starter = catalog.Single(monster => monster.Id == starterId);
            var map = AssetDatabase.LoadAssetAtPath<MapDefinition>(Root + "Maps/verdant-reach.asset");
            var story = AssetDatabase.LoadAssetAtPath<RealmWorldStory>(Root + "WorldStories/verdant-reach.asset");
            Assert.That(story.GameplayObjectives.Count(objective => objective.Kind == GameplayObjectiveKind.Main), Is.EqualTo(2));
            var firstWild = map.Nodes.Single(node => node.Id == "gameplay-wild-006");
            Assert.That(firstWild.Level, Is.EqualTo(3), "The opening wild keeps its authored level.");
            var milestone = GameBalance.Current.FirstClearExperienceMilestones.Single(item => item.MapId == map.Id && item.NodeId == firstWild.Id);
            Assert.That(milestone.StartLevel, Is.EqualTo(firstWild.Level));
            Assert.That(milestone.TargetLevel, Is.EqualTo(OpeningVictoryLevel));
            int startingExperience = MonsterGrowth.ExperienceForLevel(milestone.StartLevel);
            string directory = Path.Combine(Path.GetTempPath(), "aevareth-opening-route-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                for (int seed = 1; seed <= Seeds; seed++)
                {
                    string path = Path.Combine(directory, seed + ".json");
                    File.WriteAllText(path, "{\"version\":" + WorldSession.CurrentSaveVersion + ",\"activeMonsterId\":\"" + starterId + "\"," +
                        "\"capturedMonsterIds\":[\"" + starterId + "\"],\"equippedMonsterIds\":[\"" + starterId + "\"]," +
                        "\"monsterExperience\":[{\"monsterId\":\"" + starterId + "\",\"experience\":" + startingExperience + "}]," +
                        "\"equippedSkills\":[{\"monsterId\":\"" + starterId + "\",\"skillIds\":[\"" + starter.SkillProgression[0] + "\",\"\",\"\",\"\"]}]}");
                    var session = new WorldSession(path) { ExplorationContent = false };
                    session.SelectMap(map);
                    Assert.That(NextObjective(session, map), Is.EqualTo("gameplay-guide-001"));
                    Arrive(session, map, "gameplay-guide-001");
                    Assert.That(session.Progress.GetMonsterExperience(starterId), Is.EqualTo(startingExperience), "Discovering the guide grants no EXP.");
                    Assert.That(NextObjective(session, map), Is.EqualTo(firstWild.Id));
                    Arrive(session, map, firstWild.Id);
                    Assert.That(session.VisitNode(map, firstWild.Id, seed), Is.EqualTo(NodeVisitResult.Battle), session.LastError);
                    var battle = session.CreateBattle(starterId, catalog, seed);
                    if (seed == 1)
                    {
                        Assert.That(session.TryBattleRetreat(battle), Is.True, session.LastError);
                        Assert.That(session.Progress.GetMonsterExperience(starterId), Is.EqualTo(startingExperience));
                        session = new WorldSession(path) { ExplorationContent = false };
                        session.SelectMap(map);
                        Assert.That(session.VisitNode(map, firstWild.Id, seed), Is.EqualTo(NodeVisitResult.Battle), session.LastError);
                        battle = session.CreateBattle(starterId, catalog, seed);
                    }
                    FinishOpening(session, battle);
                    Assert.That(battle.Victory, Is.True, starterId + " seed " + seed);
                    Assert.That(battle.PlayerHp, Is.Positive);
                    int experience = session.Progress.GetMonsterExperience(starterId);
                    Assert.That(session.Progress.GetMonsterLevel(starterId), Is.EqualTo(milestone.TargetLevel));
                    Assert.That(session.Progress.GetFreeStatPoints(starter), Is.Positive, "The battle unlocks free training before the Guardian.");
                    Assert.That(NextObjective(session, map), Is.EqualTo(map.GuardianChallengeNodeId));
                    Assert.That(session.ResolveBattle(battle), Is.True, session.LastError);
                    Assert.That(session.Progress.GetMonsterExperience(starterId), Is.EqualTo(experience), "Retrying a committed win cannot duplicate EXP.");
                    var reopened = new WorldSession(path) { ExplorationContent = false };
                    reopened.SelectMap(map);
                    Assert.That(reopened.Progress.GetMonsterExperience(starterId), Is.EqualTo(experience));
                    Assert.That(NextObjective(reopened, map), Is.EqualTo(map.GuardianChallengeNodeId));
                }
            }
            finally { Directory.Delete(directory, true); }
        }

        [Test]
        public void PreparedGuardianRouteOnlyUsesResourcesBeforeItsAutomaticTrigger()
        {
            const string path = "Assets/_Aevareth_Monster_Realm/Scenes/Platformer/Verdant Reach.unity";
            var scene = SceneManager.GetSceneByPath(path);
            bool opened = !scene.IsValid() || !scene.isLoaded;
            if (opened) scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            try
            {
                var points = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<PlatformerStoryPoint>(true)).ToArray();
                var guardian = points.Single(point => point.Matches("verdant-reach", "guardian"));
                foreach (string id in new[] { "gameplay-wild-001", "gameplay-wild-002", "gameplay-wild-003", "gameplay-chest-001" })
                {
                    var point = points.Single(candidate => candidate.Matches("verdant-reach", id));
                    Assert.That(point.GuidePosition.x, Is.LessThan(guardian.GuidePosition.x),
                        id + " must lie before the automatic Guardian trigger on the saved course; post-boss resources cannot fund preparation.");
                }
            }
            finally { if (opened) EditorSceneManager.CloseScene(scene, true); }
        }

        [TestCase("leafkit")] [TestCase("aquafin")] [TestCase("flampio")]
        public void PreparedSoloStarterCanBeatTheSavedGuardianWithEquippedSkills(string starterId)
        {
            ValidationSession.RequireSafeStorage();
            const string firstWildId = "gameplay-wild-006", chest = "gameplay-chest-001";
            var map = AssetDatabase.LoadAssetAtPath<MapDefinition>(Root + "Maps/verdant-reach.asset");
            var firstWild = map.Nodes.Single(node => node.Id == firstWildId);
            var guardian = map.Nodes.Single(node => node.Id == map.GuardianChallengeNodeId);
            Assert.That(guardian.TryGetTrainerTeam(out var team, out string error), Is.True, error);
            Assert.That(team.Length, Is.EqualTo(1));
            var opponent = team[0];
            var starter = AssetDatabase.LoadAssetAtPath<MonsterDefinition>(Root + "Monsters/" + starterId + ".asset");
            var catalog = new[] { starter, opponent.Monster, firstWild.FixedMonster }.Distinct().ToArray();
            var commerce = CommerceCatalog.Load();
            var heal = commerce.FindItem(ItemIds.GreaterVitalDraught);
            var useItem = (Func<BattleState, ItemDefinition, bool>)typeof(BattleState).GetMethod("TryUseItem",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance, null,
                new[] { typeof(ItemDefinition) }, null).CreateDelegate(typeof(Func<BattleState, ItemDefinition, bool>));

            string saveDirectory = Aevareth.Core.JourneySavePaths.IsTestSession
                ? Aevareth.Core.JourneySavePaths.DirectoryPath : Path.GetTempPath();
            string directory = Path.Combine(saveDirectory, "aevareth-visible-guardian-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                var start = new DateTime(2026, 12, 2, 0, 0, 0, DateTimeKind.Utc);
                string earnedSave = null;
                var openingWins = new System.Collections.Generic.List<int>();
                int firstOpeningWin = 0;
                string initial = "{\"version\":" + WorldSession.CurrentSaveVersion + ",\"skillSeed\":1,\"activeMonsterId\":\"" +
                    starterId + "\",\"capturedMonsterIds\":[\"" + starterId + "\"],\"equippedMonsterIds\":[\"" + starterId + "\"]}";
                for (int seed = 1; seed <= Seeds; seed++)
                {
                    string path = Path.Combine(directory, "opening-" + seed + ".json");
                    File.WriteAllText(path, initial);
                    var session = new WorldSession(path, () => start) { ExplorationContent = false };
                    session.SelectMap(map);
                    Assert.That(session.EnsureStarterLevel(starterId, catalog, startingJourney: true), Is.True, session.LastError);
                    Assert.That(NextObjective(session, map), Is.EqualTo("gameplay-guide-001"));
                    Arrive(session, map, "gameplay-guide-001");
                    Assert.That(NextObjective(session, map), Is.EqualTo(firstWildId));
                    Arrive(session, map, firstWildId);
                    Assert.That(session.VisitNode(map, firstWildId, seed), Is.EqualTo(NodeVisitResult.Battle), session.LastError);
                    var battle = session.CreateBattle(starterId, catalog, seed);
                    Assert.That(battle.PlayerLevel, Is.EqualTo(GameBalance.Current.StarterLevel));
                    while (!battle.IsOver && battle.TurnNumber < 40)
                    {
                        int slot = VisibleDamageSlot(battle);
                        if (slot < 0) break;
                        Assert.That(session.TryUseBattleSkill(battle, slot), Is.True, session.LastError);
                    }
                    if (!battle.Victory) continue;
                    Assert.That(battle.TurnNumber, Is.GreaterThan(1));
                    Assert.That(session.Progress.GetMonsterLevel(starterId), Is.EqualTo(OpeningVictoryLevel));
                    Assert.That(NextObjective(session, map), Is.EqualTo(guardian.Id));
                    Assert.That(session.GetOwnedMonsters(starterId, catalog).Select(monster => monster.Id), Is.EqualTo(new[] { starterId }));
                    openingWins.Add(battle.TurnNumber);
                    if (earnedSave != null) continue;
                    firstOpeningWin = seed;
                    earnedSave = File.ReadAllText(path);
                }
                TestContext.WriteLine($"VISIBLE_OPENING,{starterId},{openingWins.Count}/{Seeds},first-win-seed={firstOpeningWin},median={MedianTurns(openingWins):F1}");
                Assert.That(openingWins.Count, Is.AtLeast(10), "The opening Wild must be consistently reachable with the starter card.");

                foreach (var build in new[] { (Name: "balanced", Offence: 35, Defence: 25, Critical: 10),
                    (Name: "offence", Offence: 65, Defence: 15, Critical: 10) })
                {
                    var now = start;
                    string path = Path.Combine(directory, build.Name + ".json");
                    File.WriteAllText(path, earnedSave);
                    var session = new WorldSession(path, () => now) { ExplorationContent = false };
                    session.SelectMap(map);
                    foreach (var move in session.Progress.GetEquippedSkills(starter).Where(move => move != null))
                        Assert.That(session.TryRevealSkillUnlock(starterId, move.Id), Is.True, session.LastError);
                    int points = session.Progress.GetFreeStatPoints(starter);
                    Assert.That(points, Is.Positive);
                    int offence = points * build.Offence / 100, defence = points * build.Defence / 100, critical = points * build.Critical / 100;
                    var training = Enumerable.Repeat(MonsterStat.Offence, offence).Concat(Enumerable.Repeat(MonsterStat.Defence, defence))
                        .Concat(Enumerable.Repeat(MonsterStat.Critical, critical)).Concat(Enumerable.Repeat(MonsterStat.Hp, points - offence - defence - critical));
                    foreach (var stat in training)
                        Assert.That(session.TryAllocateStat(starterId, stat, starterId, catalog), Is.True, session.LastError);
                    Assert.That(session.Progress.GetFreeStatPoints(starter), Is.Zero);
                    if (session.Progress.NeedsRecovery(starter))
                    {
                        Assert.That(session.TrySetMonsterSleeping(starter, true), Is.True, session.LastError);
                        now = now.AddHours(1);
                        Assert.That(session.TryUpdateRecovery(starterId, catalog), Is.True, session.LastError);
                    }
                    Assert.That(session.Progress.NeedsRecovery(starter), Is.False);
                    Arrive(session, map, chest);
                    Assert.That(session.VisitNode(map, chest, 1), Is.EqualTo(NodeVisitResult.Empty), session.LastError);
                    int coins = session.Progress.Coins, items = session.Progress.GetItemCount(heal.Id);
                    Assert.That(session.TryPurchaseItem(commerce, heal.Id, 1, "visible-guardian-heal"), Is.True, session.LastError);
                    Assert.That(session.Progress.Coins, Is.EqualTo(coins - heal.Price));
                    Assert.That(session.Progress.GetItemCount(heal.Id), Is.EqualTo(items + 1));
                    var prepared = session.Progress;
                    var equipped = prepared.GetEquippedSkills(starter);
                    var uses = equipped.Where(move => move != null).ToDictionary(move => move.Id, move => prepared.GetSkillUses(starterId, move));
                    var playerStats = prepared.GetMonsterStats(starter);
                    TestContext.WriteLine($"VISIBLE_BUILD,{starterId},{build.Name},{playerStats.MaxHp}/{playerStats.Offence}/{playerStats.Defence}," +
                        string.Join("/", equipped.Where(move => move != null).Select(move => move.Id)));

                    var stats = GameBalance.Current.EnemyStats(map, guardian, opponent.Monster, opponent.Level);
                    foreach (bool useSupport in new[] { false, true })
                    {
                        const int seedCount = 64, turnLimit = 80;
                        var winTurns = new System.Collections.Generic.List<int>();
                        int stalls = 0, cardExhaustion = 0, heals = 0, supportCasts = 0, firstWin = 0;
                        for (int seed = 1; seed <= seedCount; seed++)
                        {
                            var battle = new BattleState(starter, opponent.Monster, true, seed, prepared.GetMonsterLevel(starterId),
                                opponent.Level, prepared.GetMonsterHp(starter), playerStats, equipped, uses, enemyStats: stats,
                                strategy: guardian.Strategy, difficultyTier: guardian.DifficultyTier, inventoryCaptureOnly: true,
                                playerStage: prepared.GetMonsterStage(starter), enemyStage: opponent.Stage);
                            bool hasHeal = true;
                            while (!battle.IsOver && battle.TurnNumber < turnLimit)
                            {
                                int slot = VisibleDamageSlot(battle);
                                int damage = slot < 0 ? 0 : battle.PreviewSkillDamage(slot);
                                bool canFinish = damage >= battle.EnemyHp + battle.EnemyShield;
                                if (hasHeal && !canFinish && 2 * battle.PlayerHp <= battle.PlayerMaxHp && useItem(battle, heal))
                                {
                                    hasHeal = false;
                                    heals++;
                                    continue;
                                }
                                int support = canFinish || !useSupport ? -1 : VisibleSupportSlot(battle, damage);
                                if (support >= 0) { slot = support; supportCasts++; }
                                if (slot < 0) { cardExhaustion++; break; }
                                Assert.That(battle.TryUseSkill(slot), Is.True, battle.LastMessage);
                            }
                            if (!battle.IsOver && battle.TurnNumber >= turnLimit) stalls++;
                            if (!battle.Victory) continue;
                            winTurns.Add(battle.TurnNumber);
                            if (firstWin == 0) firstWin = seed;
                        }
                        string median = MedianTurns(winTurns).ToString("F1", System.Globalization.CultureInfo.InvariantCulture);
                        TestContext.WriteLine(
                            $"VISIBLE_GUARDIAN,{starterId},saved,{stats.MaxHp}/{stats.Offence}/{stats.Defence}," +
                            $"{build.Name},{(useSupport ? "support" : "damage")},{winTurns.Count}/{seedCount},median={median}," +
                            $"draughts={heals},support-casts={supportCasts},no-damage-card={cardExhaustion},turn-caps={stalls},first-win-seed={firstWin}");
                        Assert.That(stalls, Is.Zero, starterId + "/" + build.Name);
                        if (useSupport)
                        {
                            Assert.That(winTurns.Count, Is.GreaterThan(seedCount / 2),
                                "Both trained allocations must work with available support and the earned draught.");
                            Assert.That(MedianTurns(winTurns), Is.GreaterThan(MedianTurns(openingWins)),
                                "The Guardian should take longer than the tutorial fight even after training.");
                        }
                    }
                }
            }
            finally
            {
                foreach (string file in Directory.GetFiles(directory)) File.Delete(file);
                Directory.Delete(directory);
            }
        }

        private static int VisibleDamageSlot(BattleState battle)
        {
            int slot = -1, damage = 0;
            for (int index = 0; index < battle.Skills.Count; index++)
            {
                if (!battle.CanUseSkill(index)) continue;
                int preview = battle.PreviewSkillDamage(index);
                if (preview > damage) { slot = index; damage = preview; }
            }
            return slot;
        }

        private static int VisibleSupportSlot(BattleState battle, int damage)
        {
            for (int slot = 0; slot < battle.Skills.Count; slot++)
            {
                if (!battle.CanUseSkill(slot)) continue;
                var move = battle.Skills[slot];
                if (move.Kind == SkillKind.Buff && (move.Effects?.SelfHealPercent ?? 0) > 0 &&
                    5 * battle.PlayerHp <= 3 * battle.PlayerMaxHp) return slot;
                if (damage <= 0 || battle.EnemyHp + battle.EnemyShield < 4 * damage) continue;
                if (move.Kind == SkillKind.Buff && move.Status == StatusKind.Empower &&
                    battle.GetStatusHits(false, StatusKind.Empower) == 0 && battle.GetStatusTurns(false, StatusKind.Empower) == 0) return slot;
                if (move.Kind == SkillKind.Debuff && move.Status == StatusKind.Weaken &&
                    5 * battle.PreviewSkillDamage(slot) >= 4 * damage &&
                    battle.GetStatusHits(true, StatusKind.Weaken) == 0 && battle.GetStatusTurns(true, StatusKind.Weaken) == 0) return slot;
            }
            return -1;
        }

        private static double MedianTurns(System.Collections.Generic.List<int> turns)
        {
            if (turns.Count == 0) return 0;
            turns.Sort();
            return (turns[(turns.Count - 1) / 2] + turns[turns.Count / 2]) / 2d;
        }


        private static string NextObjective(WorldSession session, MapDefinition map) =>
            session.GetGameplayObjectives(map).First(objective => !objective.Optional && !objective.Completed && objective.Available).LocationId;

        private static void Arrive(WorldSession session, MapDefinition map, string nodeId)
        {
            Assert.That(session.TryBeginPlatformerTravel(map, nodeId), Is.True, session.LastError);
            Assert.That(session.ArriveAtNode(), Is.True, session.LastError);
        }

        private static void FinishOpening(WorldSession session, BattleState battle)
        {
            while (!battle.IsOver && battle.TurnNumber < 40)
            {
                int choice = -1, damage = Math.Max(1, battle.PlayerAttack - battle.EnemyDefence / 2);
                for (int index = 0; index < battle.Skills.Count; index++)
                    if (battle.CanUseSkill(index) && battle.PreviewSkillDamage(index) > damage)
                    { choice = index; damage = battle.PreviewSkillDamage(index); }
                Assert.That(choice < 0 ? session.TryBattleAttack(battle) : session.TryUseBattleSkill(battle, choice), Is.True, session.LastError);
            }
        }
    }
}

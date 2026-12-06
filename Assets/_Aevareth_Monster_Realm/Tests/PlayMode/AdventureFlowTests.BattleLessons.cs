using System.Collections;
using System.Collections.Generic;
using System.IO;
using Aevareth.Adventure;
using Aevareth.Core;
using Aevareth.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Aevareth.Tests.PlayMode
{
    /// <summary>
    /// The first-battle, first-capture and item lessons, driven with real pointer input in the saved Battle scene.
    /// Battles are prepared through the authoritative session APIs exactly like the Prism capture journey.
    /// </summary>
    public sealed partial class AdventureFlowTests
    {
        // A cold batch Editor can spend about three minutes on its first World Map load.
        private const int LessonTimeoutMilliseconds = 480000;
        private static string FirstLessonWild => GameBalance.Current.OpeningEnemyNodeId;
        private const string CaptureLessonWild = "gameplay-wild-002";

        private static JourneyProfile LessonProfile(string starter, HomeTutorialStatus battle, HomeTutorialStatus capture, bool items) =>
            new JourneyProfile("wanderer", starter, "Aelia", 21, JourneyOnboardingStage.Complete, JourneyProfile.TutorialPageCount,
                HomeTutorialStatus.Completed, 0, battle, 0, capture, 0, items, 0);

        private static string LessonWorld(string nodeId, string experience, string extra) =>
            "{\"version\":" + WorldSession.CurrentSaveVersion + ",\"currentMapId\":\"verdant-reach\",\"currentNodes\":[{\"mapId\":\"verdant-reach\",\"nodeId\":\"" + nodeId + "\"}]" +
            (experience != null ? ",\"monsterExperience\":[" + experience + "]" : string.Empty) + extra + "}";

        private static IEnumerator ReadDialogue(StoryDialogueView dialogue, List<string> transcript)
        {
            float deadline = Time.realtimeSinceStartup + 40f;
            while (dialogue.IsOpen && Time.realtimeSinceStartup < deadline)
            {
                string text = dialogue.CurrentText;
                if (transcript.Count == 0 || transcript[transcript.Count - 1] != text) transcript.Add(text);
                yield return new WaitForSecondsRealtime(.15f);
                if (dialogue.IsOpen) dialogue.Advance();
            }
            Assert.That(dialogue.IsOpen, Is.False, "The lesson dialogue closes after its last page.");
        }

        [UnityTest, Timeout(LessonTimeoutMilliseconds)]
        public IEnumerator FirstBattleLessonTeachesSkillsMatchupsStatsAndRewardsThroughARealVictory()
        {
            new JourneyProfileStore(ProfilePath).Save(LessonProfile("leafkit", HomeTutorialStatus.Pending, HomeTutorialStatus.Pending, false));
            File.WriteAllText(WorldPath, LessonWorld(FirstLessonWild,
                "{\"monsterId\":\"leafkit\",\"experience\":" + MonsterGrowth.ExperienceForLevel(GameBalance.Current.StarterLevel) + "}", string.Empty));
            yield return LoadScene(MapPath);
            var root = AppRoot.Instance; var world = root.World; var map = CurrentMapScreen().CurrentMap;
            var node = PilotNode(map, FirstLessonWild, NodeTrigger.Wild);
            const int seed = 1;
            Assert.That(root.SavedProfile.ShouldOfferLesson(TutorialLesson.Battle), Is.True);
            Assert.That(world.VisitNode(map, node.Id, seed), Is.EqualTo(NodeVisitResult.Battle), world.LastError);
            var prepared = world.CreateBattle(root.Profile.StarterId, Resources.FindObjectsOfTypeAll<MonsterDefinition>(), seed);
            int coins = world.Progress.Coins;
            Assert.That(world.Progress.HasCompleted(map.Id, node.Id), Is.False);
            yield return LoadScene(BattlePath);
            var screen = CurrentBattleScreen(); var state = screen.State;
            Assert.That(state, Is.SameAs(prepared));
            var lesson = SceneComponent<BattleTutorialController>();
            var dialogue = SceneComponent<StoryDialogueView>();
            var arrow = SceneComponent<TutorialArrowPresenter>();
            AssertArrowIsPassive(arrow);
            var transcript = new List<string>();

            yield return WaitFor(() => dialogue.IsOpen && lesson.CurrentLesson == BattleTutorialController.Lesson.Battle,
                "The first-battle lesson introduces the fighters.", 40f);
            StringAssert.Contains(state.PlayerMonster.DisplayName, dialogue.CurrentText);
            yield return ReadDialogue(dialogue, transcript);
            yield return WaitFor(() => root.SavedProfile.BattleTutorialStep == BattleTutorialController.BattleSkills, "The introduction is saved.");
            yield return WaitFor(() => dialogue.IsOpen, "The skills lesson follows.");
            yield return ReadDialogue(dialogue, transcript);

            int slot = BattleTutorialController.RecommendedAttack(state);
            Assert.That(slot, Is.GreaterThanOrEqualTo(0), "A real damaging skill is recommended.");
            var card = screen.SkillPanel.MoveButton(slot);
            yield return WaitFor(() => arrow.IsShowing && arrow.Target == (RectTransform)card.transform, "The arrow points at the recommended skill card.");
            Assert.That(state.TurnNumber, Is.Zero, "Guidance never takes a turn by itself.");
            yield return Click(card);
            yield return WaitFor(() => state.TurnNumber > 0, "The player's own tap performs the attack.", 30f);
            Assert.That(state.LastPlayerSkill, Is.SameAs(state.Skills[slot]));

            float deadline = Time.realtimeSinceStartup + 240f;
            while (!state.IsOver && Time.realtimeSinceStartup < deadline)
            {
                if (dialogue.IsOpen) { yield return ReadDialogue(dialogue, transcript); continue; }
                if (arrow.IsShowing && arrow.Target != null && screen.AwaitingPlayerChoice)
                {
                    var target = arrow.Target.GetComponent<Button>();
                    Assert.That(target, Is.Not.Null, "The arrow highlights a real control.");
                    int before = state.TurnNumber;
                    yield return Click(target);
                    yield return WaitFor(() => state.TurnNumber > before || state.IsOver, "Each guided tap is one real turn.", 30f);
                    continue;
                }
                yield return null;
            }
            Assert.That(state.IsOver, Is.True, "The guided battle finishes.");
            Assert.That(state.Victory && !state.Captured, Is.True, "Seed " + seed + " is a real first-battle victory under the normal rules.");
            yield return WaitFor(() => screen.ResultPanelVisible && screen.ResultCommitted,
                "The real victory must open its committed result and progression queue.", 60f);
            yield return FinishResultProgression();
            float resultDeadline = Time.realtimeSinceStartup + 60f;
            while (!(dialogue.IsOpen && screen.ResultPanelVisible) && Time.realtimeSinceStartup < resultDeadline)
                yield return null;
            Assert.That(dialogue.IsOpen && screen.ResultPanelVisible, Is.True,
                $"The guide explains the saved rewards over the real result. Turns={state.TurnNumber} lesson={lesson.CurrentLesson} " +
                $"running={lesson.IsRunning} holdsResult={lesson.HoldsResult} " +
                $"saved={root.SavedProfile.BattleTutorial}/{root.SavedProfile.BattleTutorialStep} " +
                $"dialogue={dialogue.IsOpen}/{dialogue.CoversInput} result={screen.ResultPanelVisible}/{screen.ResultCommitted} " +
                $"progression={screen.ProgressionPlaying} animation={screen.IsPresentingAction}\n" + string.Join("\n", transcript));
            yield return ReadDialogue(dialogue, transcript);
            var offence = FindButton("Result Add Offence");
            yield return WaitFor(() => arrow.IsShowing && arrow.Target == offence.transform && !dialogue.CoversInput,
                "The Victory card guides training with the controls available.");
            string tip = FindText("ResultDescription").text;
            Assert.That(tip, Does.Contain("Offence").And.Contain("Defence").And.Contain("HP").And.Contain("Critical"));
            var starter = state.PlayerMonster;
            int free = world.Progress.GetFreeStatPoints(starter);
            var previous = world.Progress.GetAllocation(starter.Id);
            Assert.That(world.Progress.GetMonsterLevel(starter.Id), Is.EqualTo(5));
            Assert.That(free, Is.Positive);
            yield return Click(FindButton("Result Add HP"));
            yield return WaitFor(() => !arrow.IsShowing, "Choosing a different stat completes the optional guidance.");
            var restored = new WorldSession(WorldPath).Progress;
            Assert.That(restored.GetFreeStatPoints(starter), Is.EqualTo(free - 1));
            Assert.That(restored.GetAllocation(starter.Id).Hp, Is.EqualTo(previous.Hp + 1));
            Assert.That(restored.GetAllocation(starter.Id).Offence, Is.EqualTo(previous.Offence));

            string all = string.Join("\n", transcript);
            StringAssert.Contains("equipped skills", all);
            Assert.That(all.Contains("Super effective") || all.Contains("neutral matchup") || all.Contains("resist") || all.Contains("shield absorbed"),
                Is.True, "The real matchup of the first attack is explained:\n" + all);
            StringAssert.Contains("Critical Chance", all);
            StringAssert.Contains("Now win the battle", all);
            StringAssert.Contains("Victory!", all);
            StringAssert.Contains("Experience grows", all);
            Assert.That(root.SavedProfile.BattleTutorial, Is.EqualTo(HomeTutorialStatus.Completed));
            Assert.That(new JourneyProfileStore(ProfilePath).Load().BattleTutorial, Is.EqualTo(HomeTutorialStatus.Completed), "Completion is saved.");
            Assert.That(new JourneyProfileStore(ProfilePath).Load().LevelUpTutorial, Is.EqualTo(HomeTutorialStatus.Completed));
            Assert.That(world.Progress.HasGameplayEncounterVictory(map.Id, node.Id), Is.True);
            Assert.That(world.Progress.Coins - coins, Is.EqualTo(node.RewardCoins), "The lesson adds no reward of its own.");
        }

        [UnityTest, Timeout(LessonTimeoutMilliseconds)]
        public IEnumerator FirstLevelUpGuideStillRunsAfterTheBattleLessonAndAllowsSavingPoints()
        {
            new JourneyProfileStore(ProfilePath).Save(LessonProfile("flampio", HomeTutorialStatus.Completed, HomeTutorialStatus.Completed, false));
            File.WriteAllText(WorldPath, LessonWorld(FirstLessonWild,
                "{\"monsterId\":\"flampio\",\"experience\":" + (MonsterGrowth.ExperienceForLevel(9) - 1) + "}", string.Empty));
            yield return OpenWildBattle(MapElement.Grass);
            var screen = CurrentBattleScreen();
            var starter = screen.State.PlayerMonster;
            yield return WinCurrentBattle();
            yield return FinishResultProgression();
            var lesson = SceneComponent<BattleTutorialController>();
            var dialogue = SceneComponent<StoryDialogueView>();
            var arrow = SceneComponent<TutorialArrowPresenter>();
            yield return WaitFor(() => lesson.CurrentLesson == BattleTutorialController.Lesson.LevelUp && arrow.IsShowing && !dialogue.CoversInput,
                "A normal battle teaches the first real level-up without blocking the Victory card.");
            int points = screen.Session.Progress.GetFreeStatPoints(starter);
            Assert.That(points, Is.Positive);
            yield return ReturnFromBattle();
            yield return WaitForScene(MapPath);
            Assert.That(new WorldSession(WorldPath).Progress.GetFreeStatPoints(starter), Is.EqualTo(points));
            Assert.That(new JourneyProfileStore(ProfilePath).Load().LevelUpTutorial, Is.EqualTo(HomeTutorialStatus.Completed));
        }

        [UnityTest, Timeout(LessonTimeoutMilliseconds)]
        public IEnumerator FirstCaptureLessonOpensAboveHalfChanceAndGuidesTheRealBagPrismAndThrow()
        {
            new JourneyProfileStore(ProfilePath).Save(LessonProfile("flampio", HomeTutorialStatus.Completed, HomeTutorialStatus.Pending, false));
            File.WriteAllText(WorldPath, LessonWorld(CaptureLessonWild, null, ",\"inventory\":[{\"itemId\":\"prism-water\",\"count\":3}]"));
            yield return LoadScene(MapPath);
            var root = AppRoot.Instance; var world = root.World; var map = CurrentMapScreen().CurrentMap;
            var node = PilotNode(map, CaptureLessonWild, NodeTrigger.Wild);
            PrepareBattleFixtureStory(world, map, node);
            Assert.That(world.TutorialCaptureOffered, Is.True, "The owed lesson is mirrored onto the session.");
            var prism = CommerceCatalog.Load().PrismFor(MapElement.Water);
            int seed = -1;
            for (int candidate = 2; candidate < 600 && seed < 0; candidate++)
            {
                if (new System.Random(candidate).NextDouble() >= .5) continue;
                var preview = world.GetWildPreview(map, node, candidate);
                if (preview != null && preview.Id != root.Profile.StarterId && !preview.IsRetired)
                    seed = candidate;
            }
            Assert.That(seed, Is.GreaterThan(0), "A seed whose first roll beats any chance above 50% is available.");
            Assert.That(world.VisitNode(map, node.Id, seed), Is.EqualTo(NodeVisitResult.Battle), world.LastError);
            var prepared = world.CreateBattle(root.Profile.StarterId, Resources.FindObjectsOfTypeAll<MonsterDefinition>(), seed);
            Assert.That(world.IsTutorialCaptureTarget(prepared), Is.True);
            Assert.That(prepared.EnemyHp, Is.LessThan(prepared.EnemyMaxHp), "The lesson's target opens wounded.");
            Assert.That(world.PrismCaptureChance(prepared, prism), Is.GreaterThan(WorldSession.TutorialCaptureChance), "The real chance is above 50% before the throw.");
            int quantity = world.Progress.GetItemCount(prism.Id);
            yield return LoadScene(BattlePath);
            var screen = CurrentBattleScreen(); var state = screen.State;
            Assert.That(state, Is.SameAs(prepared));
            var lesson = SceneComponent<BattleTutorialController>();
            var dialogue = SceneComponent<StoryDialogueView>();
            var arrow = SceneComponent<TutorialArrowPresenter>();
            var transcript = new List<string>();

            yield return WaitFor(() => dialogue.IsOpen && lesson.CurrentLesson == BattleTutorialController.Lesson.Capture,
                "The capture lesson starts in an eligible wild battle.", 40f);
            yield return ReadDialogue(dialogue, transcript);
            yield return WaitFor(() => dialogue.IsOpen, "The guide points out the item bag.");
            yield return ReadDialogue(dialogue, transcript);
            var bag = FindButton("BattleItemsButton");
            yield return WaitFor(() => arrow.IsShowing && arrow.Target == (RectTransform)bag.transform, "The arrow points at the real item bag.");
            yield return Click(bag);
            yield return WaitFor(() => dialogue.IsOpen, "The guide explains Prism elements.");
            yield return ReadDialogue(dialogue, transcript);
            var row = ActiveCommerceButton("BattleItem_" + prism.Id);
            yield return WaitFor(() => arrow.IsShowing && arrow.Target == (RectTransform)row.transform, "The arrow points at the owned Prism.");
            yield return Click(row);
            yield return WaitFor(() => dialogue.IsOpen, "The guide shows the real capture chance.");
            yield return ReadDialogue(dialogue, transcript);
            var use = ActiveCommerceButton("Use Battle Item");
            yield return WaitFor(() => arrow.IsShowing && arrow.Target == (RectTransform)use.transform, "The arrow points at Use.");
            Assert.That(state.TurnNumber, Is.Zero, "No Prism was thrown for the player.");
            yield return Click(use);
            yield return WaitFor(() => state.Captured, "The real roll succeeds and the capture commits.", 20f);
            Assert.That(FindImage("Battle Item Effect").gameObject.activeInHierarchy, Is.True, "The selected Prism is thrown.");
            Assert.That(world.Progress.GetItemCount(prism.Id), Is.EqualTo(quantity - 1), "Exactly one Prism is used.");
            Assert.That(new WorldSession(WorldPath).HasUsedTutorialCapture, Is.True, "The claim is saved with the capture.");

            float until = Time.realtimeSinceStartup + 60f;
            while (!(dialogue.IsOpen && screen.CaptureResultVisible) && Time.realtimeSinceStartup < until)
            {
                var progression = Object.FindFirstObjectByType<ProgressionSequenceController>();
                if (progression != null && progression.IsAwaitingSkillContinue) progression.ContinueSkill();
                else if (progression != null && progression.Phase == ProgressionPhase.SkillChoice)
                    FindButton("Progression Skip Skill", false).onClick.Invoke();
                else if (progression != null && progression.IsPlaying) progression.SkipAnimation();
                yield return null;
            }
            Assert.That(dialogue.IsOpen && screen.CaptureResultVisible, Is.True, "The guide celebrates on the real capture card.");
            Assert.That(lesson.HoldsResult, Is.True);
            float hold = Time.realtimeSinceStartup + 5f;
            while (Time.realtimeSinceStartup < hold) yield return null;
            Assert.That(SceneManager.GetActiveScene().path, Is.EqualTo(BattlePath), "The capture card waits while the guide speaks.");
            yield return ReadDialogue(dialogue, transcript);

            string all = string.Join("\n", transcript);
            StringAssert.Contains("%", all, "The real chance is shown before the throw.");
            StringAssert.Contains("Codex", all, "The guide explains where to equip the new companion.");
            Assert.That(root.SavedProfile.CaptureTutorial, Is.EqualTo(HomeTutorialStatus.Completed));
            Assert.That(root.World.TutorialCaptureOffered, Is.False, "The lesson's target ends with the lesson.");
        }

        [UnityTest, Timeout(LessonTimeoutMilliseconds)]
        public IEnumerator HealingLessonExplainsTheRealItemOnceAndLeavesTheChoiceToThePlayer()
        {
            new JourneyProfileStore(ProfilePath).Save(LessonProfile("flampio", HomeTutorialStatus.Completed, HomeTutorialStatus.Completed, true));
            File.WriteAllText(WorldPath, LessonWorld(FirstLessonWild, null,
                ",\"inventory\":[{\"itemId\":\"vital-draught\",\"count\":1}],\"monsterHealth\":[{\"monsterId\":\"flampio\",\"hp\":4}]"));
            yield return LoadScene(MapPath);
            var root = AppRoot.Instance; var world = root.World; var map = CurrentMapScreen().CurrentMap;
            var node = PilotNode(map, FirstLessonWild, NodeTrigger.Wild);
            Assert.That(world.VisitNode(map, node.Id, 1), Is.EqualTo(NodeVisitResult.Battle), world.LastError);
            var prepared = world.CreateBattle(root.Profile.StarterId, Resources.FindObjectsOfTypeAll<MonsterDefinition>(), 1);
            Assert.That((long)prepared.PlayerHp * 2, Is.LessThan(prepared.PlayerMaxHp), "The fixture starts hurt.");
            yield return LoadScene(BattlePath);
            var screen = CurrentBattleScreen(); var state = screen.State;
            var lesson = SceneComponent<BattleTutorialController>();
            var dialogue = SceneComponent<StoryDialogueView>();
            var arrow = SceneComponent<TutorialArrowPresenter>();
            var transcript = new List<string>();

            yield return WaitFor(() => dialogue.IsOpen && lesson.CurrentLesson == BattleTutorialController.Lesson.Item,
                "The healing lesson appears at the first relevant moment.", 40f);
            StringAssert.Contains("Vital Draught", dialogue.CurrentText);
            yield return ReadDialogue(dialogue, transcript);
            Assert.That(root.SavedProfile.HasSeenItemTutorial(0), Is.True, "The lesson is saved as soon as it is shown.");
            var bag = FindButton("BattleItemsButton");
            yield return WaitFor(() => arrow.IsShowing && arrow.Target == (RectTransform)bag.transform, "The arrow points at the item bag.");
            yield return Click(bag);
            var row = ActiveCommerceButton("BattleItem_" + ItemIds.VitalDraught);
            yield return WaitFor(() => arrow.IsShowing && arrow.Target == (RectTransform)row.transform, "The arrow points at the owned item.");
            yield return Click(row);
            yield return WaitFor(() => dialogue.IsOpen, "The item's limits follow its selection.");
            yield return ReadDialogue(dialogue, transcript);
            StringAssert.Contains("takes your turn", string.Join("\n", transcript));
            Assert.That(state.TurnNumber, Is.Zero, "Learning never spends a turn.");
            Assert.That(world.Progress.GetItemCount(ItemIds.VitalDraught), Is.EqualTo(1), "Nothing is used unless the player chooses Use.");
            Assert.That(SceneComponent<BattleItemView>().IsOpen, Is.True, "The player decides what to do next.");
            yield return Click(ActiveCommerceButton("Close Battle Items"));
            float quiet = Time.realtimeSinceStartup + 3f;
            while (Time.realtimeSinceStartup < quiet)
            {
                Assert.That(dialogue.IsOpen, Is.False, "A shown lesson is not repeated.");
                yield return null;
            }
        }
    }
}

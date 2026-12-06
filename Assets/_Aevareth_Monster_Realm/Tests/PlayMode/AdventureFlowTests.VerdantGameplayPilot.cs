using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using Aevareth.Adventure;
using Aevareth.Core;
using Aevareth.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Aevareth.Tests.PlayMode
{
    public sealed partial class AdventureFlowTests
    {
        [UnityTest]
        public IEnumerator SavedVerdantShowsTheObjectiveArrowAndQuestMarkerAndHidesWithPause()
        {
            _keyboard = InputSystem.AddDevice<Keyboard>();
            yield return OpenMap();
            var screen = CurrentMapScreen();
            var course = ActiveCampaignCourse();
            yield return WaitFor(() => screen.CanProcessPlatformerStory, "The course should be ready for guidance.");
            Assert.That(screen.TryGetPlatformerGuideLocation(out string world, out string location), Is.True);
            var guide = course.GetComponentInChildren<PlatformerQuestGuide>(true);
            Assert.That(guide, Is.Not.Null, "The loaded course must own its saved guide.");
            var marker = guide.Marker;
            Assert.That(marker != null && marker.HasArtwork, Is.True);
            var icon = marker.Icon;
            Assert.That(icon != null && icon.sprite.name == "quest-exclamation", Is.True);
            var presentation = course.GetComponent<PlatformerStoryPresentation>();
            var point = course.GetComponentsInChildren<PlatformerStoryPoint>(true).Single(item => item.Matches(world, location));
            var motor = course.GetComponentInChildren<PlatformerMotor>();
            var body = CampaignPlayerBody(motor);
            bool wasEnabled = motor.enabled, wasSimulated = body.simulated;
            bool wasReduced = AevarethUiPreferences.ReducedMotion;
            const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
            var arrow = (UnityEngine.UI.Image)typeof(PlatformerQuestGuide).GetField("_arrow", fields).GetValue(guide);
            var distance = (Text)typeof(PlatformerQuestGuide).GetField("_distance", fields).GetValue(guide);
            Assert.That(distance, Is.Not.Null);
            var fade = (CanvasGroup)typeof(PlatformerQuestGuide).GetField("_fade", fields).GetValue(guide);
            try
            {
                AevarethUiPreferences.ReducedMotion = false;
                // Stand near the actor without firing its trigger. Actor ranges read the Transform.
                motor.enabled = false;
                body.simulated = false;
                Vector2 stand = point.GuidePosition + Vector2.left * 4f;
                body.position = stand;
                body.transform.position = new Vector3(stand.x, stand.y, body.transform.position.z);
                yield return WaitFor(() => marker.IsShowing && icon.enabled, "The sprite should appear over the objective actor.");
                Assert.That(guide.MarkedLocationId, Is.EqualTo(location));
                Assert.That(presentation.TryGetVisibleBounds(world, location, out Bounds actor), Is.True);
                Assert.That(Vector2.Distance(marker.Anchor, new Vector2(actor.center.x, actor.max.y)), Is.LessThan(.05f));
                yield return WaitFor(() => arrow.isActiveAndEnabled && fade.alpha > 0f && distance.isActiveAndEnabled && distance.text == "4 m",
                    "The saved arrow and its distance should appear below the objective card while travelling.");
                Assert.That(guide.CurrentAim, Is.EqualTo(PlatformerQuestGuide.Aim.Right));
                stand = point.GuidePosition;
                body.position = stand;
                body.transform.position = new Vector3(stand.x, stand.y, body.transform.position.z);
                yield return WaitFor(() => guide.CurrentAim == PlatformerQuestGuide.Aim.Arrived && !arrow.enabled && !distance.enabled,
                    "Reaching the objective should hide the arrow and distance.");
                stand = point.GuidePosition + Vector2.right * 6f;
                body.position = stand;
                body.transform.position = new Vector3(stand.x, stand.y, body.transform.position.z);
                yield return WaitFor(() => guide.CurrentAim == PlatformerQuestGuide.Aim.Left && distance.isActiveAndEnabled && distance.text == "6 m",
                    "Passing the objective should reverse the arrow and update the distance.");
                Assert.That(distance.rectTransform.localRotation, Is.EqualTo(Quaternion.identity));
                Assert.That(course.GetComponentsInChildren<TextMesh>(true)
                    .Any(text => text.GetComponent<MeshRenderer>().enabled), Is.False);
                yield return WaitFor(() => Quaternion.Angle(icon.transform.localRotation, Quaternion.identity) > 3f,
                    "The quest sprite should shake.");
                AevarethUiPreferences.ReducedMotion = true;
                yield return WaitFor(() => Quaternion.Angle(icon.transform.localRotation, Quaternion.identity) < .05f,
                    "Reduced motion should hold the visible marker still.");
                Assert.That(marker.IsShowing, Is.True);
                var pause = (UnityEngine.UI.Button)typeof(PlatformerAdventureView).GetField("_pauseButton", fields).GetValue(course);
                yield return Click(pause);
                yield return WaitFor(() => course.IsPauseOpen && !marker.IsShowing && !icon.enabled && !distance.enabled,
                    "Pause must hide the complete guide.");
                Assert.That(fade.alpha, Is.Zero);
                yield return PressCollectionKey(Key.Escape);
                yield return WaitFor(() => !course.IsPauseOpen && marker.IsShowing && icon.enabled && distance.enabled && distance.text == "6 m",
                    "Returning to the course must restore the same objective guidance.");
                Assert.That(fade.alpha, Is.Positive);
                guide.enabled = false;
                Assert.That(distance.enabled, Is.False);
                Assert.That(marker.IsShowing || icon.enabled, Is.False, "A disabled guide must clear its marker in the same frame.");
                marker.Present(true, actor);
                Assert.That(icon.enabled, Is.True);
                yield return WaitFor(() => !icon.enabled, "The sprite must fade when presentation stops.");
                guide.enabled = true;
            }
            finally
            {
                AevarethUiPreferences.ReducedMotion = wasReduced;
                motor.enabled = wasEnabled;
                body.simulated = wasSimulated;
            }
        }

        [UnityTest, Timeout(LessonTimeoutMilliseconds)]
        public IEnumerator VerdantMovementHintsSaveOnlyAfterPlayerMoves()
        {
            new JourneyProfileStore(ProfilePath).Save(LessonProfile("leafkit", HomeTutorialStatus.Pending,
                HomeTutorialStatus.Pending, false));
            _keyboard = InputSystem.AddDevice<Keyboard>();
            yield return OpenMap();
            var world = AppRoot.Instance.World;
            var course = ActiveCampaignCourse();
            var motor = course.GetComponentInChildren<PlatformerMotor>();
            var body = CampaignPlayerBody(motor);
            yield return WaitFor(() => motor.Grounded && CurrentMapScreen().CanProcessPlatformerStory,
                "The first Verdant course should be ready for movement.");
            var arrival = course.GetComponentsInChildren<PlatformerStoryPoint>(true).Single(point => point.Matches("verdant-reach", "arrival"));
            var entry = typeof(PlatformerStoryPoint).GetField("_checkpoint", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(arrival) as Transform;
            Assert.That(body.position.x, Is.EqualTo(entry.position.x).Within(.1f), "The first objective starts near the village, without a long boundary walk.");
            yield return WaitFor(() => course.transform.Find("Platformer HUD/Safe Controls/World Name Panel/Movement Lesson").gameObject.activeInHierarchy,
                "The saved course should show its optional lesson.");
            Assert.That(world.Progress.HasStoryFlag("adventure-presentation/verdant-move-right"), Is.False);
            Assert.That(world.Progress.HasStoryFlag("adventure-presentation/verdant-jump"), Is.False);
            yield return UiAuditRecorder.Capture("verdant-movement-hint");

            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(Key.D));
            float start = body.position.x;
            yield return WaitFor(() => body.position.x > start + .12f &&
                world.Progress.HasStoryFlag("adventure-presentation/verdant-move-right"), "Walking right should save only after the body moves.");
            yield return WaitFor(() => SceneComponent<StoryDialogueView>().IsOpen, "Approaching the gate opens the welcome dialogue.");
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
            yield return FinishStorySection();
            yield return WaitFor(() => CurrentMapScreen().CanProcessPlatformerStory, "Walking resumes when the welcome closes.");
            yield return null;
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(Key.A));
            yield return WaitFor(() => world.Progress.HasStoryFlag("adventure-presentation/verdant-move-left"), "Walking left should save independently.");
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(Key.A, Key.LeftShift));
            yield return WaitFor(() => world.Progress.HasStoryFlag("adventure-presentation/verdant-run"), "The real run should save.");
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(Key.Space));
            yield return WaitFor(() => world.Progress.HasStoryFlag("adventure-presentation/verdant-jump"), "The manually launched jump should save.");
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
            yield return WaitFor(() => motor.Grounded, "Land before sliding.");
            Assert.That(course.GetComponentInChildren<TutorialSwipePresenter>(true).IsShowing, Is.True, "The slide lesson demonstrates the swipe.");
            Assert.That(course.GetComponentInChildren<TutorialArrowPresenter>(true).IsShowing, Is.False, "A tap arrow would point down at a swipe.");
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(Key.A, Key.LeftCtrl));
            yield return WaitFor(() => world.Progress.HasStoryFlag("adventure-presentation/verdant-slide"), "Sliding along the ground should save.");
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
            yield return null;
            var saved = new WorldSession(WorldPath);
            foreach (string lesson in new[] { "verdant-move-right", "verdant-move-left", "verdant-run", "verdant-jump", "verdant-slide" })
                Assert.That(saved.Progress.HasStoryFlag("adventure-presentation/" + lesson), Is.True, lesson);
            Assert.That(saved.Progress.DistinctGameplayWildEncounters("verdant-reach"), Is.Zero);
        }

        [UnityTest]
        public IEnumerator VerdantVillageArrivalKeepsTheSeparatePassageEntryAndDoesNotWriteProgress()
        {
            yield return OpenMap();
            var course = ActiveCampaignCourse();
            var body = CampaignPlayerBody(course.GetComponentInChildren<PlatformerMotor>());
            var arrival = course.GetComponentsInChildren<PlatformerStoryPoint>(true).Single(point => point.Matches("verdant-reach", "arrival"));
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var checkpoint = (Transform)typeof(PlatformerStoryPoint).GetField("_checkpoint", flags).GetValue(arrival);
            var boundary = (Transform)typeof(PlatformerStoryPoint).GetField("_entry", flags).GetValue(arrival);
            string saved = File.ReadAllText(WorldPath);
            Assert.That(course.TryRestoreSavedLocation(), Is.True);
            Assert.That(body.position.x, Is.EqualTo(checkpoint.position.x).Within(.01f));
            var restore = typeof(PlatformerAdventureView).GetMethod("TryRestoreSavedLocation", flags);
            Assert.That(restore.Invoke(course, new object[] { true }), Is.EqualTo(true));
            Assert.That(body.position.x, Is.EqualTo(boundary.position.x).Within(.01f));
            Assert.That(File.ReadAllText(WorldPath), Is.EqualTo(saved));
        }

        [UnityTest]
        [Timeout(600000)]
        public IEnumerator VerdantGameplayPilotUsesAuthoredActorsAndUnlocksThePhysicalPassage()
        {
            // The veteran fixture exercises normal battle actions without pacing the test around training.
            File.WriteAllText(WorldPath, "{\"version\":" + WorldSession.CurrentSaveVersion +
                ",\"monsterExperience\":[{\"monsterId\":\"flampio\",\"experience\":" +
                MonsterGrowth.ExperienceForLevel(25) + "}],\"statAllocations\":[{\"monsterId\":\"flampio\",\"defence\":20}]}");
            yield return OpenMap();
            var screen = CurrentMapScreen();
            var map = screen.CurrentMap;
            var world = AppRoot.Instance.World;
            Assert.That(map.Id, Is.EqualTo("verdant-reach"));
            var wilds = Enumerable.Range(1, 5).Select(i => PilotNode(map, $"gameplay-wild-{i:000}", NodeTrigger.Wild)).ToArray();
            var guide = PilotNode(map, "gameplay-guide-001", NodeTrigger.Npc);
            var openingWild = PilotNode(map, "gameplay-wild-006", NodeTrigger.Wild);
            var trainer = PilotNode(map, "gameplay-trainer-001", NodeTrigger.Trainer);
            var chest = PilotNode(map, "gameplay-chest-001", NodeTrigger.Treasure);
            var secondChest = PilotNode(map, "gameplay-chest-002", NodeTrigger.Treasure);
            var boss = map.Nodes.Single(node => node.Id == map.GuardianChallengeNodeId);
            var portal = map.Nodes.Single(node => node.Trigger == NodeTrigger.Portal && !string.IsNullOrEmpty(node.TargetWorldId));
            var next = WorldMaps().Single(candidate => candidate.Id == portal.TargetWorldId);
            Assert.That(portal.TargetNodeId, Is.EqualTo("arrival"));
            var course = ActiveCampaignCourse();
            Assert.That(screen.IsPlatformerOpen, Is.True);
            Assert.That(course.CourseCamera.isActiveAndEnabled, Is.True);
            Assert.That(screen.GetComponent<Canvas>().worldCamera, Is.SameAs(course.CourseCamera));
            foreach (var node in wilds.Append(guide).Append(openingWild).Append(trainer).Append(chest).Append(secondChest).Append(boss))
                Assert.That(course.SupportsLocation(map.Id, node.Id), Is.True, node.Id);
            Assert.That(world.IsWorldUnlocked(next), Is.False);
            AssertPilotObjectiveTarget(course, guide.Id);

            var passage = CoursePassage(course, map, next);
            yield return PlacePlayerAtPassage(course, passage);
            Assert.That(PassageLabel(passage), Does.Contain("Locked"));
            yield return UiAuditRecorder.Capture("verdant-pilot-passage-locked");
            yield return TapCoursePassage(course, passage, touch: false);
            Assert.That(screen.CurrentMap, Is.SameAs(map), "A physical tap cannot skip the locked chapter.");
            yield return WaitFor(() => SceneComponent<StoryDialogueView>().CurrentText.Contains(world.GetWorldLockedReason(next)),
                "The locked passage explains the progression requirement.");
            yield return FinishStorySection();

            var first = wilds[0];
            var second = wilds[1];
            Assert.That(first.FixedMonster, Is.Not.Null, first.Id);
            Assert.That(second.FixedMonster, Is.Not.Null, second.Id);
            Assert.That(first.FixedMonster, Is.Not.SameAs(second.FixedMonster));
            Assert.That(world.CanReachPlatformerLocation(map, first, out _), Is.False, "Budbuck cannot become the first encounter.");
            Assert.That(world.CanReachPlatformerLocation(map, second, out _), Is.False);
            Assert.That(world.GetQuestObjective(), Is.EqualTo("Talk to the Trail Guide."));
            int coinsBeforeGuide = world.Progress.Coins;
            var points = course.GetComponentsInChildren<PlatformerStoryPoint>(true);
            Assert.That(points.Single(point => point.Matches(map.Id, "arrival")).RestoreCheckpoint(), Is.True);
            var gate = course.GetComponentsInChildren<PlatformerStoryProp>(true).Single(prop => prop.name == "Verdant Welcome Gate");
            yield return WaitFor(() => gate.ShownStage == 0 && gate.GetComponent<BoxCollider2D>().enabled,
                "The starting blocker closes when the player returns to the village side.");
            var welcome = points.Single(point => point.Matches(map.Id, guide.Id));
            Assert.That(welcome.RequiresTap, Is.False);
            yield return WalkCourseOntoTrigger(course, welcome);
            var dialogue = SceneComponent<StoryDialogueView>();
            yield return WaitFor(() => dialogue.IsOpen && dialogue.CurrentText.Contains("Welcome to Verdant Reach"), "The Guide welcomes the player at the blocker.");
            Assert.That(gate.ShownStage, Is.Zero);
            Assert.That(gate.SavedStage(), Is.Zero, "The road remains blocked until the player acknowledges the welcome.");
            yield return UiAuditRecorder.Capture("verdant-welcome-gate");
            yield return FinishStorySection();
            yield return WaitFor(() => gate.ShownStage == 1 && !gate.GetComponent<BoxCollider2D>().enabled,
                "Finishing the welcome opens the road to the first encounter.");
            Assert.That(world.Progress.HasGameplayObjective(map.Id, "trail-guide"), Is.True);
            var guideSave = new WorldSession(WorldPath).Progress;
            Assert.That(guideSave.GetCurrentNodeId(map.Id), Is.EqualTo(guide.Id));
            Assert.That(guideSave.HasGameplayDiscovery(map.Id, guide.Id), Is.True);
            Assert.That(guideSave.HasCompleted(map.Id, guide.Id), Is.True, "Acknowledging the welcome keeps it from replaying on contact.");
            Assert.That(guideSave.Coins, Is.EqualTo(coinsBeforeGuide));
            var guideCheckpoint = CampaignCheckpoint(course, map.Id, guide.Id);
            var guideBody = CampaignPlayerBody(course.GetComponentInChildren<PlatformerMotor>());
            guideBody.position = new Vector2(guideCheckpoint.x + 3f, guideCheckpoint.y - 25f);
            guideBody.linearVelocity = Vector2.down * 8f;
            yield return WaitFor(() => Vector2.Distance(guideBody.position, guideCheckpoint) < .2f,
                "The first Guide stop sets its authored fall checkpoint.");
            Assert.That(world.GetQuestObjective(), Is.EqualTo("Win a wild battle."));
            Assert.That(CampaignJournal.TryGetDestinationFor(world, out _, out string nextLocation), Is.True);
            Assert.That(nextLocation, Is.EqualTo(openingWild.Id));
            AssertPilotObjectiveTarget(course, openingWild.Id);
            Assert.That(world.CanReachPlatformerLocation(map, first, out _), Is.False, "The welcome alone cannot unlock Budbuck.");

            yield return OpenPilotWildBattle(map, openingWild);
            Assert.That(CurrentBattleScreen().State.EnemyLevel, Is.EqualTo(3));
            yield return UiAuditRecorder.Capture("verdant-pilot-first-wild-battle");
            yield return ConfirmBattleRetreat();
            yield return WaitForBattleAction();
            yield return ReturnFromBattle();
            yield return WaitForScene(MapPath);
            Assert.That(world.Progress.GetWildEncounterGeneration(map.Id, openingWild.Id), Is.Zero);
            Assert.That(world.Progress.DistinctGameplayWildEncounters(map.Id), Is.Zero);

            yield return OpenPilotWildBattle(map, openingWild);
            yield return WinAndReturnFromPilotBattle();
            Assert.That(world.Progress.HasGameplayObjective(map.Id, "verdant-hunt"), Is.True);
            Assert.That(world.GetQuestObjective(), Is.EqualTo("Defeat the world boss."));
            AssertPilotObjectiveTarget(ActiveCampaignCourse(), boss.Id);
            Assert.That(world.IsWorldUnlocked(next), Is.False, "The completed hunt still requires the guardian.");

            yield return OpenPilotWildBattle(map, first);
            yield return WinAndReturnFromPilotBattle();
            Assert.That(world.Progress.GetWildEncounterGeneration(map.Id, first.Id), Is.EqualTo(1));
            Assert.That(world.Progress.HasGameplayEncounterVictory(map.Id, first.Id), Is.True);
            yield return OpenPilotWildBattle(map, second);
            yield return WinAndReturnFromPilotBattle();
            Assert.That(world.Progress.GetWildEncounterGeneration(map.Id, second.Id), Is.EqualTo(1));
            Assert.That(world.Progress.HasGameplayEncounterVictory(map.Id, second.Id), Is.True);
            Assert.That(world.Progress.DistinctGameplayWildEncounters(map.Id), Is.EqualTo(3));

            int coins = world.Progress.Coins;
            yield return WalkToPilotActorAndTap(map, chest);
            yield return WaitFor(() => world.Progress.HasCompleted(map.Id, chest.Id), "The chest animation awards its supplies.");
            Assert.That(world.Progress.Coins - coins, Is.InRange(chest.RandomTreasureRewards.MinimumCoins,
                chest.RandomTreasureRewards.MaximumCoins));
            Assert.That(world.Progress.HasGameplayObjective(map.Id, "verdant-trail-supplies"), Is.True);
            Assert.That(world.Progress.HasGameplayObjective(map.Id, "verdant-second-cache"), Is.False);
            yield return WaitFor(() => SceneComponent<StoryDialogueView>().IsOpen, "The chest presents its saved reward card.");
            yield return UiAuditRecorder.Capture("verdant-pilot-chest-reward");
            yield return FinishStorySection();

            yield return WalkToPilotActorAndTap(map, trainer);
            yield return EnterPilotBattle(trainer);
            yield return WinAndReturnFromPilotBattle();
            Assert.That(world.Progress.HasGameplayEncounterVictory(map.Id, trainer.Id), Is.True);
            Assert.That(world.IsWorldUnlocked(next), Is.False);

            yield return ReachCourseLocation(boss);
            yield return EnterPilotBattle(boss);
            // The Guardian can outlast the ordinary encounter budget even in the veteran fixture.
            yield return WinAndReturnFromPilotBattle(turnLimit: 16);
            Assert.That(world.Progress.HasGameplayEncounterVictory(map.Id, boss.Id), Is.True);
            Assert.That(world.IsWorldCompleted(map), Is.True);
            Assert.That(world.IsWorldUnlocked(next), Is.True);

            screen = CurrentMapScreen();
            if (screen.IsWorldUnlockOpen) yield return Click(FindButton("WorldUnlockSkipButton"));
            yield return WaitFor(() => screen.CanProcessPlatformerStory, "The guardian victory returns control to the course.");
            course = ActiveCampaignCourse();
            AssertPilotObjectiveTarget(course, portal.Id);
            passage = CoursePassage(course, map, next);
            yield return PlacePlayerAtPassage(course, passage);
            Assert.That(PassageLabel(passage), Does.Contain("Tap / click to travel"));
            yield return UiAuditRecorder.Capture("verdant-pilot-passage-ready");
            yield return TapCoursePassage(course, passage, touch: true);
            yield return WaitFor(() => screen.IsPlatformerOpen && screen.CurrentMap == next && !screen.IsSelectingWorld,
                "The physical Verdant passage loads the unlocked course.", 90f);
            yield return SkipAdventureCinematic("first-visit-" + next.Id);
            AssertPassageLanding(ActiveCampaignCourse(), next, portal.TargetNodeId, firstEntry: true);
            var saved = new WorldSession(WorldPath);
            Assert.That(saved.Progress.CurrentMapId, Is.EqualTo(next.Id));
            Assert.That(saved.Progress.GetCurrentNodeId(next.Id), Is.EqualTo(portal.TargetNodeId));
            Assert.That(saved.Progress.HasGameplayObjective(map.Id, "verdant-hunt"), Is.True);
            Assert.That(saved.Progress.HasGameplayObjective(map.Id, "verdant-trail-supplies"), Is.True);
            Assert.That(saved.Progress.HasGameplayEncounterVictory(map.Id, boss.Id), Is.True);
        }

        [UnityTest, Timeout(720000)]
        public IEnumerator SoloFlampioClearsVerdantThroughItsVisibleSkillCardsAndEarnedPreparation()
        {
            const string starterId = "flampio";
            const int calibratedSeed = 1;
            new JourneyProfileStore(ProfilePath).Save(LessonProfile(starterId,
                HomeTutorialStatus.Completed, HomeTutorialStatus.Completed, true));
            File.WriteAllText(WorldPath, "{\"version\":" + WorldSession.CurrentSaveVersion + ",\"skillSeed\":1," +
                "\"activeMonsterId\":\"flampio\",\"capturedMonsterIds\":[\"flampio\"],\"equippedMonsterIds\":[\"flampio\"]}");
            yield return OpenMap();
            var world = AppRoot.Instance.World;
            var map = CurrentMapScreen().CurrentMap;
            var starter = ActiveDefinition();
            Assert.That(map.Id, Is.EqualTo("verdant-reach"));
            Assert.That(starter.Id, Is.EqualTo(starterId));
            Assert.That(world.Progress.GetMonsterLevel(starterId), Is.EqualTo(3));
            Assert.That(world.Progress.GetAllocation(starterId).Total, Is.Zero, "Flampio starts without preallocated training.");
            int startingPoints = world.Progress.GetFreeStatPoints(starter);
            Assert.That(startingPoints, Is.EqualTo(2), "The normal level-three start has two unspent training points.");
            var guide = PilotNode(map, "gameplay-guide-001", NodeTrigger.Npc);
            var openingNode = PilotNode(map, "gameplay-wild-006", NodeTrigger.Wild);
            var chest = PilotNode(map, "gameplay-chest-001", NodeTrigger.Treasure);
            var guardian = map.Nodes.Single(node => node.Id == map.GuardianChallengeNodeId);
            var portal = map.Nodes.Single(node => node.Trigger == NodeTrigger.Portal && !string.IsNullOrEmpty(node.TargetWorldId));
            var next = WorldMaps().Single(destination => destination.Id == portal.TargetWorldId);

            AssertPilotObjectiveTarget(ActiveCampaignCourse(), guide.Id);
            var welcome = ActiveCampaignCourse().GetComponentsInChildren<PlatformerStoryPoint>(true)
                .Single(point => point.Matches(map.Id, guide.Id));
            yield return WalkCourseOntoTrigger(ActiveCampaignCourse(), welcome);
            yield return WaitFor(() => SceneComponent<StoryDialogueView>().IsOpen, "The Trail Guide explains the first battle.");
            yield return FinishStorySection();
            Assert.That(world.Progress.HasGameplayObjective(map.Id, "trail-guide"), Is.True);
            AssertPilotObjectiveTarget(ActiveCampaignCourse(), openingNode.Id);
            SetVerdantPilotEncounterSeed(map, openingNode, calibratedSeed);
            yield return OpenPilotWildBattle(map, openingNode, calibratedSeed);
            var opening = CurrentBattleScreen().State;
            Assert.That(opening.Skills.Select(move => move.Id), Is.EqualTo(new[] { "fire-cinder-brand" }));
            Assert.That(opening.PlayerPartyCount, Is.EqualTo(1));
            yield return WinCurrentBattle(turnLimit: 20);
            Assert.That(opening.TurnNumber, Is.GreaterThan(1));
            yield return FinishResultProgression();
            Assert.That(world.Progress.GetMonsterLevel(starterId), Is.EqualTo(5));
            int available = world.Progress.GetFreeStatPoints(starter);
            Assert.That(available - startingPoints, Is.EqualTo(2), "The first victory earns two training points.");
            foreach (string stat in new[] { "Offence", "Defence", "Critical", "HP" })
            {
                int remaining = world.Progress.GetFreeStatPoints(starter);
                yield return Click(FindButton("Result Add " + stat));
                yield return WaitFor(() => world.Progress.GetFreeStatPoints(starter) == remaining - 1,
                    "An allocation control spends one available point.");
            }
            Assert.That(world.Progress.GetFreeStatPoints(starter), Is.Zero);
            yield return ReturnFromBattle();
            yield return WaitForScene(MapPath);
            Assert.That(world.Progress.HasGameplayObjective(map.Id, "verdant-hunt"), Is.True);
            Assert.That(world.IsWorldUnlocked(next), Is.False);
            AssertPilotObjectiveTarget(ActiveCampaignCourse(), guardian.Id);

            var mapScreen = CurrentMapScreen();
            yield return WaitFor(() => mapScreen.CanProcessPlatformerStory, "The course is ready after the opening fight.");
            int experience = world.Progress.GetMonsterExperience(starterId);
            Assert.That(mapScreen.TryEnterPlatformerLocation("gameplay-wild-001"), Is.True);
            var preview = SceneComponent<StoryDialogueView>();
            Assert.That(preview.CurrentText, Does.Contain("Level 5. Grass type.").And.Contain("Optional fight."));
            var leave = preview.GetComponentsInChildren<Button>().Single(button =>
                button.GetComponentInChildren<Text>()?.text == "Walk away");
            yield return Click(leave);
            yield return WaitFor(() => !preview.IsOpen && world.Encounter == null, "Walking away returns to the same trail.");
            Assert.That(world.Progress.GetMonsterExperience(starterId), Is.EqualTo(experience));

            var draught = CommerceCatalog.Load().FindItem(ItemIds.GreaterVitalDraught);
            int coins = world.Progress.Coins;
            string firePrism = ItemIds.Prism(MapElement.Fire);
            int prisms = world.Progress.GetItemCount(firePrism);
            Assert.That(coins, Is.LessThan(draught.Price));
            yield return WalkToPilotActorAndTap(map, chest);
            yield return WaitFor(() => world.Progress.HasCompleted(map.Id, chest.Id), "The real chest awards its saved contents.");
            Assert.That(world.Progress.Coins - coins, Is.InRange(chest.RandomTreasureRewards.MinimumCoins,
                chest.RandomTreasureRewards.MaximumCoins));
            Assert.That(world.Progress.Coins, Is.GreaterThanOrEqualTo(draught.Price));
            Assert.That(world.Progress.GetItemCount(firePrism), Is.EqualTo(prisms + 1),
                "The Fire lead finds one Fire Prism in the Grass realm's first chest.");
            yield return WaitFor(() => SceneComponent<StoryDialogueView>().IsOpen, "The chest shows its reward card.");
            yield return FinishStorySection();

            yield return ChooseCampaignDestination(ActiveCampaignCourse(), "Home");
            yield return WaitForScene(HomePath);
            var home = SceneComponent<HomeScreen>();
            Assert.That(world.GetOwnedMonsters(starterId, home.MonsterCatalog).Select(monster => monster.Id),
                Is.EqualTo(new[] { starterId }));
            bool rested = world.Progress.NeedsRecovery(starter);
            if (rested)
            {
                yield return Click(CurrentVisibleUi<Button>("Home Sleep Toggle"));
                yield return WaitFor(() => world.IsMonsterSleeping(starter), "Flampio starts free recovery from Home.");
                Assert.That(AdvanceAutomaticRestBy(System.TimeSpan.FromHours(1)), Is.True);
                yield return WaitFor(() => !world.IsMonsterSleeping(starter) && !world.Progress.NeedsRecovery(starter),
                    "Normal rest recovers HP and move uses.");
            }
            yield return Click(ActiveCommerceButton("Celestial Shop Button"));
            var commerce = SceneComponent<CommerceHost>();
            yield return WaitFor(() => commerce.IsOpen && commerce.InventoryView.IsShop, "Home opens the authored shop.");
            var item = ActiveCommerceButton("CommerceItem_" + draught.Id);
            CommerceUi.Focus(item);
            CommerceUi.Reveal(commerce.InventoryView.ListScroll, item.gameObject);
            yield return WaitForAtlasNodePointer(item);
            yield return Click(item);
            yield return WaitFor(() => commerce.InventoryView.ActiveShopModal != null, "Selecting the draught opens its purchase card.");
            var confirm = ActiveCommerceButton("Confirm Purchase");
            var entrance = confirm.GetComponentInParent<AevarethCardEntrance>();
            yield return WaitFor(() => entrance == null || !entrance.IsPlaying, "The shop card is ready for confirmation.");
            coins = world.Progress.Coins;
            int stock = world.Progress.GetItemCount(draught.Id);
            yield return Click(confirm);
            if (world.Progress.GetItemCount(draught.Id) == stock)
            {
                yield return WaitFor(() => confirm.IsInteractable() && (entrance == null || !entrance.IsPlaying),
                    "The final purchase confirmation is ready.");
                yield return Click(confirm);
            }
            yield return WaitFor(() => commerce.InventoryView.ActiveModal == null, "The purchase closes after one item is paid for.");
            Assert.That(world.Progress.Coins, Is.EqualTo(coins - draught.Price));
            Assert.That(world.Progress.GetItemCount(draught.Id), Is.EqualTo(stock + 1));
            yield return PressCollectionKey(Key.Escape);
            yield return WaitFor(() => !commerce.IsOpen, "Closing the shop restores Home navigation.");
            yield return Click(FindButton("ExploreButton"));
            yield return WaitForScene(MapPath);
            yield return WaitFor(() => CurrentMapScreen().IsPlatformerOpen && CurrentMapScreen().CurrentMap == map,
                "Home continues in the saved Verdant course.", 90f);
            Assert.That(world.GetCurrentNode(map).Id, Is.EqualTo(chest.Id));

            SetVerdantPilotEncounterSeed(map, guardian, calibratedSeed);
            yield return ReachCourseLocation(guardian);
            yield return EnterPilotBattle(guardian, calibratedSeed);
            var boss = CurrentBattleScreen().State;
            Assert.That(boss.PlayerPartyCount, Is.EqualTo(1));
            Assert.That(boss.PlayerLevel, Is.EqualTo(5));
            Assert.That(boss.EnemyLevel, Is.EqualTo(12));
            Assert.That(boss.EnemyMaxHp, Is.EqualTo(80));
            Assert.That(boss.Skills.Select(move => move.Id), Is.EqualTo(new[] { "fire-cinder-brand", "air-featherfan-flurry" }));
            yield return WinSoloFlampioGuardianViaControls(boss, draught.Id, stock + 1);
            Assert.That(rested || world.Progress.GetItemCount(draught.Id) == stock, Is.True,
                "The route used either real Home recovery or the earned battle heal.");
            Assert.That(world.Progress.GetItemCount(draught.Id), Is.InRange(stock, stock + 1));
            TestContext.WriteLine($"SOLO_FLAMPIO_UI opening-turns={opening.TurnNumber}; guardian-turns={boss.TurnNumber}; " +
                $"home-rest={rested}; draught-spent={world.Progress.GetItemCount(draught.Id) == stock}");
            yield return FinishResultProgression();
            Assert.That(world.Progress.GetMonsterLevel(starterId), Is.GreaterThanOrEqualTo(9), "The Guardian result prepares the solo starter for Terra Crown.");
            yield return ReturnFromBattle();
            yield return WaitForScene(MapPath);
            var screen = CurrentMapScreen();
            yield return WaitFor(() => screen.IsWorldUnlockOpen, "The Guardian victory presents the next chapter.");
            yield return Click(FindButton("WorldUnlockSkipButton"));
            yield return WaitFor(() => screen.CanProcessPlatformerStory, "The unlock returns control to the course.");
            Assert.That(world.IsWorldUnlocked(next), Is.True);
            var saved = new WorldSession(WorldPath);
            Assert.That(saved.Progress.HasGameplayEncounterVictory(map.Id, guardian.Id), Is.True);
            Assert.That(saved.PendingWorldUnlock(WorldMaps()), Is.Null);
            var course = ActiveCampaignCourse();
            AssertPilotObjectiveTarget(course, portal.Id);
            var passage = CoursePassage(course, map, next);
            yield return PlacePlayerAtPassage(course, passage);
            yield return TapCoursePassage(course, passage, touch: true);
            yield return WaitFor(() => screen.IsPlatformerOpen && screen.CurrentMap == next && !screen.IsSelectingWorld,
                "The unlocked physical passage opens the next chapter.", 90f);
            Assert.That(new WorldSession(WorldPath).Progress.CurrentMapId, Is.EqualTo(next.Id));
        }

        private static void SetVerdantPilotEncounterSeed(MapDefinition map, MapNodeDefinition node, int seed)
        {
            // This controls admission and encounter selection on the saved course.
            var screen = CurrentMapScreen();
            var field = typeof(WorldMapScreen).GetField("_encounterSeeds", BindingFlags.Instance | BindingFlags.NonPublic);
            var seeds = (System.Collections.Generic.Dictionary<string, int>)field.GetValue(screen);
            seeds[map.Id + "/" + node.Id] = seed;
            Assert.That(screen.GetEncounterSeed(node.Id), Is.EqualTo(seed));
        }

        private IEnumerator WinSoloFlampioGuardianViaControls(BattleState battle, string draughtId, int initialDraughts)
        {
            var world = AppRoot.Instance.World;
            for (int turn = 0; turn < 20 && !battle.IsOver; turn++)
            {
                int before = battle.TurnNumber;
                int choice = HighestDamageSampleSkill(battle);
                int damage = battle.PreviewSkillDamage(choice);
                Assert.That(damage, Is.Positive, "This path has an available visible attack card.");
                int enemyHpAndShield = battle.EnemyHp + battle.EnemyShield;
                if (2 * battle.PlayerHp <= battle.PlayerMaxHp && damage < enemyHpAndShield &&
                    world.Progress.GetItemCount(draughtId) == initialDraughts)
                {
                    int hp = battle.PlayerHp;
                    var screen = CurrentBattleScreen();
                    var drawer = screen.ItemView;
                    var lesson = SceneComponent<BattleTutorialController>();
                    var dialogue = SceneComponent<StoryDialogueView>();
                    yield return WaitFor(() => screen.CanOpenItems, "The preceding skill presentation releases the battle inventory control.");
                    yield return null;
                    bool healingLesson = lesson.CurrentLesson == BattleTutorialController.Lesson.Item;
                    if (healingLesson && dialogue.IsOpen)
                        yield return FinishStorySection();
                    yield return WaitForAtlasNodePointer(screen.ItemLauncher);
                    yield return Click(screen.ItemLauncher);
                    yield return WaitFor(() => drawer.IsOpen, "The visible inventory control opens the battle drawer.");
                    var item = drawer.RowFor(draughtId);
                    Assert.That(item, Is.Not.Null, "The purchased draught appears in the active item drawer.");
                    CommerceUi.Focus(item);
                    drawer.Reveal(item);
                    yield return WaitForAtlasNodePointer(item);
                    yield return Click(item);
                    yield return WaitFor(() => drawer.SelectedItem?.Id == draughtId && drawer.UseButton != null,
                        "The selected draught shows its use control.");
                    if (healingLesson && lesson.CurrentLesson == BattleTutorialController.Lesson.Item)
                    {
                        yield return WaitFor(() => dialogue.IsOpen, "The selected draught shows the item lesson's limits.");
                        yield return FinishStorySection();
                    }
                    yield return WaitForAtlasNodePointer(drawer.UseButton);
                    yield return UiAuditRecorder.Capture("verdant-solo-guardian-heal");
                    yield return Click(drawer.UseButton);
                    yield return WaitFor(() => battle.TurnNumber == before + 1, "An equipped heal spends one real battle turn.", 45f);
                    Assert.That(SceneComponent<BattlePartyView>().IsOpen, Is.False,
                        "The solo draught goes directly to the active companion.");
                    Assert.That(battle.PlayerHpAfterPlayerAction, Is.GreaterThan(hp));
                    Assert.That(world.Progress.GetItemCount(draughtId), Is.EqualTo(initialDraughts - 1));
                }
                else
                {
                    int uses = battle.GetSkillUses(choice);
                    var card = SceneComponent<BattleSkillPanel>().MoveButton(choice);
                    yield return Click(card);
                    yield return WaitFor(() => battle.TurnNumber == before + 1, "A visible skill click commits one turn.", 45f);
                    Assert.That(battle.GetSkillUses(choice), Is.EqualTo(uses - 1));
                }
                yield return WaitFor(() => battle.IsOver
                        ? CurrentBattleScreen().ResultPanelVisible || CurrentBattleScreen().ProgressionPlaying
                        : CurrentBattleScreen().AwaitingPlayerChoice,
                    "The shown Guardian action finishes before the next input.", 45f);
            }
            Assert.That(battle.Victory && !battle.Captured && battle.EnemyHp == 0, Is.True,
                $"Flampio must finish the calibrated solo sequence. Turn {battle.TurnNumber}, HP {battle.PlayerHp}/{battle.EnemyHp}.");
        }

        private static MapNodeDefinition PilotNode(MapDefinition map, string id, NodeTrigger trigger)
        {
            var node = map.Nodes.SingleOrDefault(candidate => candidate.Id == id);
            Assert.That(node, Is.Not.Null, "The saved Verdant pilot needs " + id);
            Assert.That(node.StandaloneGameplay && node.Trigger == trigger, Is.True, id);
            return node;
        }

        private IEnumerator OpenPilotWildBattle(MapDefinition map, MapNodeDefinition node, int? battleSeed = null)
        {
            var world = AppRoot.Instance.World;
            Assert.That(world.TryGetWildEncounterPreview(map, node, out var monster, out int level, out int stage), Is.True);
            Assert.That(monster, Is.SameAs(node.FixedMonster));
            Assert.That(stage, Is.EqualTo(node.GuaranteedWildEvolutionStage));
            yield return WalkToPilotActorAndTap(map, node);
            yield return WaitFor(() => world.Encounter != null, "Touching the habitat starts the authored wild encounter at " + node.Id);
            Assert.That(world.Encounter.Enemy, Is.SameAs(monster));
            Assert.That(world.Encounter.Level, Is.EqualTo(level));
            Assert.That(world.Encounter.Stage, Is.EqualTo(stage));
            yield return EnterPilotBattle(node, battleSeed);
        }

        private IEnumerator EnterPilotBattle(MapNodeDefinition node, int? battleSeed = null)
        {
            var world = AppRoot.Instance.World;
            var screen = CurrentMapScreen();
            yield return WaitFor(() => world.Encounter?.Node == node && !screen.IsPlatformerDiscoveryPlaying &&
                SceneComponent<StoryDialogueView>().IsOpen, "The saved actor opens the battle invitation at " + node.Id);
            yield return FinishTrainerIntroductionIfPresent();

            BattleState prepared = null;
            void SeedBattleOnSceneLoad(Scene scene, LoadSceneMode mode)
            {
                if (scene.path != BattlePath) return;
                Assert.That(world.Encounter?.Node, Is.SameAs(node));
                var battleScreen = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<BattleScreen>(true)).Single();
                Assert.That(battleScreen.State, Is.Null, "Seed the accepted battle before the screen starts.");
                var monsters = NativeField<MonsterDefinition[]>(battleScreen, "_monsters");
                prepared = world.CreateBattle(AppRoot.Instance.Profile.StarterId, monsters, battleSeed.Value);
            }

            // Follow the real invitation and transition before creating the turn-zero checkpoint.
            // BattleScreen.Start adopts the active WorldSession battle once the scene is loaded.
            if (battleSeed.HasValue) SceneManager.sceneLoaded += SeedBattleOnSceneLoad;
            try
            {
                yield return FinishStorySection();
                yield return WaitForScene(BattlePath);
            }
            finally
            {
                if (battleSeed.HasValue) SceneManager.sceneLoaded -= SeedBattleOnSceneLoad;
            }
            if (battleSeed.HasValue)
            {
                Assert.That(prepared, Is.Not.Null, "The accepted battle was seeded during the real scene transition.");
                Assert.That(CurrentBattleScreen().State, Is.SameAs(prepared));
                Assert.That(prepared.TurnNumber, Is.Zero);
                Assert.That(prepared.EnemySkillSeed, Is.EqualTo(SkillLearning.Seed(battleSeed.Value, prepared.EnemyMonster.Id)));
                TestContext.WriteLine($"VERDANT_BATTLE_SEED node={node.Id} combat={battleSeed.Value} enemy={prepared.EnemySkillSeed}");
            }
            yield return WaitFor(() => CurrentBattleScreen().AwaitingPlayerChoice &&
                FindButton("BattleRetreatButton", false).IsInteractable(),
                "The opening deployment must release battle controls.");
        }

        private IEnumerator WinAndReturnFromPilotBattle(int turnLimit = 12)
        {
            yield return WinCurrentBattle(turnLimit: turnLimit);
            yield return FinishResultProgression();
            yield return ReturnFromBattle();
            yield return WaitForScene(MapPath);
        }

        private IEnumerator WalkToPilotActorAndTap(MapDefinition map, MapNodeDefinition node)
        {
            var screen = CurrentMapScreen();
            var course = ActiveCampaignCourse();
            PrepareBattleFixtureStory(AppRoot.Instance.World, map, node);
            var point = course.GetComponentsInChildren<PlatformerStoryPoint>(true).Single(candidate => candidate.Matches(map.Id, node.Id));
            Assert.That(point.RequiresTap, Is.EqualTo(node.RequiresTap), node.Id);
            Assert.That(point.RestoreCheckpoint(), Is.True, "The saved encounter has a nearby standing point.");
            Physics2D.SyncTransforms();
            yield return new WaitForFixedUpdate();
            yield return WaitFor(() => screen.CanProcessPlatformerStory, "The active course accepts input at " + node.Id);

            yield return WalkCourseIntoInteractionRange(course, point, .3f);
            yield return null;
            course.CourseCamera.GetComponent<PlatformerCamera>().SnapToTarget();
            yield return UiAuditRecorder.Capture("verdant-pilot-" + node.Id);
            if (point.RequiresTap) yield return TapCoursePassage(course, point, touch: false);
            else yield return WalkCourseOntoTrigger(course, point); // Wild monsters, trainers and guardians trigger on contact.
        }

        private static void AssertPilotObjectiveTarget(PlatformerAdventureView course, string location)
        {
            var guide = course.GetComponentInChildren<PlatformerQuestGuide>(true);
            Assert.That(guide, Is.Not.Null);
            guide.RefreshTarget();
            Assert.That(guide.HasTarget, Is.True);
            Assert.That(guide.GuidedLocationId, Is.EqualTo(location));
            Assert.That(guide.Marker != null && guide.Marker.HasArtwork, Is.True);
        }

        private static IEnumerator WalkCourseOntoTrigger(PlatformerAdventureView course, PlatformerStoryPoint point)
        {
            var motor = course.GetComponentInChildren<PlatformerMotor>();
            var body = CampaignPlayerBody(motor);
            var trigger = point.GetComponent<BoxCollider2D>();
            var player = body.GetComponent<Collider2D>();
            var controls = course.GetComponentInChildren<PlatformerTouchControls>();
            bool restoreControls = controls.enabled;
            controls.enabled = false;
            motor.SetInputEnabled(true);
            motor.SetMove(Mathf.Sign(trigger.bounds.center.x - body.position.x));
            try
            {
                float deadline = Time.realtimeSinceStartup + TimeoutSeconds;
                while (!trigger.bounds.Intersects(player.bounds) && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(trigger.bounds.Intersects(player.bounds), Is.True, "Walking reaches the trigger of " + point.name);
            }
            finally
            {
                motor.ClearInput();
                controls.enabled = restoreControls;
            }
        }
    }
}

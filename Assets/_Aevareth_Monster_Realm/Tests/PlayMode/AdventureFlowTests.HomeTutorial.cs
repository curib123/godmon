using System.Collections;
using System.IO;
using System.Linq;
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
    /// <summary>The Home tutorial on the saved Home scene, driven by real pointer input and the real controls.</summary>
    public sealed partial class AdventureFlowTests
    {
        private static void SeedHomeTutorial(HomeTutorialStatus status, int step = 0) =>
            new JourneyProfileStore(ProfilePath).Save(new JourneyProfile("wanderer", "flampio", "Aelia", 21,
                JourneyOnboardingStage.Complete, JourneyProfile.TutorialPageCount, status, step));

        /// <summary>Seeds a Home tutorial that is already <paramref name="step"/> steps in, inside a running session. A half-way lesson found at
        /// launch is retired (each guide is shown once), so the steps are advanced through the live profile, as the controller does.</summary>
        private static void SeedHomeTutorialMidSession(int step)
        {
            SeedHomeTutorial(HomeTutorialStatus.Pending);
            var root = new GameObject("Tutorial fixture AppRoot").AddComponent<AppRoot>();
            for (int i = 0; i < step; i++) Assert.That(root.AdvanceHomeTutorial(i), Is.True);
        }

        private static StoryDialogueView TutorialDialogue() => SceneComponent<StoryDialogueView>();

        // One accepted tap per step, exactly like the player's tap-to-continue.
        private static IEnumerator TapThroughDialogue(StoryDialogueView dialogue)
        {
            float deadline = Time.realtimeSinceStartup + 25f;
            while (dialogue.IsOpen && Time.realtimeSinceStartup < deadline)
            {
                yield return new WaitForSecondsRealtime(.15f);
                if (dialogue.IsOpen) dialogue.Advance();
            }
            Assert.That(dialogue.IsOpen, Is.False, "The dialogue closes after its last page.");
        }

        private static IEnumerator WaitForDialogue(StoryDialogueView dialogue, string startsWith) =>
            WaitFor(() => dialogue.IsOpen && dialogue.CurrentText.StartsWith(startsWith), "Dialogue '" + startsWith + "' appears.");

        private static void AssertArrowIsPassive(TutorialArrowPresenter arrow)
        {
            Assert.That(arrow.GetComponent<CanvasGroup>().blocksRaycasts, Is.False);
            Assert.That(arrow.GetComponent<CanvasGroup>().interactable, Is.False);
            Assert.That(arrow.GetComponentsInChildren<Graphic>(true).Any(graphic => graphic.raycastTarget), Is.False, "The arrow never intercepts a pointer.");
            Assert.That(arrow.GetComponent<GraphicRaycaster>(), Is.Null);
        }

        private static Rect ScreenRect(RectTransform rect)
        {
            var canvas = rect.GetComponentInParent<Canvas>().rootCanvas;
            Camera camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            var corners = new Vector3[4];
            rect.GetWorldCorners(corners);
            var min = (Vector2)RectTransformUtility.WorldToScreenPoint(camera, corners[0]);
            var max = (Vector2)RectTransformUtility.WorldToScreenPoint(camera, corners[2]);
            return Rect.MinMaxRect(Mathf.Min(min.x, max.x), Mathf.Min(min.y, max.y), Mathf.Max(min.x, max.x), Mathf.Max(min.y, max.y));
        }

        private static IEnumerator WaitForArrowOn(TutorialArrowPresenter arrow, string targetName)
        {
            float deadline = Time.realtimeSinceStartup + TimeoutSeconds;
            while (Time.realtimeSinceStartup < deadline &&
                   !(arrow.IsShowing && arrow.Target != null && arrow.Target.name == targetName && arrow.Visibility > .9f)) yield return null;
            var wanted = Resources.FindObjectsOfTypeAll<TutorialTarget>().FirstOrDefault(t => t.name == targetName && t.gameObject.scene == SceneManager.GetActiveScene());
            string detail = "arrow showing=" + arrow.IsShowing + " target=" + (arrow.Target != null ? arrow.Target.name : "none") + " visibility=" + arrow.Visibility +
                " | " + targetName + (wanted == null ? " has no TutorialTarget" : " available=" + wanted.IsAvailable + " onScreen=" + TutorialTargetRegistry.IsOnScreen(wanted.Rect) + " rect=" + ScreenRect(wanted.Rect)) +
                " | dialogueOpen=" + TutorialDialogue().IsOpen;
            Assert.That(arrow.IsShowing && arrow.Target != null && arrow.Target.name == targetName && arrow.Visibility > .9f, Is.True, "The arrow highlights " + targetName + ". " + detail);
        }

        private IEnumerator ClickArrowTarget(TutorialArrowPresenter arrow, string targetName)
        {
            yield return WaitForArrowOn(arrow, targetName);
            AssertArrowIsPassive(arrow);
            // The arrow stands beside the control, never over it, and stays on screen.
            var anchor = (RectTransform)arrow.transform.Find("Anchor");
            Rect target = ScreenRect(arrow.Target), beside = ScreenRect(anchor);
            bool clear = arrow.PointsRight ? beside.xMax <= target.xMin + 3f :
                beside.yMin >= target.yMax - 3f || beside.yMax <= target.yMin + 3f;
            Assert.That(clear, Is.True, "The arrow does not cover " + targetName + ": target " + target + " arrow " + beside + " screen " + Screen.width + "x" + Screen.height + " pointsUp=" + arrow.PointsUp);
            Assert.That(new Rect(0, 0, Screen.width, Screen.height).Overlaps(beside), Is.True, targetName + ": arrow " + beside + " target " + target + " screen " + Screen.width + "x" + Screen.height + " pointsUp=" + arrow.PointsUp);
            Assert.That(TutorialDialogue().IsOpen, Is.False, "The dialogue is hidden while the arrow guides.");
            yield return Click(arrow.Target.GetComponent<Button>());
        }

        private static IEnumerator AssertTutorialArrowBlink(TutorialArrowPresenter arrow)
        {
            bool flash = AevarethUiPreferences.ReducedFlash, motion = AevarethUiPreferences.ReducedMotion;
            try
            {
                var group = arrow.GetComponent<CanvasGroup>();
                AevarethUiPreferences.ReducedFlash = false;
                AevarethUiPreferences.ReducedMotion = false;
                yield return WaitFor(() => arrow.Visibility >= 1f, "Measure the pulse after the entrance fade has finished.");
                float low = 1f, high = 0f;
                yield return WaitFor(() =>
                {
                    low = Mathf.Min(low, group.alpha);
                    high = Mathf.Max(high, group.alpha);
                    return high - low > .2f;
                }, "The arrow blinks smoothly.");
                Assert.That(low, Is.GreaterThan(.3f), "It never disappears while blinking.");

                AevarethUiPreferences.ReducedFlash = true;
                AevarethUiPreferences.ReducedMotion = true;
                yield return null;
                yield return null;
                low = 1f;
                high = 0f;
                float started = Time.unscaledTime;
                for (int frames = 0; frames < 12 || Time.unscaledTime - started < 1.3f; frames++)
                {
                    low = Mathf.Min(low, group.alpha);
                    high = Mathf.Max(high, group.alpha);
                    yield return null;
                }
                Assert.That(high - low, Is.LessThan(.01f), "Reduced Motion/Flash gives a stable arrow.");
                Assert.That(low, Is.GreaterThan(.95f), "The stable arrow is fully visible.");
            }
            finally
            {
                AevarethUiPreferences.ReducedFlash = flash;
                AevarethUiPreferences.ReducedMotion = motion;
            }
        }

        [UnityTest, Timeout(900000)]
        public IEnumerator HomeTutorialGuidesEachRealControlAndFinishesThroughContinueAdventure()
        {
            SeedHomeTutorial(HomeTutorialStatus.Pending);
            File.WriteAllText(WorldPath, "{\"version\":14,\"monsterHealth\":[{\"monsterId\":\"flampio\",\"hp\":4}]}");
            yield return LoadScene(HomePath);
            var controller = SceneComponent<HomeTutorialController>();
            var dialogue = TutorialDialogue();
            var arrow = controller.Arrow;
            var home = SceneComponent<HomeScreen>();
            var commerce = SceneComponent<CommerceHost>();
            var codex = SceneComponent<MonsterCodexView>();
            var world = AppRoot.Instance.World;
            int coins = world.Progress.Coins;
            var inventoryBefore = world.Progress.GetItemCount("prism-land");
            Assert.That(Object.FindObjectsByType<HomeTutorialController>(FindObjectsInactive.Include).Length, Is.EqualTo(1));

            // Step 1: welcome. Dialogue first, no arrow yet.
            yield return WaitForDialogue(dialogue, "Welcome home, Wayfarer!");
            Assert.That(arrow.IsShowing, Is.False);
            yield return TapThroughDialogue(dialogue);
            yield return WaitFor(() => AppRoot.Instance.SavedProfile.HomeTutorialStep >= 1, "Each finished step autosaves.");

            // Step 2: rest. The arrow shows only after the dialogue and waits for the real Sleep tap.
            yield return WaitForDialogue(dialogue, "After a tough battle");
            yield return TapThroughDialogue(dialogue);
            var monster = home.ActiveMonster;
            Assert.That(world.IsMonsterSleeping(monster), Is.False, "Nothing is slept for the player.");
            yield return WaitForArrowOn(arrow, "Home Sleep Toggle");
            yield return AssertTutorialArrowBlink(arrow);
            yield return ClickArrowTarget(arrow, "Home Sleep Toggle");
            Assert.That(world.IsMonsterSleeping(monster), Is.True, "The real Sleep control ran.");
            yield return WaitForDialogue(dialogue, "Sleeping recovers");
            yield return TapThroughDialogue(dialogue);

            // Conditional wake step: the lesson hands the monster back awake.
            yield return WaitForDialogue(dialogue, "If Wake is available");
            yield return TapThroughDialogue(dialogue);
            yield return ClickArrowTarget(arrow, "Home Sleep Toggle");
            Assert.That(world.IsMonsterSleeping(monster), Is.False);

            // Step 3: Codex.
            yield return WaitForDialogue(dialogue, "Every monster has a story!");
            yield return TapThroughDialogue(dialogue);
            yield return ClickArrowTarget(arrow, "MonsterCodexButton");
            Assert.That(codex.IsOpen, Is.True);
            yield return WaitForDialogue(dialogue, "This is your Codex.");
            yield return TapThroughDialogue(dialogue);
            yield return WaitFor(() => arrow.IsShowing && arrow.Target != null && arrow.Target.name.StartsWith("CodexEntry_"), "An available monster entry is highlighted.");
            yield return ClickArrowTarget(arrow, arrow.Target.name);
            Assert.That(codex.IsDetailOpen, Is.True);
            yield return WaitForDialogue(dialogue, "The overview introduces");
            yield return TapThroughDialogue(dialogue);
            yield return WaitFor(() => arrow.IsShowing && arrow.Target != null && arrow.Target.GetComponent<TutorialTarget>().Id == "codex.detailBack", "Back is highlighted.");
            yield return ClickArrowTarget(arrow, arrow.Target.name);
            yield return ClickArrowTarget(arrow, "Codex HomeButton");
            Assert.That(codex.IsOpen, Is.False);

            // Step 4: Inventory.
            yield return WaitForDialogue(dialogue, "Your Inventory holds");
            yield return TapThroughDialogue(dialogue);
            yield return ClickArrowTarget(arrow, "Celestial Inventory Bag");
            Assert.That(commerce.PageName, Is.EqualTo("Inventory"));
            yield return WaitForDialogue(dialogue, "Every item you carry");
            yield return TapThroughDialogue(dialogue);
            yield return WaitFor(() => arrow.IsShowing || dialogue.IsOpen, "Inventory guidance continues.");
            if (arrow.IsShowing && arrow.Target.name.StartsWith("CommerceItem_"))
            {
                Assert.That(arrow.Target.name, Does.Contain("prism"), "Prism Orbs are the highlighted item.");
                yield return ClickArrowTarget(arrow, arrow.Target.name);
            }
            yield return WaitForDialogue(dialogue, "Prism Orbs let you capture");
            yield return TapThroughDialogue(dialogue);
            for (int guard = 0; guard < 4 && commerce.IsOpen; guard++)
            {
                yield return WaitFor(() => arrow.IsShowing && arrow.Target != null, "A way out of the inventory is highlighted.");
                yield return ClickArrowTarget(arrow, arrow.Target.name);
                yield return WaitFor(() => commerce.InventoryView.ActiveModal == null, "The inventory sheet dismisses.");
            }
            Assert.That(commerce.IsOpen, Is.False);

            // Step 5: Shop.
            yield return WaitForDialogue(dialogue, "Need supplies for your journey?");
            yield return TapThroughDialogue(dialogue);
            yield return ClickArrowTarget(arrow, "Celestial Shop Button");
            Assert.That(commerce.PageName, Is.EqualTo("Shop"));
            yield return WaitForDialogue(dialogue, "Pick an item");
            yield return TapThroughDialogue(dialogue);
            yield return WaitFor(() => arrow.IsShowing || dialogue.IsOpen, "Shop guidance continues.");
            if (arrow.IsShowing && (arrow.Target.name.StartsWith("ShopMonster_") || arrow.Target.name.StartsWith("CommerceItem_")))
            {
                yield return ClickArrowTarget(arrow, arrow.Target.name);
                yield return WaitForDialogue(dialogue, "The details show");
                yield return TapThroughDialogue(dialogue);
            }
            else if (dialogue.IsOpen) yield return TapThroughDialogue(dialogue);
            for (int guard = 0; guard < 4 && commerce.IsOpen; guard++)
            {
                yield return WaitFor(() => arrow.IsShowing && arrow.Target != null, "A way out of the shop is highlighted.");
                yield return ClickArrowTarget(arrow, arrow.Target.name);
                yield return WaitFor(() => commerce.InventoryView.ActiveModal == null, "The shop sheet dismisses.");
            }
            Assert.That(commerce.IsOpen, Is.False);
            Assert.That(world.Progress.Coins, Is.EqualTo(coins), "Nothing is bought for the player.");
            Assert.That(world.Progress.GetItemCount("prism-land"), Is.EqualTo(inventoryBefore));

            // Inspect the live Rewards and Draw screens without claiming or spending anything.
            int crystals = world.Progress.Crystals;
            int tickets = world.Progress.GetItemCount(WayfarerDrawCatalog.DrawTicketId);
            var rewardsBefore = world.GetPeriodicRewardStatus();
            yield return WaitForDialogue(dialogue, "Open Rewards");
            yield return TapThroughDialogue(dialogue);
            yield return ClickArrowTarget(arrow, "Home Rewards Button");
            Assert.That(SceneComponent<PeriodicRewardsView>().IsOpen, Is.True);
            yield return WaitForDialogue(dialogue, "Daily claims advance");
            yield return TapThroughDialogue(dialogue);
            yield return ClickArrowTarget(arrow, "Close Rewards");
            yield return WaitFor(() => !SceneComponent<PeriodicRewardsView>().IsOpen, "The Rewards card dismisses.");
            Assert.That(SceneComponent<PeriodicRewardsView>().IsOpen, Is.False);
            yield return WaitForDialogue(dialogue, "Visit Draw");
            yield return TapThroughDialogue(dialogue);
            yield return ClickArrowTarget(arrow, "Home Draw Button");
            Assert.That(commerce.PageName, Is.EqualTo("Draws"));
            yield return WaitForDialogue(dialogue, "Browse Item");
            yield return TapThroughDialogue(dialogue);
            yield return ClickArrowTarget(arrow, "Draw Details");
            yield return WaitForDialogue(dialogue, "The odds list");
            yield return TapThroughDialogue(dialogue);
            yield return ClickArrowTarget(arrow, "Draw Details Back");
            yield return ClickArrowTarget(arrow, "Close Draw Modal");
            yield return WaitFor(() => !commerce.IsOpen, "The Draw card dismisses.");
            Assert.That(commerce.IsOpen, Is.False);
            Assert.That(world.Progress.Coins, Is.EqualTo(coins));
            Assert.That(world.Progress.Crystals, Is.EqualTo(crystals));
            Assert.That(world.Progress.GetItemCount(WayfarerDrawCatalog.DrawTicketId), Is.EqualTo(tickets));
            Assert.That(world.GetPeriodicRewardStatus().WeekClaims, Is.EqualTo(rewardsBefore.WeekClaims));

            // Continue Adventure uses the real transition, then completion is saved.
            yield return WaitForDialogue(dialogue, "You're ready, Wayfarer!");
            Assert.That(AppRoot.Instance.SavedProfile.HomeTutorial, Is.EqualTo(HomeTutorialStatus.Pending), "Not complete until the player goes.");
            yield return TapThroughDialogue(dialogue);
            yield return ClickArrowTarget(arrow, "ExploreButton");
            yield return WaitForScene(MapPath);
            var saved = AppRoot.Instance.SavedProfile;
            Assert.That(saved.HomeTutorial, Is.EqualTo(HomeTutorialStatus.Completed));
            Assert.That(saved.ShouldOfferHomeTutorial, Is.False);
            Assert.That(saved.OnboardingStage, Is.EqualTo(JourneyOnboardingStage.Complete));
            Assert.That(world.Progress.Coins, Is.EqualTo(coins));
        }

        [UnityTest]
        public IEnumerator HomeTutorialExplainsRecoveryWithoutAskingAFullHpCompanionToSleep()
        {
            SeedHomeTutorialMidSession(1);
            yield return LoadScene(HomePath);
            var dialogue = TutorialDialogue();
            yield return WaitForDialogue(dialogue, "After a tough battle");
            yield return TapThroughDialogue(dialogue);
            yield return WaitForDialogue(dialogue, "Sleeping recovers HP");
            Assert.That(SceneComponent<HomeTutorialController>().Arrow.IsShowing, Is.False);
            Assert.That(SceneComponent<HomeScreen>().IsActiveMonsterSleeping, Is.False);
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator HomeTutorialManagementResumesInTheRealOwnedTabAndEquipsAReserve()
        {
            var saved = new JourneyProfile("wanderer", "flampio", "Aelia", 21, JourneyOnboardingStage.Complete,
                JourneyProfile.TutorialPageCount, HomeTutorialStatus.Completed);
            new JourneyProfileStore(ProfilePath).Save(saved);
            File.WriteAllText(WorldPath, "{\"version\":14,\"capturedMonsterIds\":[\"leafkit\"],\"equippedMonsterIds\":[\"flampio\"]}");
            // The lesson is two steps in, inside a running session (a lesson found half-way at launch is retired).
            var running = new GameObject("Tutorial fixture AppRoot").AddComponent<AppRoot>();
            Assert.That(running.AdvanceLesson(TutorialLesson.MonsterManagement, 0), Is.True);
            Assert.That(running.AdvanceLesson(TutorialLesson.MonsterManagement, 1), Is.True);
            yield return LoadScene(HomePath);
            var arrow = SceneComponent<HomeTutorialController>().Arrow;
            var dialogue = TutorialDialogue();
            yield return ClickArrowTarget(arrow, "MonsterCodexButton");
            yield return ClickArrowTarget(arrow, "Captured Equipped Monsters");
            yield return WaitForDialogue(dialogue, "Use the Equip action");
            yield return TapThroughDialogue(dialogue);
            var root = AppRoot.Instance;
            var catalog = SceneComponent<HomeScreen>().MonsterCatalog;
            Assert.That(root.World.IsMonsterEquipped("leafkit", root.Profile.StarterId, catalog), Is.False);
            Assert.That(root.SavedProfile.MonsterManagementTutorialStep, Is.EqualTo(2));
            yield return ClickArrowTarget(arrow, "Collection Party Toggle");
            yield return WaitForDialogue(dialogue, "Use Unequip");
            Assert.That(root.World.IsMonsterEquipped("leafkit", root.Profile.StarterId, catalog), Is.True);
            Assert.That(root.SavedProfile.MonsterManagementTutorialStep, Is.EqualTo(3));
        }

        [UnityTest]
        public IEnumerator ManagementTipsExplainReplacementAndWakingWithoutChangingTheParty()
        {
            var profile = new JourneyProfile("wanderer", "flampio", "Aelia", 21, JourneyOnboardingStage.Complete,
                JourneyProfile.TutorialPageCount, HomeTutorialStatus.Completed, itemTutorialsOffered: true,
                monsterManagementTutorial: HomeTutorialStatus.Completed);
            new JourneyProfileStore(ProfilePath).Save(profile);
            File.WriteAllText(WorldPath, "{\"version\":15,\"activeMonsterId\":\"flampio\",\"capturedMonsterIds\":[\"leafkit\",\"aquafin\",\"sparkit\",\"bramblekin\"]," +
                "\"equippedMonsterIds\":[\"flampio\",\"aquafin\",\"sparkit\",\"bramblekin\"],\"monsterHealth\":[{\"monsterId\":\"leafkit\",\"hp\":8}]," +
                "\"monsterRecovery\":[{\"monsterId\":\"leafkit\",\"utcTicks\":" + System.DateTime.UtcNow.Ticks + "}]}");
            yield return LoadScene(HomePath);
            var world = AppRoot.Instance.World;
            var party = world.Progress.EquippedMonsterIds.ToArray();
            var reserve = SceneComponent<HomeScreen>().MonsterCatalog.Single(monster => monster.Id == "leafkit");
            var dialogue = TutorialDialogue();
            yield return Click(FindButton("MonsterCodexButton"));
            yield return Click(FindButton("Captured Equipped Monsters"));
            yield return WaitForDialogue(dialogue, "All four slots are filled.");
            yield return TapThroughDialogue(dialogue);
            yield return WaitFor(() => world.Progress.HasStoryFlag("adventure-presentation/codex-full-party"), "The replacement tip is remembered.");
            yield return Click(FindButton("CodexEntry_leafkit"));
            yield return WaitForDialogue(dialogue, "Wake ends this rest.");
            yield return TapThroughDialogue(dialogue);
            yield return WaitFor(() => world.Progress.HasStoryFlag("adventure-presentation/codex-wake-companion"), "The Wake tip is remembered.");
            Assert.That(world.Progress.EquippedMonsterIds, Is.EqualTo(party));
            Assert.That(world.IsMonsterSleeping(reserve), Is.True);
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator HomeTutorialStatsExplainEarnedPointsWithoutSpendingOrRepeating()
        {
            SeedHomeTutorial(HomeTutorialStatus.Completed);
            File.WriteAllText(WorldPath, "{\"version\":" + WorldSession.CurrentSaveVersion +
                ",\"monsterExperience\":[{\"monsterId\":\"flampio\",\"experience\":" + MonsterGrowth.ExperienceForLevel(15) + "}]}");
            yield return LoadScene(HomePath);
            var world = AppRoot.Instance.World;
            var active = SceneComponent<HomeScreen>().ActiveMonster;
            int freePoints = world.Progress.GetFreeStatPoints(active);
            Assert.That(freePoints, Is.Positive);
            yield return Click(FindButton("Companion Nameplate"));
            Assert.That(TutorialDialogue().IsOpen, Is.False);
            yield return Click(FindButton("Monster Growth Tab"));
            var dialogue = TutorialDialogue();
            yield return WaitForDialogue(dialogue, "You have stat points to spend");
            yield return TapThroughDialogue(dialogue);
            yield return WaitFor(() => world.Progress.HasStoryFlag("adventure-presentation/home-stat-allocation"), "The tip is acknowledged.");
            Assert.That(world.Progress.GetFreeStatPoints(active), Is.EqualTo(freePoints));
            yield return Click(FindButton("Monster Overview Tab"));
            yield return Click(FindButton("Monster Growth Tab"));
            yield return new WaitForSecondsRealtime(1f);
            Assert.That(dialogue.IsOpen, Is.False);
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator SkipTutorialAsksFirstAndPersistsOnlyAfterYes()
        {
            SeedHomeTutorial(HomeTutorialStatus.Pending);
            yield return LoadScene(HomePath);
            var controller = SceneComponent<HomeTutorialController>();
            var dialogue = TutorialDialogue();
            yield return WaitForDialogue(dialogue, "Welcome home, Wayfarer!");
            var skip = dialogue.GetComponentsInChildren<Button>(true).Single(button => button.name == "Tutorial Skip");
            Assert.That(skip.gameObject.activeInHierarchy, Is.True, "A subtle skip action is inside the tutorial dialogue.");
            yield return Click(skip);
            var confirm = SceneComponent<SaveDialog>("Tutorial Skip Dialog");
            yield return WaitFor(() => confirm.IsOpen && !dialogue.IsOpen, "A confirmation appears in place of the dialogue.");
            Assert.That(confirm.PrimaryButton.GetComponentInChildren<Text>().text, Is.EqualTo("Yes"));
            Assert.That(confirm.CancelButton.GetComponentInChildren<Text>().text, Is.EqualTo("No"));
            Assert.That(AppRoot.Instance.SavedProfile.HomeTutorial, Is.EqualTo(HomeTutorialStatus.Pending), "Nothing is skipped before confirmation.");

            yield return Click(confirm.CancelButton);
            yield return WaitForDialogue(dialogue, "Welcome home, Wayfarer!");
            Assert.That(AppRoot.Instance.SavedProfile.HomeTutorial, Is.EqualTo(HomeTutorialStatus.Pending), "No keeps the tutorial.");

            yield return Click(skip);
            yield return WaitFor(() => confirm.IsOpen, "Asks again.");
            yield return Click(confirm.PrimaryButton);
            yield return WaitFor(() => !controller.IsActive, "The tutorial stops immediately.");
            Assert.That(AppRoot.Instance.SavedProfile.HomeTutorial, Is.EqualTo(HomeTutorialStatus.Skipped));
            Assert.That(dialogue.IsOpen, Is.False);
            Assert.That(controller.Arrow.IsShowing, Is.False);
            // Normal Home input is back at once: the Codex opens from the real button.
            yield return Click(CurrentVisibleUi<Button>("MonsterCodexButton"));
            Assert.That(SceneComponent<MonsterCodexView>().IsOpen, Is.True);

            // A later visit does not restart it.
            yield return LoadScene(HomePath);
            yield return new WaitForSecondsRealtime(2f);
            Assert.That(TutorialDialogue().IsOpen, Is.False);
            Assert.That(SceneComponent<HomeTutorialController>().IsActive, Is.False);
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator InterruptedTutorialResumesAtTheSavedStepAndNeverDuplicates()
        {
            // Welcome, rest and wake were completed before the app was interrupted.
            SeedHomeTutorialMidSession(3);
            yield return LoadScene(HomePath);
            var dialogue = TutorialDialogue();
            yield return WaitForDialogue(dialogue, "Every monster has a story!");
            Assert.That(Object.FindObjectsByType<HomeTutorialController>(FindObjectsInactive.Include).Length, Is.EqualTo(1));
            Assert.That(Object.FindObjectsByType<TutorialArrowPresenter>(FindObjectsInactive.Include).Length, Is.EqualTo(1));
            // Reloading Home mid-lesson resumes the same step, not an extra one. (A real restart retires the guide instead.)
            yield return LoadScene(HomePath);
            yield return WaitForDialogue(TutorialDialogue(), "Every monster has a story!");
            Assert.That(AppRoot.Instance.SavedProfile.HomeTutorialStep, Is.EqualTo(3));
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator ATutorialLeftHalfWayWhenTheAppClosedIsRetiredAtLaunchInsteadOfResuming()
        {
            SeedHomeTutorial(HomeTutorialStatus.Pending, 3); // An earlier session stopped here.
            yield return LoadScene(HomePath);
            yield return new WaitForSecondsRealtime(2f);
            Assert.That(TutorialDialogue().IsOpen, Is.False, "Each guide is shown once.");
            Assert.That(SceneComponent<HomeTutorialController>().IsActive, Is.False);
            Assert.That(AppRoot.Instance.SavedProfile.HomeTutorial, Is.EqualTo(HomeTutorialStatus.Skipped));
            Assert.That(new JourneyProfileStore(ProfilePath).Load().HomeTutorial, Is.EqualTo(HomeTutorialStatus.Skipped), "The retirement is saved.");
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator EstablishedJourneysAreNotForcedAndReplayFromHelpLeavesTheSaveUntouched()
        {
            SeedHomeTutorial(HomeTutorialStatus.NotOffered);
            yield return LoadScene(HomePath);
            var dialogue = TutorialDialogue();
            yield return new WaitForSecondsRealtime(2f);
            Assert.That(dialogue.IsOpen, Is.False, "An older save is not forced through the tutorial.");
            Assert.That(SceneComponent<HomeTutorialController>().IsActive, Is.False);
            string profileBefore = File.ReadAllText(ProfilePath), worldBefore = File.Exists(WorldPath) ? File.ReadAllText(WorldPath) : null;

            // Settings > Help > Replay Home Tutorial, with real taps.
            yield return Click(CurrentVisibleUi<Button>("PresentationSettingsButton"));
            yield return Click(FindButton("How to Play"));
            yield return Click(FindButton("Replay Home Tutorial"));
            yield return WaitForDialogue(dialogue, "Welcome home, Wayfarer!");
            Assert.That(SceneComponent<HomeTutorialController>().Progress.Persistent, Is.False, "Replay is educational only.");
            yield return TapThroughDialogue(dialogue);
            yield return WaitForDialogue(dialogue, "After a tough battle");
            // Skip the replay: still no save change.
            var skip = dialogue.GetComponentsInChildren<Button>(true).Single(button => button.name == "Tutorial Skip");
            yield return Click(skip);
            yield return Click(SceneComponent<SaveDialog>("Tutorial Skip Dialog").PrimaryButton);
            yield return WaitFor(() => !SceneComponent<HomeTutorialController>().IsActive, "Replay stops.");
            Assert.That(File.ReadAllText(ProfilePath), Is.EqualTo(profileBefore), "Replay never changes the saved journey.");
            Assert.That(AppRoot.Instance.SavedProfile.HomeTutorial, Is.EqualTo(HomeTutorialStatus.NotOffered));
            if (worldBefore != null) Assert.That(File.ReadAllText(WorldPath), Is.EqualTo(worldBefore));
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator ReplayFromSettingsAwayFromHomeReturnsHomeThenStartsWithoutChangingTheSave()
        {
            SeedHomeTutorial(HomeTutorialStatus.NotOffered);
            yield return LoadScene(MapPath);
            string profileBefore = File.ReadAllText(ProfilePath);
            SceneComponent<CommerceHost>().OpenSettings();
            yield return Click(FindButton("How to Play"));
            yield return Click(FindButton("Replay Home Tutorial"));
            yield return WaitForScene(HomePath);
            var dialogue = TutorialDialogue();
            yield return WaitForDialogue(dialogue, "Welcome home, Wayfarer!");
            Assert.That(HomeTutorialLauncher.ReplayPending, Is.False, "The one-shot request is consumed.");
            Assert.That(SceneComponent<HomeTutorialController>().Progress.Persistent, Is.False);
            Assert.That(File.ReadAllText(ProfilePath), Is.EqualTo(profileBefore));
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator HomeTutorialHelpReplaysOpeningAndReturnsWithoutChangingEitherSave()
        {
            SeedHomeTutorial(HomeTutorialStatus.NotOffered);
            yield return LoadScene(HomePath);
            var world = SceneComponent<HomeScreen>();
            string profileBefore = File.ReadAllText(ProfilePath);
            string worldBefore = File.Exists(WorldPath) ? File.ReadAllText(WorldPath) : null;

            yield return Click(CurrentVisibleUi<Button>("PresentationSettingsButton"));
            yield return Click(FindButton("How to Play"));
            yield return Click(FindButton("Replay Opening"));
            var intro = Object.FindAnyObjectByType<JourneyIntroductionView>();
            Assert.That(intro, Is.Not.Null);
            intro.SendMessage("OnApplicationFocus", true);
            Assert.That(intro.IsPlaying, Is.True);
            Assert.That(intro.TotalDurationSeconds, Is.InRange(15f, 25f));
            yield return Click(FindButton("IntroductionContinueButton"));
            yield return WaitFor(() => intro == null, "Skipping closes the replay overlay.");

            Assert.That(SceneManager.GetActiveScene().path, Is.EqualTo(HomePath));
            Assert.That(world.IsNavigating, Is.False);
            Assert.That(SceneComponent<SharedSettingsView>().IsHelpOpen, Is.True);
            Assert.That(File.ReadAllText(ProfilePath), Is.EqualTo(profileBefore));
            Assert.That(File.Exists(WorldPath) ? File.ReadAllText(WorldPath) : null, Is.EqualTo(worldBefore));
        }

        private static T SceneComponent<T>(string name) where T : Component => FindComponent<T>(name);
    }
}

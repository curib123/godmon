using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Aevareth.Adventure;
using Aevareth.Core;
using Aevareth.Core.Advertising;
using Aevareth.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Aevareth.Tests.PlayMode
{
    public sealed partial class AdventureFlowTests
    {
#if UNITY_EDITOR
        [UnityTest, Timeout(300000)]
        public IEnumerator HomeAutomaticallyPreparesTestAdsWithoutPlayerFacingDiagnostics()
        {
            SeedHomeTutorial(HomeTutorialStatus.Completed);
            File.WriteAllText(WorldPath, "{\"version\":15,\"coins\":100}");
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Aevareth_Monster_Realm/Prefabs/Core/AppRoot.prefab");
            Assert.That(prefab, Is.Not.Null);
            Object.Instantiate(prefab);
            yield return LoadScene(HomePath);
            yield return WaitFor(() => !HomeTutorialController.IsRunning && !GildedLoadingScreen.IsVisible &&
                AdvertisingService.Instance != null && AdvertisingService.Instance.CanOfferReward, "Home prepares optional test ads automatically.");
            var home = Object.FindAnyObjectByType<HomeScreen>();
            var service = AdvertisingService.Instance;
            Assert.That(service.Controller.IsMock && service.Controller.Initialized, Is.True);
            Assert.That(home.GetComponentInChildren<AdsTestPanel>(true), Is.Null);
            Assert.That(home.GetComponentInChildren<DevelopmentAdsOnly>(true), Is.Null);
            Assert.That(home.GetComponentsInChildren<Button>(true).Any(button => button.name.Contains("Ads Test")), Is.False);
            Assert.That(home.CanOpenPresentationSettings, Is.True);
            int coins = AppRoot.Instance.World.Progress.Coins;
            yield return CaptureHome("Logs/AdsProduction-20261202/Runtime", "home-no-test-controls");
            var host = home.GetComponent<CommerceHost>();
            host.OpenShop(); yield return null;
            var offer = host.InventoryView.GetComponentsInChildren<AdRewardButton>(true).Single();
            offer.Refresh();
            Assert.That(offer.GetComponentsInChildren<Button>(true).Single().gameObject.activeInHierarchy, Is.True);
            Assert.That(AppRoot.Instance.World.Progress.Coins, Is.EqualTo(coins), "Initialization and offers never grant rewards automatically.");
            Assert.That(service.Controller.Busy, Is.False, "Opening a shop never forces a fullscreen ad.");
            host.Close();
        }
#endif
        [UnityTest, Timeout(600000)]
        public IEnumerator AdventureTabOpensAtlasWhileContinueResumesTheSavedWorld()
        {
            File.WriteAllText(WorldPath, "{\"version\":12,\"currentMapId\":\"verdant-reach\",\"currentNodes\":[{\"mapId\":\"verdant-reach\",\"nodeId\":\"arrival\"}]}");
            yield return LoadScene(HomePath);
            string saved = File.ReadAllText(WorldPath);
            yield return Click(CurrentVisibleUi<Button>("AdventureDockButton"));
            yield return WaitForScene(MapPath);
            Assert.That(CurrentMapScreen().IsWorldSelectionOpen, Is.True, "The Adventure tab is world selection, even with a saved checkpoint.");
            Assert.That(CurrentMapScreen().IsPlatformerOpen, Is.False);
            Assert.That(File.ReadAllText(WorldPath), Is.EqualTo(saved));
            CurrentMapScreen().GoHome(); yield return WaitForScene(HomePath);
            yield return Click(FindButton("ExploreButton")); yield return WaitForScene(MapPath);
            Assert.That(CurrentMapScreen().IsPlatformerOpen, Is.True, "Continue Adventure resumes the saved course.");
            Assert.That(CurrentMapScreen().IsWorldSelectionOpen, Is.False);
        }

        [UnityTest]
        public IEnumerator HomeSleepControlTogglesTheCurrentMonstersArtAndSleepEffect()
        {
            File.WriteAllText(WorldPath, "{\"version\":14,\"monsterHealth\":[{\"monsterId\":\"flampio\",\"hp\":4}]}");
            yield return LoadScene(HomePath);
            var world = AppRoot.Instance.World;
            var monster = Resources.FindObjectsOfTypeAll<MonsterDefinition>().First(item => item.Id == "flampio");
            var portrait = CurrentVisibleUi<Image>("Starter Portrait");
            var effect = FindObject("Home Sleep Zzz").GetComponent<Text>();
            var button = CurrentVisibleUi<Button>("Home Sleep Toggle");
            var label = button.transform.Find("Sleep Action").GetComponent<Text>();
            int level = world.Progress.GetMonsterLevel(monster.Id);
            Assert.That(world.IsMonsterSleeping(monster), Is.False);
            Assert.That(portrait.sprite, Is.SameAs(monster.GetFrontForLevel(level)));
            Assert.That(effect.enabled, Is.False);
            yield return Click(button);
            Assert.That(world.IsMonsterSleeping(monster), Is.True);
            Assert.That(effect.enabled, Is.True, "The sleep effect begins as soon as the state changes.");
            // Falling asleep eases over half a second; the artwork swaps at its midpoint, inside the fade.
            yield return new WaitForSecondsRealtime(SleepPresentation.TransitionSeconds + .15f);
            Assert.That(portrait.sprite, Is.SameAs(monster.GetBackForLevel(level)));
            Assert.That(effect.enabled, Is.True);
            Assert.That(label.text, Is.EqualTo("Wake"));
            Vector2 before = effect.rectTransform.anchoredPosition;
            yield return new WaitForSecondsRealtime(.15f);
            Assert.That(effect.rectTransform.anchoredPosition, Is.Not.EqualTo(before), "The sleep effect animates over the central portrait.");
            Assert.That(effect.color.a, Is.GreaterThanOrEqualTo(.7f), "The sleep effect stays visible throughout its animation.");
            var hub = SceneComponent<HomeHubScreen>();
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            var sprites = (Sprite[])typeof(HomeHubScreen).GetField("_sprites", flags).GetValue(hub);
            var bounds = (Rect[])typeof(HomeHubScreen).GetField("_visibleRects", flags).GetValue(hub);
            int spriteIndex = System.Array.IndexOf(sprites, portrait.sprite);
            Assert.That(spriteIndex, Is.GreaterThanOrEqualTo(0), "The current back sprite has authored visible bounds.");
            Vector3 local = portrait.rectTransform.InverseTransformPoint(effect.rectTransform.position);
            Rect imageRect = portrait.rectTransform.rect;
            float x = (local.x - imageRect.xMin) / imageRect.width, y = (local.y - imageRect.yMin) / imageRect.height;
            Assert.That(x, Is.EqualTo(bounds[spriteIndex].xMax).Within(.08f));
            Assert.That(y, Is.EqualTo(bounds[spriteIndex].yMax).Within(.08f), "The effect follows the visible silhouette, not transparent padding.");
            yield return Click(button);
            Assert.That(world.IsMonsterSleeping(monster), Is.False);
            yield return new WaitForSecondsRealtime(SleepPresentation.TransitionSeconds + .15f);
            Assert.That(portrait.sprite, Is.SameAs(monster.GetFrontForLevel(level)));
            Assert.That(effect.enabled, Is.False);
            Assert.That(label.text, Is.EqualTo("Recover"));
        }

        [UnityTest]
        public IEnumerator HomeHubShowsTheSavedActiveEvolutionAndCollectionPreservesProgress()
        {
            // A version-10 save without sleep state; its legacy-curve EXP (10 x 39 x 42) migrates to level 40.
            File.WriteAllText(WorldPath, "{\"version\":10,\"coins\":137,\"activeMonsterId\":\"bramblekin\",\"capturedMonsterIds\":[\"bramblekin\"],\"monsterExperience\":[{\"monsterId\":\"bramblekin\",\"experience\":" +
                10 * 39 * 42 + "}],\"monsterHealth\":[{\"monsterId\":\"bramblekin\",\"hp\":5}]}");
            yield return LoadScene(HomePath);
            var hub = Object.FindAnyObjectByType<HomeHubScreen>();
            Assert.That(hub.IsSanctuary, Is.False);
            var monster = Resources.FindObjectsOfTypeAll<MonsterDefinition>().First(item => item.Id == "bramblekin");
            Assert.That(AppRoot.Instance.World.IsMonsterSleeping(monster), Is.False,
                "Loading an injured companion without saved sleep state keeps it awake.");
            Assert.That(FindObject("Starter Portrait").GetComponent<Image>().sprite, Is.SameAs(monster.GetFrontForLevel(40)));
            Assert.That(FindObject("Home Sleep Zzz").GetComponent<Text>().enabled, Is.False);
            Assert.That(CurrentVisibleUi<Text>("Gilded Hero Level").text,Is.EqualTo("Lv. 40"));
            Assert.That(CurrentVisibleUi<Text>("Gilded Hero Health").text,Does.StartWith("5/"));
            Assert.That(CurrentVisibleUi<Text>("Celestial Coin Balance").text,Is.EqualTo("137"),"The current visible wallet reflects the saved coins.");
            Assert.That(CurrentVisibleUi<Text>("Celestial Crystal Balance").text, Is.EqualTo(AppRoot.Instance.World.Progress.Crystals.ToString()));
            string worldBefore = File.ReadAllText(WorldPath), profileBefore = File.ReadAllText(ProfilePath);
            yield return Click(FindButton("Companion Nameplate"));yield return Click(FindButton("Monster Growth Tab"));
            Assert.That(Object.FindAnyObjectByType<MonsterCodexView>().IsDetailOpen, Is.True);
            yield return UiAuditRecorder.Capture("home-direct-training-open");
            yield return Click(FindButton("CodexDetailBack"));
            yield return WaitFor(() => !SceneComponent<MonsterCodexView>().IsOpen, "Closing shared growth must finish its card transition.");
            Assert.That(hub.IsSanctuary, Is.False);
            Assert.That(EventSystem.current.currentSelectedGameObject, Is.SameAs(FindButton("Companion Nameplate").gameObject));
            yield return Click(FindButton("HomeButton"));
            Assert.That(hub.IsSanctuary, Is.False);
            Assert.That(AppRoot.Instance.World.Progress.Coins, Is.EqualTo(137));
            Assert.That(AppRoot.Instance.World.Progress.GetMonsterLevel("bramblekin"), Is.EqualTo(40));
            Assert.That(AppRoot.Instance.World.Progress.GetMonsterHp(monster), Is.EqualTo(5));
            Assert.That(File.ReadAllText(ProfilePath), Is.EqualTo(profileBefore));
            yield return CaptureFarmIfRequested("rpg-home-native");
        }

        [UnityTest]
        public IEnumerator TappingHomeMonsterOpensItsSharedCodexViewWithoutChangingProgress()
        {
            File.WriteAllText(WorldPath,"{\"version\":" + WorldSession.CurrentSaveVersion + ",\"storyFlags\":[\"realm-expansion-legacy-cohort\"],\"activeMonsterId\":\"bramblekin\",\"capturedMonsterIds\":[\"bramblekin\"],\"monsterExperience\":[{\"monsterId\":\"bramblekin\",\"experience\":"+MonsterGrowth.ExperienceForLevel(40)+"}]}");
            yield return LoadScene(HomePath);
            var home=SceneComponent<HomeScreen>();var codex=SceneComponent<MonsterCodexView>();
            var monster=Resources.FindObjectsOfTypeAll<MonsterDefinition>().First(item=>item.Id=="bramblekin");
            var portrait=CurrentVisibleUi<Image>("Starter Portrait");var button=portrait.GetComponent<Button>();
            Assert.That(button,Is.Not.Null,"The saved Home artwork must be a direct, pointer-accessible control.");
            Assert.That(Enumerable.Range(0,button.onClick.GetPersistentEventCount()).Any(i=>
                button.onClick.GetPersistentTarget(i)==home&&button.onClick.GetPersistentMethodName(i)==nameof(HomeScreen.OpenActiveMonsterDetails)),Is.True,
                "The portrait must be authored to open the existing shared monster view.");
            Assert.That(portrait.sprite,Is.SameAs(monster.GetFrontForLevel(40)));
            string world=File.ReadAllText(WorldPath),profile=File.ReadAllText(ProfilePath);
            Canvas.ForceUpdateCanvases();
            var rect=portrait.rectTransform;var canvas=portrait.GetComponentInParent<Canvas>();
            var point=RectTransformUtility.WorldToScreenPoint(canvas.worldCamera,rect.TransformPoint(rect.rect.center));
            var hits=new List<RaycastResult>();EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current){position=point},hits);
            Assert.That(hits.Count,Is.GreaterThan(0));
            Assert.That(hits[0].gameObject.GetComponentInParent<Button>(),Is.SameAs(button),"The visible artwork must receive the real pointer tap.");
            yield return Click(button);
            Assert.That(UnityEngine.SceneManagement.SceneManager.GetActiveScene().path,Is.EqualTo(HomePath));
            Assert.That(codex.IsDetailOpen,Is.True);
            Assert.That(FindText("CodexDetailTitle").text,Is.EqualTo(monster.GetFormName(monster.GetEvolutionStage(40))).IgnoreCase);
            Assert.That(home.CollectionView.IsOpen,Is.False);
            Assert.That(Resources.FindObjectsOfTypeAll<MonoBehaviour>().Any(component=>component!=null&&
                component.gameObject.scene==UnityEngine.SceneManagement.SceneManager.GetActiveScene()&&
                component.GetType().FullName=="Aevareth.UI.CompanionTrainingView"),Is.False,
                "The old training screen must not exist in Home.");
            yield return Click(FindButton("CodexDetailBack"));
            yield return WaitFor(() => !codex.IsOpen, "The shared detail must close after its card transition.");
            Assert.That(EventSystem.current.currentSelectedGameObject,Is.SameAs(button.gameObject));
            Assert.That(File.ReadAllText(WorldPath),Is.EqualTo(world));
            Assert.That(File.ReadAllText(ProfilePath),Is.EqualTo(profile));
        }

        [UnityTest]
        public IEnumerator FormerTrainingEntryUsesSharedMonsterDetailsAndReturnsFocus()
        {
            yield return LoadScene(HomePath);
            var home=SceneComponent<HomeScreen>();var view=SceneComponent<MonsterCodexView>();
            var focus=CurrentVisibleUi<Button>("Companion Nameplate");
            EventSystem.current.SetSelectedGameObject(focus.gameObject);
            string world=File.ReadAllText(WorldPath),profile=File.ReadAllText(ProfilePath);
            home.OpenMonsterTraining("flampio");yield return null;
            Assert.That(view.IsDetailOpen,Is.True,"Legacy training entry opens the shared Codex detail directly.");
            var monster=home.MonsterCatalog.Single(item=>item.Id=="flampio");
            Assert.That(FindText("CodexDetailTitle").text,Is.EqualTo(monster.GetFormName(1)).IgnoreCase);
            yield return Click(FindButton("Monster Skills Tab"));
            Assert.That(view.IsDetailOpen,Is.True);
            var visible=view.GetComponentsInChildren<SkillCardPanel>().Where(panel=>panel.name.StartsWith("CodexSkill_")).ToArray();
            var progression = AppRoot.Instance.World.Progress.GetSkillProgression(monster);
            Assert.That(visible.Select(panel => panel.Skill.Id), Is.EqualTo(progression.Select(skill => skill.Id)));
            Assert.That(view.GetComponentsInChildren<Transform>(true).Any(item=>item.name=="Monster Skill Filters"),Is.False);
            yield return Click(FindButton("Monster Growth Tab"));
            Assert.That(view.IsDetailOpen,Is.True);
            yield return Click(FindButton("CodexDetailBack"));
            yield return WaitFor(() => !view.IsOpen, "The shared detail must close after its card transition.");
            Assert.That(EventSystem.current.currentSelectedGameObject,Is.SameAs(focus.gameObject));
            Assert.That(File.ReadAllText(WorldPath),Is.EqualTo(world));
            Assert.That(File.ReadAllText(ProfilePath),Is.EqualTo(profile));
        }

        [UnityTest]
        public IEnumerator HomeCollectionTrainingTapUsesSharedViewAndReturnsToItsRow()
        {
            yield return LoadScene(HomePath);
            var home=SceneComponent<HomeScreen>();var view=SceneComponent<MonsterCodexView>();
            home.OpenCompanions();yield return null;
            var collection=home.CollectionView;
            Assert.That(collection.IsOpen,Is.True);
            var row=FindButton("Companion_flampio",false);
            var train=row.transform.Find("TrainButton")?.GetComponent<Button>();
            Assert.That(train,Is.Not.Null);
            string world=File.ReadAllText(WorldPath),profile=File.ReadAllText(ProfilePath);
            yield return Click(train);
            Assert.That(view.IsDetailOpen,Is.True);
            var monster=home.MonsterCatalog.Single(item=>item.Id=="flampio");
            Assert.That(FindText("CodexDetailTitle").text,Is.EqualTo(monster.GetFormName(1)).IgnoreCase);
            Assert.That(collection.IsOpen,Is.True,"The collection remains the return destination.");
            yield return Click(FindButton("Monster Growth Tab"));
            Assert.That(view.IsDetailOpen,Is.True);
            yield return Click(FindButton("CodexDetailBack"));
            yield return WaitFor(() => !view.IsOpen, "The shared detail must close after its card transition.");Assert.That(collection.IsOpen,Is.True);
            Assert.That(train.interactable,Is.True);
            Assert.That(EventSystem.current.currentSelectedGameObject,Is.SameAs(train.gameObject));
            Assert.That(File.ReadAllText(WorldPath),Is.EqualTo(world));
            Assert.That(File.ReadAllText(ProfilePath),Is.EqualTo(profile));
            home.CloseCompanions();
        }

        [UnityTest]
        public IEnumerator HomeHubSettingsBlockBackgroundTabChangesAndRestoreFocus()
        {
            yield return LoadScene(HomePath);
            var hub = Object.FindAnyObjectByType<HomeHubScreen>();
            var settings=SceneComponent<CommerceHost>();
            Button launch=CurrentVisibleUi<Button>("PresentationSettingsButton");
            yield return Click(launch);
            Assert.That(settings.IsOpen, Is.True);
            Assert.That(CurrentVisibleUi<Text>("Settings Title").text,Is.EqualTo("Settings"));
            yield return UiAuditRecorder.Capture("home-settings-open");
            hub.ShowSanctuary();
            Assert.That(hub.IsSanctuary, Is.False);
            Assert.That(FindButton("Rest_flampio", false).interactable, Is.False);
            yield return Click(CurrentVisibleUi<Button>("Close Settings"));
            Assert.That(EventSystem.current.currentSelectedGameObject, Is.SameAs(launch.gameObject));
            yield return CaptureFarmIfRequested("rpg-sanctuary-native");
        }
    }
}

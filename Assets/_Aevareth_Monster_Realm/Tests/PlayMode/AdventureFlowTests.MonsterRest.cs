using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using Aevareth.Adventure;
using Aevareth.Core;
using Aevareth.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using Object = UnityEngine.Object;

namespace Aevareth.Tests.PlayMode
{
    public sealed partial class AdventureFlowTests
    {
        private static bool AdvanceAutomaticRestBy(TimeSpan duration)
        {
            return RecoveryTestClock.Advance(AppRoot.Instance.World, duration);
        }
        private static void CaptureRestFrame(string name)
        {
            string directory = Environment.GetEnvironmentVariable("AEVARETH_REST_CAPTURE_DIR");
            if (string.IsNullOrEmpty(directory)) return;
            var builder = AppDomain.CurrentDomain.GetAssemblies().Select(assembly => assembly.GetType("Aevareth.Editor.StartupSceneBuilder")).FirstOrDefault(type => type != null);
            if (builder == null) return;
            Directory.CreateDirectory(directory);
            var home = Object.FindAnyObjectByType<HomeScreen>(); var canvas = home.GetComponent<Canvas>();
            builder.GetMethod("RenderPreview", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null,
                new object[] { canvas, canvas.worldCamera, 1080, 1920, Path.Combine(directory, name + ".png"), (Action)(() => home.GetComponent<HomeHubScreen>().ApplyLayout()) });
        }
        [UnityTest] public IEnumerator HomeCardsWakeAutomaticallyAndSaveTheirRecoveredHp()
        {
            File.WriteAllText(WorldPath, "{\"version\":14,\"capturedMonsterIds\":[\"leafkit\",\"aquafin\"],\"equippedMonsterIds\":[\"flampio\",\"leafkit\",\"aquafin\"],\"monsterHealth\":[{\"monsterId\":\"flampio\",\"hp\":0},{\"monsterId\":\"leafkit\",\"hp\":5}]}");
            DateTime now = new DateTime(2026, 10, 23, 0, 0, 0, DateTimeKind.Utc);
            var session = new WorldSession(WorldPath, () => now);
            var root = new GameObject("Rest test AppRoot").AddComponent<AppRoot>();
            typeof(AppRoot).GetField("_world", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(root, session);
            yield return LoadScene(HomePath);
            var cards = Object.FindObjectsByType<MonsterRestCard>();
            Assert.That(cards.Length, Is.EqualTo(3));
            var fainted = cards.Single(card => card.Monster.Id == "flampio");
            Assert.That(fainted.IsSleeping, Is.True);
            Assert.That(fainted.transform.Find("Rest Portrait").GetComponent<Image>().sprite,
                Is.SameAs(fainted.Monster.GetBackForLevel(3)), "Sleeping cards use the authored back-facing form.");
            Assert.That(fainted.transform.Find("Rest Status").GetComponent<Text>().text, Does.Match(@"Lv\. 3 .*\d+:\d{2}"));
            var recoveryCaption = fainted.transform.Find("Rest Status").GetComponent<Text>();
            Assert.That(recoveryCaption.preferredHeight, Is.LessThanOrEqualTo(recoveryCaption.rectTransform.rect.height + 1f), "Keep the recovery clock on the card.");
            Assert.That(fainted.GetComponentsInChildren<Text>(true).Single(t => t.name == "Rest ETA").text, Does.Contain("0 / " + MonsterStats.For(fainted.Monster, 3).MaxHp + " HP"),
                "The fainted first bond gets the returning journey's minimum level and keeps its zero HP.");
            yield return new WaitForSecondsRealtime(.1f);
            Assert.That(Quaternion.Angle(fainted.transform.Find("Rest Portrait").localRotation, Quaternion.identity), Is.GreaterThan(5f));
            CaptureRestFrame("sleeping");
            Assert.That(Object.FindAnyObjectByType<SanctuaryScreen>(), Is.Null);
            var sleepButton = CurrentVisibleUi<Button>("Home Sleep Toggle");
            Assert.That(sleepButton.interactable, Is.False);
            Assert.That(sleepButton.transform.Find("Sleep Action").GetComponent<Text>().text, Is.EqualTo("Recovering"));
            var home = SceneComponent<HomeScreen>();
            home.OpenActiveMonsterDetails();
            var codex = SceneComponent<MonsterCodexView>();
            const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
            var partyAction = (Button)typeof(MonsterCodexView).GetField("_partyToggle", fields).GetValue(codex);
            var wake = (Button)typeof(MonsterCodexView).GetField("_wakeDetail", fields).GetValue(codex);
            var stats = (Text)typeof(MonsterCodexView).GetField("_stats", fields).GetValue(codex);
            var hpValue = (Text)typeof(MonsterCodexView).GetField("_monsterHpValue", fields).GetValue(codex);
            var hpFill = (RectTransform)typeof(MonsterCodexView).GetField("_monsterHpFill", fields).GetValue(codex);
            int maximum = session.Progress.GetMonsterStats(fainted.Monster).MaxHp;
            Assert.That(codex.IsDetailOpen, Is.True);
            Assert.That(partyAction.interactable, Is.True, "Faint recovery does not prevent returning an equipped companion to reserves.");
            Assert.That(wake.gameObject.activeInHierarchy, Is.True);
            Assert.That(wake.interactable, Is.False, "Faint recovery stays locked until HP and skills are restored.");
            Assert.That(stats.text, Does.Contain("Sleeping"));
            Assert.That(hpValue.text, Is.EqualTo("0 / " + maximum));

            now = now.AddMinutes(1);
            yield return WaitFor(() => hpFill.anchorMax.x > 0f, "Open Codex details show partial recovery.", 5f);
            Assert.That(hpValue.text, Is.EqualTo(session.Progress.GetMonsterHp(fainted.Monster) + " / " + maximum));
            Assert.That(wake.gameObject.activeInHierarchy, Is.True);
            Assert.That(wake.interactable, Is.False);

            now = now.AddMinutes(20);
            yield return WaitFor(() => !session.IsMonsterSleeping(fainted.Monster) && !stats.text.Contains("Sleeping"),
                "The app timer wakes the companion and updates the open details.", 5f);
            Assert.That(partyAction.interactable, Is.True);
            Assert.That(stats.text, Does.Not.Contain("Sleeping"));
            Assert.That(hpValue.text, Is.EqualTo(maximum + " / " + maximum));
            Assert.That(hpFill.anchorMax.x, Is.EqualTo(1f));
            codex.Close();
            yield return WaitFor(() => !fainted.IsSleeping && !fainted.transform.Find("Sleep Zzz").GetComponent<Text>().enabled,
                "The resting card automatically ends its sleep animation.", 5f);
            Assert.That(fainted.IsSleeping, Is.False);
            Assert.That(fainted.transform.Find("Rest Portrait").GetComponent<Image>().sprite,
                Is.SameAs(fainted.Monster.GetFrontForLevel(3)), "Waking restores the authored front-facing form.");
            Assert.That(fainted.transform.Find("Rest Status").GetComponent<Text>().text, Does.Contain("Ready").And.Contain("Lv. 3"));
            Assert.That(fainted.transform.Find("Sleep Zzz").GetComponent<Text>().enabled, Is.False);
            CaptureRestFrame("ready");
            var reloaded = new WorldSession(WorldPath, () => now);
            Assert.That(reloaded.Progress.GetMonsterHp(fainted.Monster), Is.EqualTo(reloaded.Progress.GetMonsterStats(fainted.Monster).MaxHp));
            yield return CaptureFarmIfRequested("automatic-monster-rest-ready");
        }

        [UnityTest] public IEnumerator InlineCardsBlockInputDuringGrowthAndRestoreItImmediately()
        {
            yield return LoadScene(HomePath);
            var card = Object.FindAnyObjectByType<MonsterRestCard>(); Assert.That(card, Is.Not.Null);
            var home = Object.FindAnyObjectByType<HomeScreen>();
            AssertRetiredUiUnavailable("CompanionsButton");yield return Click(CurrentVisibleUi<Button>("Companion Nameplate"));
            Assert.That(card.GetComponent<Button>().interactable, Is.False);
            SceneComponent<MonsterCodexView>().Close();
            Assert.That(card.GetComponent<Button>().interactable, Is.True);
            Assert.That(FindObject("Monster Collection").GetComponent<ScrollRect>().enabled, Is.True);
        }
        [UnityTest] public IEnumerator InlineCardDirectionalNavigationReachesCurrentHeaderPortraitAndLowerHomeControls()
        {
            _keyboard=InputSystem.AddDevice<Keyboard>();yield return LoadScene(HomePath);AssertRetiredUiUnavailable("CompanionsButton");
            var card=CurrentHomeCard("flampio");var home=SceneComponent<HomeScreen>();var header=home.CollectionUpperButton;Assert.That(header,Is.Not.Null);Assert.That(header.isActiveAndEnabled&&header.IsInteractable(),Is.True);
            EventSystem.current.SetSelectedGameObject(card.gameObject);yield return PressCollectionKey(Key.UpArrow);
            Assert.That(EventSystem.current.currentSelectedGameObject,Is.SameAs(header.gameObject),"Inline collection Up reaches the current visible header action after the old Edit button was retired.");
            EventSystem.current.SetSelectedGameObject(card.gameObject);yield return PressCollectionKey(Key.DownArrow);
            Assert.That(EventSystem.current.currentSelectedGameObject,Is.SameAs(card.DetailsButton.gameObject));
            yield return PressCollectionKey(Key.DownArrow);Assert.That(EventSystem.current.currentSelectedGameObject,Is.SameAs(home.CollectionLowerButton.gameObject));
        }
    }
}

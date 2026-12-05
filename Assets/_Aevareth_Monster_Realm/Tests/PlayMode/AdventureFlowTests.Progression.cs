using System;
using System.Collections;
using System.IO;
using System.Linq;
using Aevareth.Adventure;
using Aevareth.Core;
using Aevareth.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Aevareth.Tests.PlayMode
{
    public sealed partial class AdventureFlowTests
    {
        private const string SkillChoiceCompanionId = "emberlyn";
        private const string LevelFortySkillId = "fire-cinderstorm-nova";

        private IEnumerator OpenProgressionBattle()
        {
            yield return LoadScene(MapPath);
            AppRoot.Instance.World.ExplorationContent = true;
            var map = WorldMaps().Single(world => world.Id == "verdant-reach");
            var habitat = map.Nodes.First(node => node.Trigger == NodeTrigger.Wild && !node.RequiresCapture);
            yield return OpenFixtureBattle(map, habitat);
        }

        private void SeedEvolutionBattle() => File.WriteAllText(WorldPath,
            "{\"version\":" + WorldSession.CurrentSaveVersion + ",\"storyFlags\":[\"realm-expansion-legacy-cohort\"],\"monsterExperience\":[{\"monsterId\":\"flampio\",\"experience\":"+
            (MonsterGrowth.ExperienceForLevel(GameBalance.Current.EvolutionThree)-1)+"}]}");

        [UnityTest]
        public IEnumerator CommittedProgressionAnimatesEvolutionWithoutChangingSavedRewards()
        {
            SeedEvolutionBattle();
            yield return OpenProgressionBattle();
            WorldSession session=AppRoot.Instance.World;
            int before=session.Progress.GetMonsterExperience("flampio");
            var battle = CurrentBattleScreen().State;
            int reward = MonsterGrowth.RewardExperience(battle.EnemyLevel, false, false, battle.PlayerLevel, battle.DifficultyTier);
            yield return WinCurrentBattle();
            var view=SceneComponent<ProgressionSequenceController>();
            Assert.That(session.LastBattleProgression,Has.Count.EqualTo(1));
            var record=session.LastBattleProgression[0];
            Assert.That(record.MonsterId,Is.EqualTo("flampio"));
            Assert.That(record.EarnedExperience,Is.EqualTo(reward));
            Assert.That(record.AfterExperience,Is.EqualTo(before+reward));
            string beforeEvolution = File.ReadAllText(WorldPath);
            Assert.That(view.Phase,Is.EqualTo(ProgressionPhase.Experience));
            var floating=FindText("ProgressionFloatingExp");
            Assert.That(floating.text,Does.Contain("+"+reward+" EXP"));
            Assert.That(floating.rectTransform.anchoredPosition.x,Is.EqualTo(754).Within(1));
            Assert.That(floating.rectTransform.anchoredPosition.y,Is.InRange(1190f,1256f));
            yield return CaptureProgression("progression-experience-native.png");
            yield return WaitFor(()=>view.Phase==ProgressionPhase.Evolution,"Produced-form evolution must follow the level notice.");
            var beforeArt = FindImage("Result Monster Art");
            var afterArt = FindImage("Result Evolution Art");
            // Any frame of the cross-fade around the reveal shows both forms; a slow batch frame must not miss it.
            yield return WaitFor(() => view.Phase == ProgressionPhase.Evolution &&
                view.CelebrationProgress >= view.EvolutionRevealMoment - .15f &&
                beforeArt.color.a > 0f && afterArt.color.a > 0f, "The live result card must show both forms at the reveal.");
            Assert.That(view.Phase, Is.EqualTo(ProgressionPhase.Evolution));
            Assert.That(view.IsModalVisible, Is.False, "Battle evolution plays inside the Victory card, not a separate modal.");
            Assert.That(FindObject("Battle Result Card").activeInHierarchy, Is.True, "The Victory card stays open throughout.");
            Assert.That(FindButton("BattleReturnButton", false).interactable, Is.False, "Continue waits for every progression event.");
            Assert.That(FindText("Result Monster Name").text, Is.EqualTo(record.GetFormName(record.Evolutions[0].BeforeStage)));
            var evolution = record.Evolutions[0];
            var defence = FindText("Result Stat Value Defence");
            var monster = battle.PlayerMonster;
            var training = session.Progress.GetAllocation(monster.Id);
            int displayedLevel = view.DisplayedLevel;
            int defenceBefore = MonsterStats.For(monster, displayedLevel, training, evolution.BeforeStage).Defence;
            int defenceAfter = MonsterStats.For(monster, displayedLevel, training, evolution.Stage).Defence;
            Assert.That(defenceAfter, Is.GreaterThan(defenceBefore));
            Assert.That(defence.text, Is.EqualTo(defenceBefore.ToString()), "The old form retains its stats during the reveal.");
            Assert.That(beforeArt.sprite, Is.SameAs(evolution.BeforePortrait));
            Assert.That(afterArt.sprite, Is.SameAs(record.Evolutions[0].AfterPortrait));
            Assert.That(FindObject("Result Progression Effect").activeInHierarchy, Is.True);
            Assert.That(File.ReadAllText(WorldPath), Is.EqualTo(beforeEvolution), "Playing the reveal must preserve the committed battle rewards.");
            yield return CaptureProgression("progression-transform-native.png");
            yield return WaitFor(()=>view.Phase==ProgressionPhase.EvolutionComplete,"Evolution must reveal the final produced sprite and offer Continue.");
            Assert.That(view.DisplayedStage,Is.EqualTo(3));
            Assert.That(view.DisplayedLevel, Is.EqualTo(displayedLevel));
            Assert.That(defence.text, Is.EqualTo(defenceAfter.ToString()), "Form defence updates when the evolved portrait is displayed.");
            Assert.That(FindText("Result Monster Name").text, Is.EqualTo(record.GetFormName(view.DisplayedStage)));
            Assert.That(session.Progress.GetAllocation("flampio").Total,Is.Zero);
            string saved = File.ReadAllText(WorldPath);
            yield return CaptureProgression("progression-evolved-native.png");
            yield return WaitFor(()=>view.Phase==ProgressionPhase.Summary||view.IsAwaitingSkillContinue,
                "The result card must finish the evolution automatically before any unlock card.");
            if (view.IsAwaitingSkillContinue)
            {
                Assert.That(FindButton("BattleReturnButton", false).interactable, Is.False);
                yield return Click(FindButton("Progression Skill Continue"));
            }
            yield return WaitFor(()=>view.Phase==ProgressionPhase.Summary,"Confirming the last event finishes the queue.");
            Assert.That(FindButton("BattleReturnButton").interactable, Is.True, "Continue is offered once every event finished.");
            Assert.That(File.ReadAllText(WorldPath),Is.EqualTo(saved));
            Assert.That(new WorldSession(WorldPath).HasPendingProgression, Is.False);
            Assert.That(view.DisplayedExperience,Is.EqualTo(before+reward));
            int committedExperience=session.Progress.GetMonsterExperience("flampio"),committedCoins=session.Progress.Coins;
            Assert.That(session.ResolveBattle(CurrentBattleScreen().State),Is.True,"Acknowledging an existing committed receipt is idempotent success.");
            Assert.That(session.Progress.GetMonsterExperience("flampio"),Is.EqualTo(committedExperience),"Replayed acknowledgement must not grant another EXP reward.");
            Assert.That(session.Progress.Coins,Is.EqualTo(committedCoins),"Replayed acknowledgement must not grant coins again.");
            Assert.That(File.ReadAllText(WorldPath),Is.EqualTo(saved));
            Assert.That(new WorldSession(WorldPath).Progress.GetMonsterExperience("flampio"),Is.EqualTo(committedExperience));
            yield return ReturnFromBattle();
            yield return WaitForScene(MapPath);
            Assert.That(AppRoot.Instance.World.Progress.GetMonsterExperience("flampio"),Is.EqualTo(before+reward));
        }

        [UnityTest, NUnit.Framework.Timeout(600000)]
        public IEnumerator SkippedBattleUnlockCostsOneItemWhenLearnedInTheHomeCodex()
        {
            yield return OpenFullSkillChoiceBattle();
            var session = AppRoot.Instance.World;
            var companion = ActiveDefinition();
            var view = SceneComponent<ProgressionSequenceController>();
            string[] equipped = EquippedSkillIds(session, companion);
            int earnedExperience = session.Progress.GetMonsterExperience(companion.Id);
            int earnedCoins = session.Progress.Coins;
            yield return Click(FindButton("Progression Skip Skill"));

            var skipped = new WorldSession(WorldPath);
            Assert.That(skipped.HasPendingProgression, Is.False);
            Assert.That(skipped.Progress.GetKnownSkillIds(companion), Does.Contain(LevelFortySkillId));
            Assert.That(EquippedSkillIds(skipped, companion), Is.EqualTo(equipped));
            Assert.That(skipped.Progress.GetItemCount(ItemIds.LearnSkillItem), Is.EqualTo(1));
            Assert.That(skipped.TryResolveSkillUnlock(companion.Id, LevelFortySkillId, 0, equipped[0], "flampio", new[] { companion }), Is.False);
            yield return WaitFor(() => view.IsAwaitingSkillContinue, "Skipping a slot settles the card, which waits for Continue.");
            Assert.That(FindText("Progression Choice Status").text, Does.Contain("Skill Memory Tome"));
            yield return new WaitForSecondsRealtime(.5f);
            Assert.That(view.IsAwaitingSkillContinue, Is.True, "The unlock card is never dismissed automatically.");
            yield return Click(FindButton("Progression Skill Continue"));
            yield return WaitFor(() => view.Phase == ProgressionPhase.Summary, "Continue must finish the committed progression.");
            Assert.That(view.DisplayedStage, Is.EqualTo(3));

            yield return LoadScene(HomePath);
            yield return Click(FindButton("Companion Nameplate"));
            yield return Click(FindButton("Monster Skills Tab"));
            string beforeLearning = File.ReadAllText(WorldPath);
            yield return ClickCodexSkillAndSlot(LevelFortySkillId, 1);
            Assert.That(File.ReadAllText(WorldPath), Is.EqualTo(beforeLearning), "Inspecting the skill and choosing a slot are read-only.");
            Assert.That(FindText("Skill Learning Cost").text, Does.Contain("Skill Memory Tome"));
            yield return Click(FindButton("Cancel Skill Learning"));
            Assert.That(File.ReadAllText(WorldPath), Is.EqualTo(beforeLearning));
            yield return ClickCodexSkillAndSlot(LevelFortySkillId, 1);
            yield return ConfirmCodexSkill();

            var learned = new WorldSession(WorldPath);
            Assert.That(learned.Progress.GetKnownSkillIds(companion), Does.Contain(equipped[0]), "The displaced move remains unlocked.");
            equipped[0] = LevelFortySkillId;
            Assert.That(EquippedSkillIds(learned, companion), Is.EqualTo(equipped));
            Assert.That(learned.Progress.GetKnownSkillIds(companion), Does.Contain(LevelFortySkillId));
            Assert.That(learned.Progress.GetItemCount(ItemIds.LearnSkillItem), Is.Zero);
            Assert.That(learned.Progress.GetMonsterExperience(companion.Id), Is.EqualTo(earnedExperience));
            Assert.That(learned.Progress.Coins, Is.EqualTo(earnedCoins));
        }

        [UnityTest, NUnit.Framework.Timeout(600000)]
        public IEnumerator BattleSkillChoiceReplacesOnlyTheChosenSlotForFreeAndKeepsTheEvolution()
        {
            yield return OpenFullSkillChoiceBattle();
            var session = AppRoot.Instance.World;
            var companion = ActiveDefinition();
            var battle = CurrentBattleScreen().State;
            var view = SceneComponent<ProgressionSequenceController>();
            string[] expected = EquippedSkillIds(session, companion);
            expected[2] = LevelFortySkillId;
            int experience = session.Progress.GetMonsterExperience(companion.Id), coins = session.Progress.Coins;
            yield return Click(FindButton("Progression Skill Slot 3"));
            yield return WaitFor(() => view.IsAwaitingSkillContinue, "The chosen slot is equipped and the card waits.");
            Assert.That(FindText("Progression Choice Status").text, Does.Contain("slot 3"));
            Assert.That(session.Progress.GetEquippedSkills(companion)[2].Id, Is.EqualTo(LevelFortySkillId));
            yield return Click(FindButton("Progression Skill Continue"));
            yield return WaitFor(() => view.Phase == ProgressionPhase.Summary, "The evolved form must reach the result summary.");
            Assert.That(view.DisplayedStage, Is.EqualTo(3));

            string saved = File.ReadAllText(WorldPath);
            Assert.That(session.ResolveBattle(battle), Is.True);
            Assert.That(File.ReadAllText(WorldPath), Is.EqualTo(saved), "Replaying the victory receipt must preserve the resolved choice and rewards.");
            var reopened = new WorldSession(WorldPath);
            Assert.That(reopened.HasPendingProgression, Is.False);
            Assert.That(EquippedSkillIds(reopened, companion), Is.EqualTo(expected));
            Assert.That(reopened.Progress.GetItemCount(ItemIds.LearnSkillItem), Is.EqualTo(1));
            Assert.That(reopened.Progress.GetMonsterExperience(companion.Id), Is.EqualTo(experience));
            Assert.That(reopened.Progress.Coins, Is.EqualTo(coins));
        }

        [UnityTest, NUnit.Framework.Timeout(600000)]
        public IEnumerator SkippingTheEvolutionSavesTheSameFormAndStillWaitsForAFullLoadoutChoice()
        {
            SeedFullSkillChoiceBattle();
            yield return OpenProgressionBattle();
            var session = AppRoot.Instance.World;
            var companion = ActiveDefinition();
            string[] original = EquippedSkillIds(session, companion);
            yield return WinCurrentBattle();
            int experience = session.Progress.GetMonsterExperience(companion.Id), coins = session.Progress.Coins;
            var view = SceneComponent<ProgressionSequenceController>();
            yield return WaitFor(() => view.Phase == ProgressionPhase.Evolution, "The level 40 evolution must begin.");
            var skip = FindButton("ProgressionAdvance");
            Assert.That(skip.isActiveAndEnabled && skip.IsInteractable(), Is.True, "Skip must be offered once the evolution begins.");
            yield return Click(skip);
            yield return WaitFor(() => view.Phase == ProgressionPhase.SkillChoice, "Skip must still stop at the explicit slot choice.");
            Assert.That(view.DisplayedStage, Is.EqualTo(3));
            var saved = new WorldSession(WorldPath);
            Assert.That(saved.HasPendingEvolution(companion.Id, 3), Is.False, "Skipping records the evolution exactly like watching it.");
            Assert.That(saved.HasRevealedSkillUnlock(companion.Id, LevelFortySkillId), Is.True);
            Assert.That(EquippedSkillIds(saved, companion), Is.EqualTo(original), "Skip never chooses a slot for the player.");
            yield return Click(FindButton("Progression Skip Skill"));
            yield return WaitFor(() => view.IsAwaitingSkillContinue, "Skip never dismisses the unlock card.");
            yield return Click(FindButton("Progression Skill Continue"));
            yield return WaitFor(() => view.Phase == ProgressionPhase.Summary, "The skipped sequence must reach the result summary.");
            var settled = new WorldSession(WorldPath);
            Assert.That(settled.HasPendingProgression, Is.False);
            Assert.That(settled.Progress.GetKnownSkillIds(companion), Does.Contain(LevelFortySkillId));
            Assert.That(settled.Progress.GetMonsterExperience(companion.Id), Is.EqualTo(experience));
            Assert.That(settled.Progress.Coins, Is.EqualTo(coins));
            Assert.That(settled.Progress.GetItemCount(ItemIds.LearnSkillItem), Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator HomeResumesAnOpenSkillChoiceAfterReloadWithoutReplayingEvolution()
        {
            yield return OpenFullSkillChoiceBattle();
            var monster = ActiveDefinition();
            var session = AppRoot.Instance.World;
            int experience = session.Progress.GetMonsterExperience(monster.Id), coins = session.Progress.Coins;
            string[] original = EquippedSkillIds(session, monster);
            Assert.That(new WorldSession(WorldPath).HasPendingEvolution(monster.Id, 3), Is.False);

            yield return DestroyAppRoots();
            yield return LoadScene(HomePath);
            var controller = SceneComponent<ProgressionSequenceController>();
            yield return WaitFor(() =>
            {
                Assert.That(controller.Phase, Is.Not.EqualTo(ProgressionPhase.Evolution).And.Not.EqualTo(ProgressionPhase.SkillUnlocked));
                return controller.Phase == ProgressionPhase.SkillChoice;
            }, "Only the open choice should resume at Home.");
            Assert.That(controller.DisplayedStage, Is.EqualTo(3));
            yield return Click(FindButton("Progression Skip Skill"));
            yield return WaitFor(() => controller.IsAwaitingSkillContinue, "The settled choice waits for Continue.");
            yield return Click(FindButton("Progression Skill Continue"));
            yield return WaitFor(() => !controller.gameObject.activeSelf, "Home should reopen after settling the saved choice.");

            var restored = new WorldSession(WorldPath);
            Assert.That(restored.HasPendingProgression, Is.False);
            Assert.That(restored.Progress.GetMonsterExperience(monster.Id), Is.EqualTo(experience));
            Assert.That(restored.Progress.Coins, Is.EqualTo(coins));
            Assert.That(EquippedSkillIds(restored, monster), Is.EqualTo(original));
            Assert.That(restored.Progress.GetKnownSkillIds(monster), Does.Contain(LevelFortySkillId));
        }

        private void SeedFullSkillChoiceBattle() =>
            File.WriteAllText(WorldPath, "{\"version\":" + WorldSession.CurrentSaveVersion + ",\"storyFlags\":[\"realm-expansion-legacy-cohort\"],\"activeMonsterId\":\"" + SkillChoiceCompanionId +
                "\",\"capturedMonsterIds\":[\"" + SkillChoiceCompanionId + "\"],\"equippedMonsterIds\":[\"" + SkillChoiceCompanionId +
                "\"],\"inventory\":[{\"itemId\":\"" + ItemIds.LearnSkillItem + "\",\"count\":1}],\"monsterExperience\":[{\"monsterId\":\"" +
                SkillChoiceCompanionId + "\",\"experience\":" + (MonsterGrowth.ExperienceForLevel(40) - 1) + "}]," +
                "\"monsterForms\":[{\"monsterId\":\"" + SkillChoiceCompanionId + "\",\"stage\":2,\"level\":39}]}");

        private IEnumerator OpenFullSkillChoiceBattle()
        {
            SeedFullSkillChoiceBattle();
            yield return OpenProgressionBattle();
            var session = AppRoot.Instance.World;
            var companion = ActiveDefinition();
            Assert.That(companion.Id, Is.EqualTo(SkillChoiceCompanionId));
            Assert.That(CurrentBattleScreen().State.PlayerMonster.Id, Is.EqualTo(companion.Id));
            Assert.That(SkillLearning.UnlockLevel(companion, BattleSkills.Find(LevelFortySkillId)), Is.EqualTo(40));
            string[] original = EquippedSkillIds(session, companion);
            Assert.That(original.All(id => !string.IsNullOrEmpty(id)), Is.True, "The fixture must start with all four slots filled.");
            yield return WinCurrentBattle();
            var view = SceneComponent<ProgressionSequenceController>();
            yield return WaitFor(() => view.Phase == ProgressionPhase.Evolution, "The same level unlock must reveal the evolved form first.");
            Assert.That(view.DisplayedPortrait, Is.SameAs(companion.GetFrontForStage(2)));
            yield return WaitFor(() => view.Phase == ProgressionPhase.SkillChoice, "A new unlock in a full loadout must wait for an explicit choice.");
            Assert.That(view.DisplayedStage, Is.EqualTo(3));
            Assert.That(EquippedSkillIds(session, companion), Is.EqualTo(original));
            Assert.That(session.GetPendingSkillUnlockSlot(companion.Id, LevelFortySkillId), Is.EqualTo(-1));
            Assert.That(new WorldSession(WorldPath).HasRevealedSkillUnlock(companion.Id, LevelFortySkillId), Is.True,
                "The revealed choice must survive a restart before clicking Skip or a slot.");
            Assert.That(session.Progress.GetItemCount(ItemIds.LearnSkillItem), Is.EqualTo(1));
        }

        private static string[] EquippedSkillIds(WorldSession session, MonsterDefinition companion) =>
            session.Progress.GetEquippedSkills(companion).Select(skill => skill?.Id).ToArray();

        private IEnumerator ClickCodexSkillAndSlot(string skillId, int slot)
        {
            // Authored cards keep their builder names while showing the selected companion's learnset in order,
            // so find the card by the skill it currently displays.
            var skill = SceneComponent<MonsterCodexView>().GetComponentsInChildren<SkillCardPanel>()
                .Single(panel => panel.name.StartsWith("CodexSkill_", StringComparison.Ordinal) && panel.Skill?.Id == skillId)
                .GetComponent<Button>();
            Assert.That(skill, Is.Not.Null, "The Codex Skills tab must show " + skillId + ".");
            EventSystem.current.SetSelectedGameObject(skill.gameObject);
            yield return null;
            yield return null;
            yield return Click(skill);
            var target = FindButton("Codex Equipped Slot " + slot);
            EventSystem.current.SetSelectedGameObject(target.gameObject);
            yield return null;
            yield return null;
            yield return Click(target);
        }

        private IEnumerator ConfirmCodexSkill()
        {
            Button confirm = Resources.FindObjectsOfTypeAll<Button>().Single(button => button.name == "Confirm Skill Learning" &&
                button.isActiveAndEnabled && button.gameObject.scene == SceneManager.GetActiveScene());
            yield return Click(confirm);
        }

        [UnityTest]
        public IEnumerator DisablingTheBattleOwnerStopsProgressionAndResumesAnUnfinishedEvolution()
        {
            SeedEvolutionBattle();
            yield return OpenProgressionBattle();
            yield return WinCurrentBattle();
            var view=SceneComponent<ProgressionSequenceController>();
            yield return WaitFor(()=>view.Phase==ProgressionPhase.Evolution,"Evolution should be interruptible.");
            string saved=File.ReadAllText(WorldPath);
            BattleScreen owner=CurrentBattleScreen();owner.enabled=false;
            yield return null;
            Assert.That(view.IsPlaying,Is.False,"Disabling its owner must stop the presentation.");
            owner.enabled=true;
            yield return WaitFor(() => view.Phase == ProgressionPhase.Evolution, "The unfinished evolution should resume on reopening.");
            Assert.That(File.ReadAllText(WorldPath),Is.EqualTo(saved));
            yield return WaitFor(() => view.Phase == ProgressionPhase.Summary, "The resumed evolution should finish.");
            Assert.That(view.Phase,Is.EqualTo(ProgressionPhase.Summary));
            Assert.That(view.DisplayedStage,Is.EqualTo(3));
            Assert.That(new WorldSession(WorldPath).HasPendingProgression, Is.False);
        }

        [UnityTest]
        public IEnumerator ContinuingCompletedEvolutionRestoresReturnFocusWithoutAnotherReward()
        {
            SeedEvolutionBattle();
            yield return OpenProgressionBattle();
            yield return WinCurrentBattle();
            var view=SceneComponent<ProgressionSequenceController>();
            yield return WaitFor(()=>view.Phase==ProgressionPhase.EvolutionComplete,"The evolved form needs a Continue action.");
            var advance = FindButton("ProgressionAdvance");
            Assert.That(EventSystem.current.currentSelectedGameObject, Is.SameAs(advance.gameObject));
            string saved=File.ReadAllText(WorldPath);
            Assert.That(advance.transform.IsChildOf(FindObject("Battle Result Card").transform), Is.True,
                "Battle's Skip/Next control belongs to the Victory card.");
            yield return Click(advance);
            yield return WaitFor(() => view.Phase == ProgressionPhase.Summary || view.IsAwaitingSkillContinue,
                "The evolution confirmation continues the queue.");
            if (view.IsAwaitingSkillContinue) yield return Click(FindButton("Progression Skill Continue"));
            yield return WaitFor(() => view.Phase == ProgressionPhase.Summary && FindButton("BattleReturnButton", false).interactable,
                "The evolution confirmation should return control to the victory result.");
            Assert.That(EventSystem.current.currentSelectedGameObject,Is.SameAs(FindButton("BattleReturnButton").gameObject));
            Assert.That(File.ReadAllText(WorldPath),Is.EqualTo(saved));
        }

        [UnityTest, NUnit.Framework.Timeout(600000)]
        public IEnumerator AProgressionQueueProcessesTwoEvolutionsSequentiallyWithoutAwardingPreviewExp()
        {
            yield return OpenProgressionBattle();
            var view=SceneComponent<ProgressionSequenceController>();
            view.transform.parent.gameObject.SetActive(true);
            var first=ActiveDefinition();
            var second=Resources.FindObjectsOfTypeAll<MonsterDefinition>().First(monster=>monster.Id=="aquafin");
            int evolutionThreshold = MonsterGrowth.ExperienceForLevel(GameBalance.Current.EvolutionTwo);
            var records = new[] { MonsterProgressionRecord.Preview(first, 0, MonsterGrowth.ExperienceForLevel(GameBalance.Current.EvolutionThree + 1) + 17),
                MonsterProgressionRecord.Preview(second, evolutionThreshold - 20, evolutionThreshold + 20) };
            string saved=File.ReadAllText(WorldPath);
            Assert.That(records[0].Evolutions.Count, Is.GreaterThanOrEqualTo(2), "The first fighter evolves twice in a row.");
            view.Present(records,true);
            // Record every phase per fighter, confirming each finished evolution and each settled unlock card.
            var seen = new[] { new System.Collections.Generic.List<ProgressionPhase>(), new System.Collections.Generic.List<ProgressionPhase>() };
            var stages = new System.Collections.Generic.List<int>();
            var previous = view.Phase;
            int skillCards = 0;
            float deadline = Time.realtimeSinceStartup + 90f;
            string Trace() => "fighter 1: " + string.Join(",", seen[0]) + " | fighter 2: " + string.Join(",", seen[1]) +
                " | stages " + string.Join(",", stages) + " | cards " + skillCards + " | now " + view.Phase + "@" + view.CurrentIndex;
            while (view.Phase != ProgressionPhase.Summary && Time.realtimeSinceStartup < deadline)
            {
                var phase = view.Phase;
                var list = seen[Mathf.Clamp(view.CurrentIndex, 0, 1)];
                if (list.Count == 0 || list[list.Count - 1] != phase) list.Add(phase);
                Assert.That(view.ParticipantCount, Is.EqualTo(2));
                if (phase == ProgressionPhase.Evolution) Assert.That(view.IsModalVisible, Is.False, "Evolution plays in the Victory card.");
                if (phase == ProgressionPhase.EvolutionComplete && previous != ProgressionPhase.EvolutionComplete) stages.Add(view.DisplayedStage);
                previous = phase;
                var advance = FindButton("ProgressionAdvance", false);
                if (phase == ProgressionPhase.EvolutionComplete && advance.isActiveAndEnabled && advance.IsInteractable())
                    yield return Click(advance);
                else if (view.IsAwaitingSkillContinue)
                {
                    skillCards++;
                    yield return Click(FindButton("Progression Skill Continue"));
                    yield return WaitFor(() => !view.IsAwaitingSkillContinue || view.Phase != ProgressionPhase.SkillLearned ||
                        Time.realtimeSinceStartup >= deadline, "A Continue click confirms the settled card. " + Trace(), 5f);
                }
                else yield return null;
            }
            Assert.That(view.Phase, Is.EqualTo(ProgressionPhase.Summary), "The complete participant queue should finish. " + Trace());
            Assert.That(stages, Is.EqualTo(records.SelectMany(record => record.Evolutions.Select(step => step.Stage)).ToArray()),
                "Every earned produced form evolves once, in participant order.");
            Assert.That(skillCards, Is.EqualTo(records.Sum(record => record.NewSkills.Count)), "Every unlock opens exactly one card.");
            for (int i = 0; i < 2; i++)
            {
                var phases = seen[i];
                string trace = string.Join(",", phases);
                int lastGrowth = phases.FindLastIndex(phase => phase == ProgressionPhase.Experience || phase == ProgressionPhase.LevelUp);
                int firstEvolution = phases.FindIndex(phase => phase == ProgressionPhase.Evolution);
                int lastEvolution = phases.FindLastIndex(phase => phase == ProgressionPhase.Evolution || phase == ProgressionPhase.EvolutionComplete);
                int firstSkill = phases.FindIndex(ProgressionSequenceController.IsSkillPhase);
                if (firstEvolution >= 0) Assert.That(lastGrowth, Is.LessThan(firstEvolution), "EXP and level-ups finish before evolution: " + trace);
                if (firstSkill >= 0) Assert.That(lastEvolution, Is.LessThan(firstSkill), "Evolution finishes before any unlock: " + trace);
            }
            Assert.That(view.CurrentIndex,Is.EqualTo(1));
            Assert.That(FindText("ProgressionParticipants").text,Does.Contain(first.DisplayName));
            Assert.That(FindText("ProgressionParticipants").text,Does.Contain(second.DisplayName));
            Assert.That(File.ReadAllText(WorldPath),Is.EqualTo(saved),"A presentation queue must never grant EXP.");
        }
        private static IEnumerator CaptureProgression(string name)
        {
            string directory=Environment.GetEnvironmentVariable("AEVARETH_PROGRESSION_CAPTURE_DIR");
            if(string.IsNullOrEmpty(directory)) yield break;
            Directory.CreateDirectory(directory);
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(directory,name));
            yield return null;
        }
    }
}

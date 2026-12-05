using System;
using System.Collections;
using System.IO;
using System.Linq;
using Aevareth.Adventure;
using Aevareth.Core;
using Aevareth.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace Aevareth.Tests.PlayMode
{
    public sealed partial class AdventureFlowTests
    {
        [UnityTest]
        public IEnumerator ResultQueueDisplaysAndAllocatesToEachParticipatingMonster()
        {
            File.WriteAllText(WorldPath,"{\"version\":" + WorldSession.CurrentSaveVersion + ",\"skillSeed\":17,\"storyFlags\":[\"campaign-legacy-access:clearpane-terraces\"],\"activeMonsterId\":\"flampio\","+
                "\"capturedMonsterIds\":[\"leafkit\"],\"equippedMonsterIds\":[\"flampio\",\"leafkit\"],"+
                "\"monsterExperience\":[{\"monsterId\":\"flampio\",\"experience\":"+MonsterGrowth.ExperienceForLevel(80)+"},"+
                "{\"monsterId\":\"leafkit\",\"experience\":"+MonsterGrowth.ExperienceForLevel(40)+"}],"+
                "\"statAllocations\":[{\"monsterId\":\"flampio\",\"offence\":40,\"defence\":15,\"hp\":20},"+
                "{\"monsterId\":\"leafkit\",\"defence\":15,\"hp\":15}]}");
            yield return LoadScene(MapPath);
            var map=WorldMaps().Single(candidate=>candidate.Id=="clearpane-terraces");
            yield return OpenFixtureBattle(map, PilotNode(map, "gameplay-trainer-003", NodeTrigger.Trainer),
                requireRegisteredCourse: true, battleSeed: 17);
            var screen=CurrentBattleScreen();var battle=screen.State;var session=AppRoot.Instance.World;
            for(int i=0;i<8&&battle.ActiveEnemyIndex==0&&!battle.IsOver;i++)
            {
                yield return Click(FindButton("BattleMoveButton"+HighestDamageSampleSkill(battle)));
                yield return WaitForPartyUiAction("lead attack");
            }
            Assert.That(battle.ActiveEnemyIndex,Is.EqualTo(1));
            yield return Click(FindButton("BattleSwitchButton"));
            yield return Click(FindButton("Party Slot 2"));
            yield return WaitForPartyUiAction("switch to Leafkit");
            Assert.That(battle.PlayerMonster.Id,Is.EqualTo("leafkit"));
            int[] damaging=Enumerable.Range(0,battle.Skills.Count).Where(battle.CanUseSkill)
                .Where(index=>battle.PreviewSkillDamage(index)>0&&battle.PreviewSkillDamage(index)<battle.EnemyHp)
                .OrderBy(index=>battle.PreviewSkillDamage(index)).ToArray();
            Assert.That(damaging,Is.Not.Empty,"Leafkit must contribute without ending the encounter.");
            yield return Click(FindButton("BattleMoveButton"+damaging[0]));
            yield return WaitForPartyUiAction("Leafkit contributes");
            Assert.That(battle.IsOver,Is.False);
            Assert.That(battle.GetPartyContribution(1).DamageDealt,Is.GreaterThan(0));
            yield return Click(FindButton("BattleSwitchButton"));
            yield return Click(FindButton("Party Slot 1"));
            yield return WaitForPartyUiAction("switch back to Flampio");
            Assert.That(battle.PlayerMonster.Id,Is.EqualTo("flampio"));
            yield return WinPartyUiTrainerBattle();

            var records=session.LastBattleProgression;
            Assert.That(records.Select(record=>record.MonsterId),Is.EqualTo(new[]{"flampio","leafkit"}));
            var progression=SceneComponent<ProgressionSequenceController>();
            var flampio=Resources.FindObjectsOfTypeAll<MonsterDefinition>().First(monster=>monster.Id=="flampio");
            var leafkit=Resources.FindObjectsOfTypeAll<MonsterDefinition>().First(monster=>monster.Id=="leafkit");
            int first=session.Progress.GetAllocation("flampio").Offence;
            int second=session.Progress.GetAllocation("leafkit").Offence;
            yield return WaitFor(()=>progression.IsPlaying&&progression.CurrentIndex==0&&
                FindText("Result Monster Name").text==flampio.GetFormName(session.Progress.GetMonsterStage(flampio)),"The first record must show Flampio.");
            var result = FindObject("Battle Result Content").transform;
            Assert.That(result.GetSiblingIndex(), Is.EqualTo(result.parent.childCount - 1),
                "The battle result must appear above the other battle controls.");
            AssertMinimalResultOutcome("VICTORY");
            Assert.That(FindButton("BattleReturnButton",false).interactable,Is.False,"Continue waits for the whole queue.");
            yield return Click(FindButton("Result Add Offence"));
            Assert.That(session.Progress.GetAllocation("flampio").Offence,Is.EqualTo(first+1));
            Assert.That(session.Progress.GetAllocation("leafkit").Offence,Is.EqualTo(second));
            yield return WaitFor(()=>progression.CurrentIndex==1&&FindText("Result Monster Name").text==leafkit.GetFormName(session.Progress.GetMonsterStage(leafkit)),
                "The second record must show Leafkit.");
            AssertMinimalResultOutcome("VICTORY");
            yield return Click(FindButton("Result Add Offence"));
            Assert.That(session.Progress.GetAllocation("flampio").Offence,Is.EqualTo(first+1));
            Assert.That(session.Progress.GetAllocation("leafkit").Offence,Is.EqualTo(second+1));
            yield return SettleProgression();
            Assert.That(FindButton("BattleReturnButton").interactable,Is.True,"Continue is offered after every fighter's events.");
            Assert.That(FindText("Result Monster Name").text,Is.EqualTo(leafkit.GetFormName(session.Progress.GetMonsterStage(leafkit))),
                "The final card must keep the last presented record even when another monster finished the battle.");
            yield return Click(FindButton("Result Add Offence"));
            Assert.That(session.Progress.GetAllocation("flampio").Offence,Is.EqualTo(first+1));
            Assert.That(session.Progress.GetAllocation("leafkit").Offence,Is.EqualTo(second+2));
            var saved=new WorldSession(WorldPath);
            Assert.That(saved.Progress.GetAllocation("flampio").Offence,Is.EqualTo(first+1));
            Assert.That(saved.Progress.GetAllocation("leafkit").Offence,Is.EqualTo(second+2));
        }

        [UnityTest]
        public IEnumerator ClearpaneTrainerSendsNextCompanionBeforeCommittingVictory()
        {
            File.WriteAllText(WorldPath,"{\"version\":" + WorldSession.CurrentSaveVersion + ",\"skillSeed\":17,\"storyFlags\":[\"campaign-legacy-access:clearpane-terraces\"],\"monsterExperience\":[{\"monsterId\":\"flampio\",\"experience\":"+
                MonsterGrowth.ExperienceForLevel(80)+"}],\"statAllocations\":[{\"monsterId\":\"flampio\",\"offence\":40,\"defence\":15}]}");
            yield return LoadScene(MapPath);
            int trainerDeployments = 0;
            AppRoot.Instance.StartCoroutine(WatchDeployments(item => { if (item.name.StartsWith("Enemy")) trainerDeployments++; }));
            var map=WorldMaps().Single(candidate=>candidate.Id=="clearpane-terraces");
            var node=PilotNode(map, "gameplay-trainer-003", NodeTrigger.Trainer);
            Assert.That(node.TryGetTrainerTeam(out var team, out string error), Is.True, error);
            Assert.That(team, Has.Length.EqualTo(2));
            yield return OpenFixtureBattle(map, node, requireRegisteredCourse: true, battleSeed: 17);
            var screen=CurrentBattleScreen();var battle=screen.State;var session=AppRoot.Instance.World;
            Assert.That(battle.EnemyTeamCount,Is.EqualTo(2));
            Assert.That(battle.EnemyMonster, Is.SameAs(team[0].Monster));
            Assert.That(session.Progress.HasGameplayEncounterVictory(map.Id,node.Id),Is.False);
            int coins=session.Progress.Coins;
            for(int turn=0;turn<8&&battle.ActiveEnemyIndex==0&&!battle.IsOver;turn++)
            {
                int skill=HighestDamageSampleSkill(battle);
                yield return Click(FindButton("BattleMoveButton"+skill));
                yield return WaitForPartyUiAction("lead attack");
            }
            Assert.That(battle.ActiveEnemyIndex,Is.EqualTo(1),"Defeating the lead must send out the next authored companion.");
            Assert.That(trainerDeployments, Is.EqualTo(2), "The lead and its replacement must each arrive from an elemental prism.");
            Assert.That(battle.IsOver,Is.False);
            Assert.That(session.Progress.HasGameplayEncounterVictory(map.Id,node.Id),Is.False,"The trainer node cannot complete after only one opponent.");
            Assert.That(session.Progress.Coins,Is.EqualTo(coins),"No trainer reward may be granted before the team is defeated.");
            var reserve=battle.GetEnemyTeamMember(1);
            Assert.That(battle.EnemyMonster, Is.SameAs(team[1].Monster));
            Assert.That(battle.EnemyHp,Is.EqualTo(reserve.MaxHp));
            Assert.That(FindImage("Enemy Front Art").sprite,Is.SameAs(reserve.Definition.GetFrontForStage(reserve.Stage)));
            var enemyPanel=FindObject("Enemy Health Panel").GetComponent<MonsterHealthPanel>();
            Assert.That(enemyPanel.NameLabel.text,Is.EqualTo(reserve.Definition.GetFormName(reserve.Stage)));
            Assert.That(enemyPanel.LevelLabel.text,Does.Contain(reserve.Level.ToString()));
            Assert.That(enemyPanel.HealthLabel.text,Does.Contain(reserve.Hp.ToString()));
            Assert.That(enemyPanel.HealthFill.fillAmount,Is.EqualTo(reserve.Hp/(float)reserve.MaxHp).Within(.001f));
            Assert.That(enemyPanel.ElementIcon.sprite.name,Is.EqualTo("element_"+Elements.AssetKey(reserve.Definition.Element)));
            Assert.That(FindObject("Battle Result Content").activeInHierarchy,Is.False);
            yield return CapturePartyUiPortrait(screen,"trainer-second-companion");
            yield return WinPartyUiTrainerBattle();
            Assert.That(battle.IsOver&&battle.Victory,Is.True);
            Assert.That(session.Progress.HasGameplayEncounterVictory(map.Id,node.Id),Is.True);
            Assert.That(session.Progress.Coins,Is.EqualTo(coins+node.RewardCoins));
            Assert.That(session.HasPendingBattle,Is.False);
            var reloaded=new WorldSession(WorldPath);
            Assert.That(reloaded.LastError,Is.Empty);
            Assert.That(reloaded.Progress.HasGameplayEncounterVictory(map.Id,node.Id),Is.True);
            Assert.That(reloaded.Progress.Coins,Is.EqualTo(coins+node.RewardCoins));
        }

        private static IEnumerator WaitForPartyUiAction(string step)
        {
            var battle=CurrentBattleScreen().State;
            float deadline=Time.realtimeSinceStartup+TimeoutSeconds;
            while(Time.realtimeSinceStartup<deadline && !battle.NeedsPlayerReplacement &&
                !(battle.IsOver ? FindObject("Battle Result Content").activeInHierarchy :
                    FindButton("BattleRetreatButton",false).interactable)) yield return null;
            string diagnostic=step+": turn="+battle.TurnNumber+" player="+battle.PlayerMonster.Id+" "+battle.PlayerHp+
                "/"+battle.PlayerMaxHp+" enemy="+battle.EnemyMonster.Id+" "+battle.EnemyHp+"/"+battle.EnemyMaxHp+
                " replacement="+battle.NeedsPlayerReplacement+" ended="+battle.IsOver+" message="+battle.LastMessage;
            TestContext.WriteLine(diagnostic);
            Assert.That(battle.NeedsPlayerReplacement,Is.False,"The trained UI fixture must remain standing. "+diagnostic);
            Assert.That(battle.IsOver ? FindObject("Battle Result Content").activeInHierarchy :
                FindButton("BattleRetreatButton",false).interactable,Is.True,"The battle feedback must finish. "+diagnostic);
            yield return null;
        }

        private IEnumerator WinPartyUiTrainerBattle()
        {
            var battle=CurrentBattleScreen().State;
            for(int turn=0;turn<20&&!battle.IsOver;turn++)
            {
                int skill=HighestDamageSampleSkill(battle);
                yield return Click(FindButton("BattleMoveButton"+skill));
                yield return WaitForPartyUiAction("finish with "+battle.Skills[skill].Id);
            }
            Assert.That(battle.IsOver&&battle.Victory&&battle.EnemyHp==0,Is.True,
                "The trained fixture must defeat the full authored trainer team. "+battle.LastMessage);
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator BattlePartySwitchUsesAuthoredSheetAndConsumesOneTurn()
        {
            SeedPartyUiFixture();
            yield return OpenWildBattle(MapElement.Grass);
            var screen=CurrentBattleScreen();var battle=screen.State;var view=SceneComponent<BattlePartyView>();
            var originalElement=FindObject("Player Health Panel").GetComponent<MonsterHealthPanel>().ElementIcon.sprite;
            Assert.That(battle.PlayerPartyCount,Is.EqualTo(4));
            int before=battle.TurnNumber;
            yield return Click(FindButton("BattleSwitchButton"));
            Assert.That(view.IsOpen,Is.True);
            Canvas.ForceUpdateCanvases();
            float previousBottom = float.PositiveInfinity;
            for(int i=1;i<=4;i++)
            {
                var slot=FindButton("Party Slot "+i,false);
                Assert.That(slot.gameObject.activeInHierarchy,Is.True);
                var row = (RectTransform)slot.transform;
                Assert.That(row.rect.height, Is.Positive);
                Assert.That(row.localPosition.y + row.rect.yMax, Is.LessThan(previousBottom),
                    "Each successive companion has a separate row in the picker panel.");
                previousBottom = row.localPosition.y + row.rect.yMin;
                Assert.That(slot.transform.Find("Monster Art").GetComponent<Image>().sprite,Is.Not.Null);
                Assert.That(slot.transform.Find("Element").GetComponent<Image>().sprite,Is.Not.Null);
                var fill=slot.transform.Find("HP Track/HP Fill").GetComponent<Image>();
                Assert.That(fill.enabled,Is.True);
            }
            Assert.That(FindButton("Party Slot 1",false).interactable,Is.False,"The active companion is not a switch target.");
            yield return CapturePartyUiPortrait(screen,"battle-switch");
            yield return Click(FindButton("Party Slot 2"));
            yield return WaitForBattleAction();
            Assert.That(view.IsOpen,Is.False);
            Assert.That(battle.ActivePlayerIndex,Is.EqualTo(1));
            Assert.That(battle.PlayerMonster.Id,Is.EqualTo("leafkit"));
            Assert.That(battle.TurnNumber,Is.EqualTo(before+1));
            Assert.That(AppRoot.Instance.World.HasPendingBattle,Is.True);
            var playerPanel=FindObject("Player Health Panel").GetComponent<MonsterHealthPanel>();
            Assert.That(playerPanel.NameLabel.text,Is.EqualTo(battle.PlayerMonster.DisplayName));
            Assert.That(playerPanel.LevelLabel.text,Does.Contain(battle.PlayerLevel.ToString()));
            Assert.That(playerPanel.HealthLabel.text,Does.Contain(battle.PlayerHp.ToString()));
            Assert.That(playerPanel.HealthFill.fillAmount,Is.EqualTo(battle.PlayerHp/(float)battle.PlayerMaxHp).Within(.001f));
            Assert.That(playerPanel.ElementIcon.sprite.name,Is.EqualTo("element_"+Elements.AssetKey(battle.PlayerElement)));
            Assert.That(playerPanel.ElementIcon.sprite,Is.Not.SameAs(originalElement),"Switching from fire to grass must update the elemental icon.");
        }

        [UnityTest]
        public IEnumerator ActiveMonsterHealingUpdatesTheSharedHealthPanel()
        {
            SeedPartyUiFixture(leadHp:20);
            var seed=new WorldSession(WorldPath);
            Assert.That(seed.TryPurchaseItem(CommerceCatalog.Load(),ItemIds.GreaterVitalDraught,1,"active-panel-heal"),Is.True,seed.LastError);
            yield return OpenWildBattle(MapElement.Grass);
            var battle=CurrentBattleScreen().State;
            var panel=FindObject("Player Health Panel").GetComponent<MonsterHealthPanel>();
            int before=battle.PlayerHp;
            yield return Click(FindButton("BattleItemsButton"));
            var item=FindButton("BattleItem_"+ItemIds.GreaterVitalDraught);
            var products=SceneComponent<BattleItemView>().GetComponentsInChildren<ScrollRect>().Single(scroll=>scroll.name=="Battle Item Products");
            CommerceUi.Reveal(products,item.gameObject);yield return null;
            yield return Click(item);
            yield return Click(FindButton("Use Battle Item"));
            yield return Click(FindButton("Party Slot 1"));
            yield return WaitForBattleAction();
            Assert.That(battle.LastPlayerHealing,Is.GreaterThan(0));
            Assert.That(battle.PlayerHpAfterPlayerAction,Is.GreaterThan(before),"The active companion must actually recover HP before the enemy response.");
            yield return WaitFor(()=>Mathf.Abs(panel.HealthFill.fillAmount-battle.PlayerHp/(float)battle.PlayerMaxHp)<.001f &&
                panel.HealthLabel.text==battle.PlayerHp+"/"+battle.PlayerMaxHp+" HP",
                "The active health panel must reflect the completed heal and enemy response.");
            Assert.That(panel.HealthLabel.text,Is.EqualTo(battle.PlayerHp+"/"+battle.PlayerMaxHp+" HP"));
            Assert.That(panel.HealthFill.fillAmount,Is.EqualTo(battle.PlayerHp/(float)battle.PlayerMaxHp).Within(.001f));
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator BattleHealingTargetsAnEligibleEquippedReserve()
        {
            SeedPartyUiFixture(leafkitHp:20,barkskipHp:1);
            var inventory=CommerceCatalog.Load();var seed=new WorldSession(WorldPath);
            Assert.That(seed.TryPurchaseItem(inventory,ItemIds.VitalDraught,1,"party-ui-potion"),Is.True,seed.LastError);
            yield return OpenWildBattle(MapElement.Grass);
            var screen=CurrentBattleScreen();var battle=screen.State;var world=AppRoot.Instance.World;
            // Enter with an injured reserve, then let an enemy turn faint it inside this battle.
            yield return EnsurePartyUiReserveFainted(screen,2);
            yield return WaitFor(() => FindButton("BattleItemsButton", false).interactable,
                "The forced replacement presentation must finish before opening battle items.");
            int oldHp=battle.GetPartyMember(1).Hp,turn=battle.TurnNumber;
            int quantity=world.Progress.GetItemCount(ItemIds.VitalDraught);
            yield return Click(FindButton("BattleItemsButton"));
            yield return Click(FindButton("BattleItem_"+ItemIds.VitalDraught));
            yield return Click(FindButton("Use Battle Item"));
            var view=SceneComponent<BattlePartyView>();Assert.That(view.IsOpen,Is.True);
            var first=battle.GetPartyMember(0);
            Assert.That(FindButton("Party Slot 1",false).interactable,Is.EqualTo(first.Hp>0&&first.Hp<first.MaxHp));
            Assert.That(FindButton("Party Slot 2",false).interactable,Is.True);
            var third=battle.GetPartyMember(2);
            Assert.That(third.Id,Is.EqualTo("barkskip"));
            Assert.That(third.Hp,Is.Zero,"The fixture must contain a genuinely fainted reserve.");
            Assert.That(FindButton("Party Slot 3",false).interactable,Is.False,"A healing item cannot revive a fainted monster.");
            yield return CapturePartyUiPortrait(screen,"battle-item-target");
            yield return Click(FindButton("Party Slot 2"));
            yield return WaitForBattleAction();
            Assert.That(battle.GetPartyMember(1).Hp,Is.GreaterThan(oldHp));
            Assert.That(world.Progress.GetItemCount(ItemIds.VitalDraught),Is.EqualTo(quantity-1));
            Assert.That(battle.TurnNumber,Is.EqualTo(turn+1));
        }

        private IEnumerator EnsurePartyUiReserveFainted(BattleScreen screen,int targetIndex)
        {
            var battle=screen.State;var view=SceneComponent<BattlePartyView>();
            for(int attempt=0;attempt<12;attempt++)
            {
                if(battle.NeedsPlayerReplacement)
                {
                    Assert.That(view.IsOpen,Is.True);
                    int replacement=FindPartyUiReplacement(battle,targetIndex);
                    Assert.That(replacement,Is.GreaterThanOrEqualTo(0),"A living replacement is required for the UI fixture.");
                    yield return Click(FindButton("Party Slot "+(replacement+1)));
                    yield return null;
                    continue;
                }
                if(battle.GetPartyMember(targetIndex).IsDefeated)yield break;
                Assert.That(battle.IsOver,Is.False,"The battle must continue while preparing the target fixture.");
                int next=battle.ActivePlayerIndex==targetIndex?FindPartyUiReplacement(battle,targetIndex):targetIndex;
                Assert.That(next,Is.GreaterThanOrEqualTo(0));
                yield return Click(FindButton("BattleSwitchButton"));
                yield return Click(FindButton("Party Slot "+(next+1)));
                yield return WaitFor(()=>battle.IsOver||(battle.NeedsPlayerReplacement&&view.IsOpen)||
                    FindButton("BattleMoveButton0",false).interactable,"The switch turn must resolve.");
            }
            Assert.Fail("The enemy did not faint the selected reserve within the fixture's turn budget.");
        }

        private static int FindPartyUiReplacement(BattleState battle,int targetIndex)
        {
            foreach(int index in new[]{0,3,1})
                if(index!=targetIndex&&battle.CanSwitchPlayer(index))return index;
            return -1;
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator FaintingForcesAnUncancelableReplacementWithoutAnotherEnemyTurn()
        {
            SeedPartyUiFixture(leadHp:1,barkskipHp:0);
            yield return OpenWildBattle(MapElement.Grass);
            var screen=CurrentBattleScreen();var battle=screen.State;var view=SceneComponent<BattlePartyView>();
            Assert.That(battle.PlayerPartyCount, Is.EqualTo(3));
            Assert.That(battle.GetPartyMember(2).Id, Is.EqualTo("bramblekin"), "The fainted Barkskip stays out of the battle.");
            Assert.That(battle.PlayerHp,Is.LessThanOrEqualTo(12),"The seeded lead must remain sufficiently injured for this fixture.");
            for(int attempt=0;attempt<4&&!view.IsOpen&&!battle.IsOver;attempt++)
            {
                yield return Click(FindButton("BattleMoveButton0"));
                yield return WaitFor(()=>view.IsOpen||battle.IsOver||FindButton("BattleMoveButton0",false).interactable,
                    "A battle action must finish or require a replacement.");
            }
            Assert.That(battle.IsOver,Is.False,"A living equipped reserve prevents defeat.");
            Assert.That(battle.NeedsPlayerReplacement&&view.IsOpen,Is.True);
            int turn=battle.TurnNumber;
            Assert.That(FindButton("Close Party Selection",false).gameObject.activeSelf,Is.False);
            Assert.That(FindButton("Party Slot 1",false).interactable,Is.False);
            Assert.That(FindButton("Party Slot 3",false).interactable,Is.EqualTo(!battle.GetPartyMember(2).IsDefeated));
            view.Close();Assert.That(view.IsOpen,Is.True,"A forced selection cannot be cancelled.");
            yield return CapturePartyUiPortrait(screen,"battle-forced-replacement");
            yield return Click(FindButton("Party Slot 2"));
            yield return null;
            yield return WaitForBattleAction();
            Assert.That(battle.NeedsPlayerReplacement,Is.False);
            Assert.That(battle.PlayerMonster.Id,Is.EqualTo("leafkit"));
            Assert.That(battle.TurnNumber,Is.EqualTo(turn),"A forced replacement does not grant another enemy action.");
        }

        private static void SeedPartyUiFixture(int leadHp=72,int leafkitHp=72,int barkskipHp=72)
        {
            long now=DateTime.UtcNow.Ticks;
            // The retained inBattle flag also represents an awake companion outside combat.
            File.WriteAllText(WorldPath,"{\"version\":14,\"coins\":300,\"activeMonsterId\":\"flampio\","+
                "\"storyFlags\":[\"realm-expansion-legacy-cohort\"],"+
                "\"capturedMonsterIds\":[\"leafkit\",\"barkskip\",\"bramblekin\"],"+
                "\"equippedMonsterIds\":[\"flampio\",\"leafkit\",\"barkskip\",\"bramblekin\"],"+
                "\"monsterHealth\":[{\"monsterId\":\"flampio\",\"hp\":"+leadHp+"},"+
                "{\"monsterId\":\"leafkit\",\"hp\":"+leafkitHp+"},{\"monsterId\":\"barkskip\",\"hp\":"+barkskipHp+"}],"+
                "\"monsterRecovery\":[{\"monsterId\":\"flampio\",\"utcTicks\":"+now+",\"fraction\":0,\"inBattle\":true},"+
                "{\"monsterId\":\"leafkit\",\"utcTicks\":"+now+",\"fraction\":0,\"inBattle\":true},"+
                "{\"monsterId\":\"barkskip\",\"utcTicks\":"+now+",\"fraction\":0,\"inBattle\":true}]}");
        }

        internal static IEnumerator CapturePartyUiPortrait(Component owner,string name)
        {
            if(SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null)yield break;
            var canvas=owner.GetComponentInParent<Canvas>()?.rootCanvas;
            Assert.That(canvas,Is.Not.Null);var camera=canvas.worldCamera;Assert.That(camera,Is.Not.Null);
            var scaler=canvas.GetComponent<CanvasScaler>();Assert.That(scaler,Is.Not.Null);
            var frame=canvas.GetComponent<PortraitFrame>();
            var codex=owner as MonsterCodexView;var stage=owner.GetComponent<BattleStageLayout>();
            var previousTarget=camera.targetTexture;var previousActive=RenderTexture.active;
            float previousAspect=camera.aspect,previousScale=canvas.scaleFactor;bool scalerEnabled=scaler.enabled;
            var target=new RenderTexture(540,960,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);Texture2D image=null;
            try
            {
                Assert.That(target.Create(),Is.True);
                camera.targetTexture=target;camera.aspect=540f/960f;scaler.enabled=false;
                canvas.scaleFactor=Mathf.Sqrt(540f/scaler.referenceResolution.x*960f/scaler.referenceResolution.y);
                yield return null;
                Canvas.ForceUpdateCanvases();frame?.ApplyLayout();codex?.ApplyLayout();stage?.ApplyResponsiveLayout();Canvas.ForceUpdateCanvases();
                if(GraphicsSettings.currentRenderPipeline==null)camera.Render();
                else RenderPipeline.SubmitRenderRequest(camera,new UniversalRenderPipeline.SingleCameraRequest{destination=target});
                RenderTexture.active=target;image=new Texture2D(540,960,TextureFormat.RGBA32,false);
                image.ReadPixels(new Rect(0,0,540,960),0,0);image.Apply();
                Directory.CreateDirectory("Logs/PartyUiPreview");
                File.WriteAllBytes(Path.Combine("Logs/PartyUiPreview",name+"-540x960.png"),image.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active=previousActive;camera.targetTexture=previousTarget;camera.aspect=previousAspect;
                canvas.scaleFactor=previousScale;scaler.enabled=scalerEnabled;
                frame?.ApplyLayout();codex?.ApplyLayout();stage?.ApplyResponsiveLayout();Canvas.ForceUpdateCanvases();
                if(image!=null)Object.Destroy(image);target.Release();Object.Destroy(target);
            }
        }
    }
}

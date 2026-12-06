using System.Linq;
using System.Reflection;
using System.IO;
using System.Collections.Generic;
using Aevareth.Adventure;
using Aevareth.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEditor;
using Object = UnityEngine.Object;

namespace Aevareth.Tests.EditMode
{
    public sealed class ElementalArsenalTests
    {
        [Test] public void ProductionArsenalsHaveTheirAuthoredSupportRoles()
        {
            var roles = new[] { SkillKind.Shield };
            var support = BattleSkills.All.Where(s => s.Type != SkillType.Attack).ToArray();
            foreach (var element in Elements.All)
            {
                var expected = element == MapElement.Hybrid ? System.Array.Empty<SkillKind>() : roles;
                Assert.That(support.Where(s => s.Element == element).Select(s => s.Kind).Distinct(), Is.EquivalentTo(expected), element.ToString());
            }
            Assert.That(support.Where(s => s.Element == MapElement.Wood && s.Kind == SkillKind.Shield).Select(s => s.Id),
                Is.SupersetOf(new[] { "wood-woven-bark", "wood-bark-palisade" }));
        }

        private static string[] SupportIds() => BattleSkills.All.Where(s => s.Type != SkillType.Attack).Select(s => s.Id).ToArray();

        [TestCaseSource(nameof(SupportIds))]
        public void EverySupportResolvesBoundedGameplayAndSpendsExactlyOneUse(string id)
        {
            var skill = BattleSkills.Find(id);
            var player = ScriptableObject.CreateInstance<MonsterDefinition>();
            var enemy = ScriptableObject.CreateInstance<MonsterDefinition>();
            try
            {
                player.Id = "arsenal-player"; enemy.Id = "arsenal-enemy";
                player.Element = enemy.Element = skill.Element;
                // A plain counter guarantees a shield absorbs the hit, even on the damage floor.
                var attack = BattleSkills.Find("grass-leaf-dart");
                player.SkillProgression = new[] { skill.Id, attack.Id }; enemy.SkillProgression = new[] { attack.Id };
                var battle = BattleLab.Create(player, enemy, 42, 100, 100, new[] { skill, attack }, new[] { attack },
                    playerStats:new MonsterStats(10000,100,100,.2f), enemyStats:new MonsterStats(10000,120,10,0));
                Assert.That(battle.TryUseSkill(0), Is.True, id);
                Assert.That(battle.GetSkillUses(0), Is.EqualTo(skill.MaxUses - 1));
                Assert.That(battle.PlayerEnergy, Is.EqualTo(battle.PlayerMaxEnergy));
                Assert.That(battle.PlayerHp, Is.InRange(1,10000));
                if (skill.Kind == SkillKind.Shield)
                {
                    Assert.That(battle.StatusAfterPlayerAction(false).Shield, Is.EqualTo(10000 * skill.ShieldHpPercent / 100));
                    Assert.That(battle.StatusAfterPlayerAction(false).ShieldHits, Is.EqualTo(skill.DurationHits));
                    Assert.That(battle.LastEnemyShieldAbsorbed, Is.Positive);
                    int reflectPercent = skill.Effects?.ReflectPercent ?? 0;
                    int reflected = reflectPercent == 0 ? 0 : System.Math.Max(1, battle.LastEnemyShieldAbsorbed * reflectPercent / 100);
                    Assert.That(battle.LastEnemyReflected, Is.EqualTo(reflected));
                    Assert.That(battle.EnemyHp, Is.EqualTo(battle.EnemyMaxHp - reflected));
                }
                if (skill.Kind == SkillKind.Buff)
                {
                    Assert.That(battle.StatusAfterPlayerAction(false).Hits(skill.Status), Is.EqualTo(skill.DurationHits));
                    Assert.That(battle.PlayerAttack, Is.InRange(100,160));
                    Assert.That(battle.PlayerDefence, Is.InRange(100,160));
                }
                for (int i = 0; i < 7; i++) battle.Attack(false);
                Assert.That(battle.PlayerShieldHits, Is.Zero);
                Assert.That(battle.PlayerAttack, Is.EqualTo(100), "Expired modifiers restore the base attribute.");
                Assert.That(battle.PlayerDefence, Is.EqualTo(100));
                Assert.That(battle.PlayerCriticalChance, Is.EqualTo(.2f).Within(.0001f));
                Assert.That(battle.EnemyCriticalChance, Is.Zero);
                var snapshot = Capture(battle);
                Assert.That(snapshot.IsValid, Is.True, id + " yields a saveable battle.");
            }
            finally { Object.DestroyImmediate(player); Object.DestroyImmediate(enemy); }
        }

        [Test] public void PlayableArsenalsHaveCompletePresentations()
        {
            Assert.That(BattleSkills.All.Where(s => s.Readiness == SkillReadiness.ReadyForVisualProduction), Is.Empty);
        }

        [Test] public void ShieldsHaveDistinctGameplayTradeoffs()
        {
            var shared = BattleSkills.All.Where(s => s.Kind == SkillKind.Shield).GroupBy(s =>
                (s.DurationHits, s.ShieldHpPercent, s.Effects?.CleanseSelf ?? false, s.Effects?.ReflectPercent ?? 0))
                .Where(group => group.Count() > 1).SelectMany(group => group.Select(skill => skill.Id));
            Assert.That(shared, Is.Empty);
            Assert.That(BattleSkills.Find("light-sanctum-aegis").UnlockLevel, Is.EqualTo(50));
            Assert.That(BattleSkills.Find("mythic-selvedge-shelter").UnlockLevel, Is.EqualTo(15));
        }

        private static BattleSnapshot Capture(BattleState battle) => (BattleSnapshot)typeof(BattleState)
            .GetMethod("CaptureSnapshot", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(battle, null);

        [Test] public void RetainedPresentationsStayBoundAndCompletedSupportsUseSavedTemplates()
        {
            var catalog=AssetDatabase.LoadAssetAtPath<BattleSkillPresentationCatalog>(
                "Assets/_Aevareth_Monster_Realm/Data/Adventure/Skills/ElementalSkillPresentations.asset");
            Assert.That(catalog, Is.Not.Null);
            Assert.That(catalog.Count, Is.EqualTo(BattleSkills.All.Count(skill => skill.Readiness != SkillReadiness.ReadyForVisualProduction)));
            foreach(var skill in BattleSkills.All)
            {
                var prefab=catalog.Find(skill.Id);
                if(skill.Readiness==SkillReadiness.ReadyForVisualProduction)
                {Assert.That(prefab,Is.Null,skill.Id);continue;}
                Assert.That(prefab,Is.Not.Null,skill.Id);Assert.That(prefab.Artwork,Is.Not.Null,skill.Id);
                Assert.That(prefab.AuthoredSequence,Is.Not.Null,skill.Id);
                for(int phase=0;phase<4;phase++)Assert.That(prefab.Cue(phase),Is.Not.Null,skill.Id+" phase "+phase);
                Assert.That(prefab.RecoveryCue,Is.Not.Null,skill.Id);
                Assert.That(SkillArtworkView.Resolve(skill),Is.Not.Null,skill.Id);
            }
            Assert.That(Resources.Load<SkillStatusPresentation>(SkillStatusPresentation.FallbackResource),Is.Not.Null);
            Assert.That(Resources.Load<SkillArtworkView>(SkillArtworkView.PrefabResource),Is.Not.Null);
        }

        private static MonsterDefinition[] Monsters() => AssetDatabase.FindAssets("t:MonsterDefinition",
                new[] { "Assets/_Aevareth_Monster_Realm/Data/Adventure/Monsters" })
            .Select(g => AssetDatabase.LoadAssetAtPath<MonsterDefinition>(AssetDatabase.GUIDToAssetPath(g))).ToArray();

        [Test] public void AllCatalogFamiliesHavePrimaryElementMixedMilestonesAndViableFourSkillLoadouts()
        {
            var monsters = Monsters().Where(monster => !monster.IsRemovedFromRoster).ToArray();
            var expectedIds = Aevareth.Editor.ElementalWorldContent.ReadProductionMonsters().Select(family => family.id);
            Assert.That(monsters.Select(monster => monster.Id), Is.EquivalentTo(expectedIds));
            Assert.That(monsters.Select(m => string.Join(",", m.SkillProgression)).Distinct().Count(), Is.EqualTo(monsters.Length));
            var reached = new HashSet<string>();
            foreach (var monster in monsters)
            {
                Assert.That(monster.SkillProgression.Length, Is.InRange(4,21), monster.Id);
                Assert.That(monster.SkillUnlockLevels.Length, Is.EqualTo(monster.SkillProgression.Length), monster.Id);
                Assert.That(monster.SkillUnlockLevels[0], Is.EqualTo(1));
                Assert.That(monster.SkillUnlockLevels.Last(), Is.EqualTo(100));
                Assert.That(monster.SkillUnlockLevels.Distinct().Count(), Is.EqualTo(monster.SkillUnlockLevels.Length));
                Assert.That(monster.SkillUnlockLevels, Is.Ordered);
                Assert.That(ElementalLearnsets.IsOrdered(monster.Element, monster.SkillProgression), Is.True, monster.Id);
                var arsenal = ElementalLearnsetTests.ExistingRegularArsenal(monster).ToArray();
                var primary = ElementalLearnsetTests.EstablishedOpeningElement(monster);
                Assert.That(arsenal[0].Element, Is.EqualTo(primary), monster.Id);
                Assert.That(arsenal.Any(skill => skill.Element != primary), Is.True, monster.Id);
                // A retired cast may need a compatible attack from a secondary element at its existing level.
                // Family identity is still set by the authored opener, and each milestone remains distinct.
                foreach (var skill in SkillLearning.Progression(monster))
                {
                    int level = SkillLearning.UnlockLevel(monster, skill);
                    Assert.That(level == 1 || level >= 5 && level <= 100 && level % 5 == 0, Is.True);
                    reached.Add(skill.Id);
                }
                // Native support admission is explicit and can add a third reviewed support while the four-slot
                // combat loadout remains viable.
                Assert.That(arsenal.Count(s => s.Type != SkillType.Attack), Is.InRange(0,3));
                var stats = MonsterStats.For(monster,100);
                foreach (EnemyStrategy strategy in System.Enum.GetValues(typeof(EnemyStrategy)))
                    foreach (int level in new[] { 1,5,10,15,20,50,100 })
                    {
                        var skills = EnemyLoadouts.For(monster,level,stats,42,strategy);
                        Assert.That(skills.Count, Is.InRange(1,4), monster.Id);
                        Assert.That(skills.All(s => SkillLearning.Eligible(s,monster,level,stats)), Is.True);
                        Assert.That(skills.Any(s => s.Type == SkillType.Attack), Is.True);
                    }
                Assert.That(EnemyLoadouts.For(monster,100,stats,42,EnemyStrategy.Balanced), Has.Count.EqualTo(4));
            }
            Assert.That(reached, Is.EquivalentTo(BattleSkills.All.Select(s => s.Id)), "Every retained attack and support has curated family coverage.");
        }

        private static BattleState Restore(BattleSnapshot snapshot, MonsterDefinition player, MonsterDefinition enemy) =>
            (BattleState)typeof(BattleState).GetMethod("RestoreSnapshot", BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, new object[] { snapshot, player, enemy, MonsterStats.For(player,100) });

        [Test] public void TimberfallFinisherStartsAtItsThresholdAndSpendsOneUse()
        {
            var timber = BattleSkills.Find("wood-timberfall");
            var counter = BattleSkills.Find("wood-acorn-knock");
            var player = ScriptableObject.CreateInstance<MonsterDefinition>();
            var enemy = ScriptableObject.CreateInstance<MonsterDefinition>();
            try
            {
                player.Id = "finisher-player";
                enemy.Id = "finisher-enemy";
                player.Element = enemy.Element = MapElement.Wood;
                player.SkillProgression = new[] { timber.Id };
                enemy.SkillProgression = new[] { counter.Id };
                var starting = new BattleState(player, enemy, false, 42, 100, 100,
                    playerStats: new MonsterStats(1000, 100, 10, 0), equippedSkills: new[] { timber },
                    enemyStats: new MonsterStats(1000, 20, 0, 0), enemyEquipment: new[] { counter });
                var checkpoint = Capture(starting);

                int HitAt(int hp)
                {
                    checkpoint.enemy.hp = hp;
                    var battle = Restore(checkpoint, player, enemy);
                    Assert.That(battle.TryUseSkill(0), Is.True);
                    Assert.That(battle.GetSkillUses(0), Is.EqualTo(timber.MaxUses - 1));
                    Assert.That(battle.LastPlayerHits, Is.EqualTo(1));
                    return battle.LastPlayerDamage;
                }

                Assert.That(HitAt(280), Is.GreaterThan(HitAt(281)));
                Assert.That(HitAt(281), Is.EqualTo(HitAt(500)));
            }
            finally { Object.DestroyImmediate(player); Object.DestroyImmediate(enemy); }
        }

        [Test] public void LegacyCheckpointAliasesAndCrossElementEquipmentMigrateWithoutRefundingSpentUses()
        {
            var player = Object.Instantiate(Monsters().Single(m => m.Id == "mosshellet"));
            var enemy = Object.Instantiate(player);
            try
            {
                var battle = new BattleState(player,enemy,false,42,100,100);
                var saved = Capture(battle);
                saved.playerMoves = new[] {
                    new BattleMoveSnapshot { id="grass-grove-focus",uses=8 },
                    new BattleMoveSnapshot { id="grass-monolith-ward",uses=8 },
                    new BattleMoveSnapshot { id="water-brine-veil",uses=8 } };
                Assert.That(saved.IsValid, Is.True);
                var restored = Restore(saved,player,enemy);
                Assert.That(restored.PlayerHp, Is.EqualTo(battle.PlayerHp));
                // A checkpoint restores the moves it saved; it never equips an extra move the player did not choose.
                Assert.That(restored.Skills, Has.Count.EqualTo(saved.playerMoves.Length));
                Assert.That(restored.Skills.All(s => player.SkillProgression.Contains(s.Id)), Is.True);
                int attackSlot = restored.Skills.ToList().FindIndex(s => s.Id == "grass-thornspire-barrage");
                Assert.That(attackSlot, Is.GreaterThanOrEqualTo(0));
                Assert.That(restored.GetSkillUses(attackSlot), Is.EqualTo(restored.Skills[attackSlot].MaxUses - 2));
                Assert.That(restored.GetSkillUses(restored.Skills.ToList().FindIndex(s=>s.Id=="grass-root-aegis")), Is.EqualTo(2));
            }
            finally { Object.DestroyImmediate(player); Object.DestroyImmediate(enemy); }
        }

        [Test] public void AttackBuffMagnitudeSurvivesCheckpointAndExpires()
        {
            var player = Object.Instantiate(Monsters().Single(m => m.Id == "flampio"));
            var enemy = Object.Instantiate(player);
            try
            {
                var attack = BattleSkills.Find("fire-cinder-brand");
                player.Passive = enemy.Passive = PassiveKind.None;
                enemy.SkillProgression = new[] { attack.Id };
                enemy.SkillUnlockLevels = new[] { 1 };
                var battle = new BattleState(player, enemy, false, 1, 100, 100, playerStats: new MonsterStats(10000,100,100,0),
                    equippedSkills: new[] { attack }, enemyStats: new MonsterStats(10000,1,1,0));
                Assert.That(battle.TryUseSkill(0), Is.True);
                int modifiedAttack = 100 + attack.SupportOffencePercent;
                Assert.That(battle.PlayerAttack, Is.EqualTo(modifiedAttack));
                var restored = Restore(Capture(battle), player, enemy);
                Assert.That(restored.PlayerAttack, Is.EqualTo(modifiedAttack));
                Assert.That(restored.GetStatusHits(false, StatusKind.Empower), Is.EqualTo(attack.DurationHits));
                for (int i = 0; i < attack.DurationHits; i++) restored.Attack(false);
                Assert.That(restored.PlayerAttack, Is.EqualTo(100));
                Assert.That(restored.GetStatusHits(false, StatusKind.Empower), Is.Zero);
            }
            finally { Object.DestroyImmediate(player); Object.DestroyImmediate(enemy); }
        }

        [Test] public void BothDebuffApplicationOutcomesPreserveTheEnemyBuff()
        {
            var player = Object.Instantiate(Monsters().Single(m => m.Id == "leafkit"));
            var enemy = Object.Instantiate(player);
            player.Passive = enemy.Passive = PassiveKind.None;
            try
            {
                var debuff = BattleSkills.Find("grass-thornbind");
                var attack = BattleSkills.Find("grass-leaf-dart");
                bool failed = false, succeeded = false;
                for (int seed = 1; seed <= 100 && !(failed && succeeded); seed++)
                {
                    var battle = new BattleState(player, enemy, false, seed, 100, 100,
                        playerStats: new MonsterStats(10000,100,100,0), equippedSkills: new[]{debuff},
                        enemyStats: new MonsterStats(10000,1,1,0), enemyEquipment: new[]{attack});
                    var saved = Capture(battle);
                    saved.enemy.statuses[(int)StatusKind.Empower] = 1;
                    saved.enemy.statusHits[(int)StatusKind.Empower] = 3;
                    var restored = Restore(saved, player, enemy);
                    Assert.That(restored.TryUseSkill(0), Is.True);
                    var frame = restored.StatusAfterPlayerAction(true);
                    Assert.That(frame.Hits(StatusKind.Empower), Is.EqualTo(3));
                    Assert.That(restored.LastPlayerDebuffApplied, Is.Not.Null);
                    bool applied = restored.LastPlayerDebuffApplied == true;
                    Assert.That(frame.Hits(StatusKind.Weaken), Is.EqualTo(applied ? debuff.DurationHits : 0));
                    succeeded |= applied;
                    failed |= !applied;
                }
                Assert.That(failed && succeeded, Is.True);
            }
            finally { Object.DestroyImmediate(player); Object.DestroyImmediate(enemy); }
        }

        [Test] public void SeededDraftsRepeatWithoutRerollAndDifferentSeedsVaryCrossElementChoices()
        {
            foreach (var monster in ElementalLearnsetTests.LoadPublishedMonsters())
            {
                var draft = ElementalLearnsets.Randomize(monster,20261116);
                Assert.That(draft, Is.EqualTo(ElementalLearnsets.Randomize(monster,20261116)), monster.Id);
                Assert.That(draft.Length, Is.InRange(4, SkillLearning.MaximumAutomaticSkills), monster.Id);
                var opening = BattleSkills.Find(draft[0]);
                var primary = ElementalLearnsets.PrimaryLearnsetElement(monster);
                Assert.That(opening.Type, Is.EqualTo(SkillType.Attack), monster.Id);
                Assert.That(opening.Element, Is.EqualTo(primary), monster.Id);
                if (primary == ElementalLearnsetTests.EstablishedOpeningElement(monster))
                    Assert.That(draft[0], Is.EqualTo(monster.SkillProgression[0]), monster.Id);
                Assert.That(draft.Distinct().Count(), Is.EqualTo(draft.Length), monster.Id + " keeps distinct choices.");
                Assert.That(Enumerable.Range(1,8).Select(seed => string.Join(",",ElementalLearnsets.Randomize(monster,seed))).Distinct().Count(),
                    Is.GreaterThan(1), monster.Id + " responds to an explicit seed change.");
            }
        }

        [Test] public void AuthoredCrossElementSkillsAreLearnableWhileNativeOnlyQueriesStillFilterThem()
        {
            var monster = ScriptableObject.CreateInstance<MonsterDefinition>();
            try
            {
                monster.Element = MapElement.Fire;
                var foreign = BattleSkills.Find("grass-leaf-dart");
                monster.SkillProgression = new[] { foreign.Id };
                Assert.That(SkillLearning.UnlockLevel(monster, foreign), Is.EqualTo(1));
                Assert.That(SkillLearning.Progression(monster), Has.Count.EqualTo(1));
                Assert.That(SkillLearning.Eligible(foreign, monster, 100, MonsterStats.For(monster, 100)), Is.True);
                Assert.That(SkillLearning.Eligible(foreign, monster, 100, MonsterStats.For(monster, 100), nativeOnly:true), Is.False);
                Assert.That(SkillLearning.UnlockLevel(monster, BattleSkills.Find("water-pressure-needle")), Is.Zero, "Unassigned skills remain unavailable.");
                Assert.That(BattleSkills.NativeLearnset(MapElement.Fire).All(s => s.Element == MapElement.Fire), Is.True);
                Assert.That(BattleSkills.ForElement(MapElement.Fire).All(s => s.Element == MapElement.Fire), Is.True);
            }
            finally { Object.DestroyImmediate(monster); }
        }
    }
}

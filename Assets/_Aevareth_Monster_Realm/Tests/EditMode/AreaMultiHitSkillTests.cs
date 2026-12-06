using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Aevareth.Adventure;
using Aevareth.Editor;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Aevareth.Tests.EditMode
{
    /// <summary>
    /// Area and Multi-Hit attacks use the existing Ranged and Direct kinds. These tests cover their rules,
    /// target isolation and combat resolution alongside the other target-centered attacks.
    /// </summary>
    public sealed class AreaMultiHitSkillTests
    {
        private const string ShatterBloomId = "glass-shatter-bloom";
        private const string UndertowCollapseId = "water-undertow-collapse";
        private const string HeartwoodCadenceId = "wood-heartwood-cadence";
        private static readonly string[] Elements = { "Grass", "Air", "Electric", "Fire", "Ice", "Water", "Dark", "Light", "Poison", "Psychic", "Land", "Dragonic", "Mythic" };
        private readonly List<Object> _assets = new List<Object>();

        [TearDown] public void DestroyFixtures()
        {
            foreach (var asset in _assets) Object.DestroyImmediate(asset);
            _assets.Clear();
        }

        private static BattleSkill[] Delivered(SkillDelivery delivery) => BattleSkillPipeline.All
            .Where(skill => skill.Effects != null && skill.Effects.Delivery == delivery).ToArray();

        private MonsterDefinition Monster(string id, MapElement element)
        {
            var monster = ScriptableObject.CreateInstance<MonsterDefinition>();
            monster.Id = id; monster.DisplayName = id; monster.Element = element;
            monster.MaxHp = 600; monster.Attack = 30; monster.Defence = 12; monster.CritPercent = 0;
            _assets.Add(monster);
            return monster;
        }

        private BattleState Lab(BattleSkill[] player, BattleSkill enemy, MonsterStats? playerStats = null, MonsterStats? enemyStats = null, int seed = 7) =>
            BattleLab.Create(Monster("hero", MapElement.Grass), Monster("foe", MapElement.Grass), seed, 20, 20, player, new[] { enemy },
                playerStats: playerStats, enemyStats: enemyStats);

        [Test] public void AreaIncludesGlassAndMultiHitIncludesMetal()
        {
            foreach (var delivery in new[] { SkillDelivery.Area, SkillDelivery.MultiHit })
            {
                var skills = Delivered(delivery).Where(skill => skill.UltimateOf == null).ToArray();
                Assert.That(skills, Has.Length.EqualTo(delivery == SkillDelivery.MultiHit ? 16 : 17), delivery.ToString());
                Assert.That(skills.Select(skill => skill.Element).Distinct().Count(), Is.EqualTo(delivery == SkillDelivery.MultiHit ? 12 : 14), delivery + " retains its reviewed elemental coverage.");
                Assert.That(skills.Select(skill => skill.DisplayName).Distinct().Count(), Is.EqualTo(skills.Length));
            }
            Assert.That(BattleSkillPipeline.All.Count(skill => skill.UltimateOf == null && skill.Effects != null &&
                skill.Effects.Delivery != SkillDelivery.Standard), Is.EqualTo(33),
                "Only the reviewed regular Area and Multi-Hit skills use these deliveries.");
            Assert.That(SkillPrototypeCatalog.Load().Count(p => p.Skill.UltimateOf == null &&
                p.Record.delivery is "Area" or "MultiHit"), Is.EqualTo(33));
            Assert.That(SkillPrototypeCatalog.Load().Select(p => p.Record.element).Where(e => Elements.Contains(e)).Distinct().Count(), Is.EqualTo(13));
        }

        [Test] public void NewSkillsKeepTheExistingKindsAndArePlayableOnlyOnceProduced()
        {
            foreach (var skill in Delivered(SkillDelivery.Area).Concat(Delivered(SkillDelivery.MultiHit)))
            {
                Assert.That(skill.Kind, Is.EqualTo(SkillKind.Ranged).Or.EqualTo(SkillKind.Direct), skill.Id + " keeps an existing attack kind.");
                Assert.That(skill.Type, Is.EqualTo(SkillType.Attack));
                Assert.That(skill.EnergyCost, Is.Zero, "Usage counts only.");
                Assert.That(skill.MaxUses, skill.UltimateOf == null ? Is.InRange(5, 25) : Is.InRange(1, 2), skill.Id);
                Assert.That(skill.PowerPercent, skill.Id switch
                {
                    ShatterBloomId => Is.EqualTo(60),
                    UndertowCollapseId => Is.EqualTo(96),
                    _ when skill.UltimateOf != null => Is.InRange(100, 225),
                    _ => Is.InRange(100, 175)
                }, skill.Id);
                Assert.That(skill.UnlockLevel % 5, Is.Zero, skill.Id);
                Assert.That(skill.Description, Is.Not.Empty);
                // A delivery skill joins the production catalog only when the pipeline tool promotes it with its art.
                bool promoted = BattleSkillPipeline.IsPromoted(skill.Id);
                Assert.That(BattleSkills.Find(skill.Id) != null, Is.EqualTo(promoted),
                    skill.Id + (promoted ? " is in the production catalog once produced." : " awaits its art and stays out of the production catalog."));
            }
            foreach (var skill in Delivered(SkillDelivery.Area))
            {
                Assert.That(skill.Kind, Is.EqualTo(SkillKind.Ranged), skill.Id + ": the caster stays at its anchor.");
                Assert.That(skill.Effects.Hits, Is.EqualTo(1));
                StringAssert.Contains("Area", skill.Description);
            }
            foreach (var skill in Delivered(SkillDelivery.MultiHit))
                Assert.That(skill.Effects.Hits, Is.InRange(2, SkillEffects.MaxHits), skill.Id);
            Assert.That(Delivered(SkillDelivery.MultiHit).Select(skill => skill.Effects.Hits).Distinct().Count(), Is.GreaterThanOrEqualTo(3),
                "Hit counts vary across the Multi-Hit set.");
        }

        [Test] public void EveryNewSkillHasItsOwnSpecWithMatchingDeliveryAndHitBeats()
        {
            var specs = PipelineSkillProduction.LoadSpecs().Where(spec => spec.delivery == "Area" || spec.delivery == "MultiHit").ToArray();
            Assert.That(specs.Count(spec => BattleSkillPipeline.Find(spec.productionId).UltimateOf == null), Is.EqualTo(33));
            foreach (var spec in specs)
            {
                var skill = BattleSkillPipeline.Find(spec.productionId);
                Assert.That(spec.delivery, Is.EqualTo(skill.Effects.Delivery.ToString()));
                Assert.That(spec.hits, Is.EqualTo(skill.Effects.Hits));
                Assert.That(spec.category, Is.EqualTo(skill.Kind.ToString()));
                Assert.That(spec.tracks.Distinct().Count(), Is.EqualTo(4));
                Assert.That(spec.contact, Is.InRange(.45f, .88f), spec.productionId);
                string source = File.ReadAllText(Path.Combine(spec.artSource, "source.json"));
                StringAssert.Contains(!string.IsNullOrEmpty(spec.assetReuse) ? "Reuse-only provenance" :
                    spec.delivery == "Area" ? "AREA delivery" : "MULTI-HIT delivery", source, spec.productionId + " art prompt");
            }
        }

        [Test] public void EveryMultiHitCastResolvesEachStrikeAsARealHitAndSpendsOneUse()
        {
            foreach (var skill in Delivered(SkillDelivery.MultiHit))
            {
                var battle = Lab(new[] { skill }, BattleSkillPipeline.Find("grass-grovebark-bulwark"));
                int enemyBefore = battle.EnemyHp, playerBefore = battle.PlayerHp;
                Assert.That(battle.TryUseSkill(0), Is.True, skill.Id + ": " + battle.LastMessage);
                Assert.That(battle.LastPlayerHits, Is.EqualTo(skill.Effects.Hits), skill.Id + " resolves every strike.");
                Assert.That(battle.GetSkillUses(0), Is.EqualTo(skill.MaxUses - 1), skill.Id);
                Assert.That(battle.LastPlayerDamage, Is.GreaterThan(0), skill.Id);
                Assert.That(enemyBefore - battle.EnemyHpAfterPlayerAction, Is.EqualTo(battle.LastPlayerDamage),
                    skill.Id + " strike damage equals the HP lost before round-end condition ticks.");
                Assert.That(battle.LastPlayerReflected, Is.Zero, skill.Id);
                Assert.That(battle.PlayerHp, Is.GreaterThanOrEqualTo(playerBefore - battle.LastEnemyDamage), skill.Id + ": the caster only loses what the opponent's reply deals.");
            }
        }

        [Test] public void EveryAreaCastIsOneHitOnTheOpponentOnly()
        {
            foreach (var skill in Delivered(SkillDelivery.Area))
            {
                var battle = Lab(new[] { skill }, BattleSkillPipeline.Find("grass-grovebark-bulwark"));
                int enemyBefore = battle.EnemyHp, playerBefore = battle.PlayerHp;
                Assert.That(battle.TryUseSkill(0), Is.True, skill.Id + ": " + battle.LastMessage);
                Assert.That(battle.LastPlayerHits, Is.EqualTo(1), skill.Id);
                Assert.That(battle.LastPlayerDamage, Is.GreaterThan(0), skill.Id);
                Assert.That(enemyBefore - battle.EnemyHp, Is.EqualTo(battle.LastPlayerDamage), skill.Id);
                Assert.That(battle.LastPlayerReflected, Is.Zero, skill.Id);
                Assert.That(battle.PlayerHp, Is.GreaterThanOrEqualTo(playerBefore - battle.LastEnemyDamage), skill.Id + ": an area effect never damages its caster or an ally.");
                Assert.That(battle.GetSkillUses(0), Is.EqualTo(skill.MaxUses - 1), skill.Id);
            }
        }

        private static void RaiseEnemyShield(BattleState battle, int shield, int reflection = 0)
        {
            const System.Reflection.BindingFlags all = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
            object enemy = typeof(BattleState).GetField("_enemy", all).GetValue(battle);
            foreach (var pair in new[] { ("Shield", shield), ("ShieldTurns", 3), ("ShieldHits", 3), ("ShieldReflect", reflection) })
            {
                var member = enemy.GetType().GetField(pair.Item1, all);
                if (member != null) member.SetValue(enemy, pair.Item2);
                else enemy.GetType().GetProperty(pair.Item1, all).SetValue(enemy, pair.Item2);
            }
        }

        [Test] public void MultiHitStrikesCheckAnEnemyShieldWhileDawnbreakHaloBreaksIt()
        {
            var multi = BattleSkillPipeline.Find("fire-emberfist-flurry");
            var battle = Lab(new[] { multi }, BattleSkillPipeline.Find("grass-grovebark-bulwark"));
            RaiseEnemyShield(battle, 20);
            Assert.That(battle.EnemyShield, Is.EqualTo(20));
            Assert.That(battle.TryUseSkill(0), Is.True, battle.LastMessage);
            Assert.That(battle.LastPlayerHits, Is.EqualTo(4));
            Assert.That(battle.LastPlayerShieldAbsorbed, Is.EqualTo(20), "A small shield soaks the opening strikes, leaving the rest for the enemy.");
            Assert.That(battle.LastPlayerDamage, Is.GreaterThan(0), "Later strikes still land once the shield is gone.");

            var halo = BattleSkillPipeline.Find("light-dawnbreak-halo");
            var breaker = Lab(new[] { halo }, BattleSkillPipeline.Find("grass-grovebark-bulwark"));
            RaiseEnemyShield(breaker, 500);
            Assert.That(breaker.TryUseSkill(0), Is.True, breaker.LastMessage);
            Assert.That(breaker.LastPlayerShieldAbsorbed, Is.Zero, "The halo breaks the shield before damage.");
            Assert.That(breaker.EnemyShield, Is.Zero);
            Assert.That(breaker.LastPlayerDamage, Is.GreaterThan(0));
        }

        [Test] public void FerricSalvoSpendsOneChargeAndDealsDamageThroughAnIntactShield()
        {
            var salvo = BattleSkillPipeline.Find("metal-ferric-salvo");
            Assert.That((salvo.Category, salvo.DeliveryMethod, salvo.HitCount, salvo.PowerPercent, salvo.MaxUses),
                Is.EqualTo((SkillCategory.Offensive, SkillDeliveryMethod.Projectile, 3, 114, 8)));
            var battle = Lab(new[] { salvo }, BattleSkillPipeline.Find("grass-grovebark-bulwark"));
            RaiseEnemyShield(battle, 800);
            Assert.That(battle.TryUseSkill(0), Is.True);
            Assert.That(battle.GetSkillUses(0), Is.EqualTo(7));
            Assert.That(battle.LastPlayerHits, Is.EqualTo(3));
            Assert.That(battle.LastPlayerDamage, Is.GreaterThan(0));
            Assert.That(battle.LastPlayerShieldAbsorbed, Is.GreaterThan(battle.LastPlayerDamage));
        }

        [Test] public void HeartwoodCadencePiercesDefenceAcrossThreeStrikes()
        {
            var cadence = BattleSkills.Find(HeartwoodCadenceId);
            Assert.That((cadence.Element, cadence.Kind, cadence.Target, cadence.DeliveryMethod, cadence.Effects.Delivery),
                Is.EqualTo((MapElement.Wood, SkillKind.Ranged, SkillTarget.Opponent, SkillDeliveryMethod.GroundEruption, SkillDelivery.MultiHit)));
            Assert.That((cadence.PowerPercent, cadence.MaxUses, cadence.HitCount, cadence.Effects.PiercePercent), Is.EqualTo((120, 8, 3, 18)));
            Assert.That(cadence.EffectComponents, Is.EqualTo(SkillEffectComponents.Damage | SkillEffectComponents.MultiHit | SkillEffectComponents.DefencePiercing));

            var prototype = SkillPrototypeCatalog.Load().Single(entry => entry.Record.id == BattleSkillPipeline.PrototypeIdOf(cadence.Id));
            var fixture = JsonUtility.FromJson<SkillPrototypeRecord>(JsonUtility.ToJson(prototype.Record));
            fixture.id = "proto-fixture-cadence-no-pierce";
            fixture.pierce = 0;
            var noPierce = SkillPrototypeCatalog.Parse("{\"system\":\"AevarethSkillPrototypes\",\"version\":1,\"skills\":[" +
                JsonUtility.ToJson(fixture) + "]}").Single().Skill;
            var quiet = BattleSkillPipeline.Find("ice-crystal-poise");
            var caster = new MonsterStats(600, 150, 40, 0);
            var target = new MonsterStats(800, 20, 120, 0);
            var plain = Lab(new[] { noPierce }, quiet, caster, target);
            var pierced = Lab(new[] { cadence }, quiet, caster, target);
            Assert.That(pierced.PreviewSkillDamage(0), Is.GreaterThan(plain.PreviewSkillDamage(0)));
            int enemyHp = pierced.EnemyHp;
            Assert.That(pierced.TryUseSkill(0), Is.True);
            Assert.That(pierced.LastPlayerHits, Is.EqualTo(3));
            Assert.That(pierced.EnemyHpAfterPlayerAction, Is.EqualTo(enemyHp - pierced.LastPlayerDamage));
            Assert.That(pierced.GetSkillUses(0), Is.EqualTo(7));
        }

        [Test] public void GridShearRemovesAReflectingShieldBeforeItsSingleHit()
        {
            var shear = BattleSkillPipeline.Find("tech-grid-shear");
            Assert.That((shear.Kind, shear.Target, shear.DeliveryMethod, shear.Effects.Delivery),
                Is.EqualTo((SkillKind.Ranged, SkillTarget.Opponent, SkillDeliveryMethod.EnemyActivation, SkillDelivery.Standard)));
            Assert.That((shear.PowerPercent, shear.MaxUses, shear.HitCount, shear.Effects.BreakShield),
                Is.EqualTo((82, 6, 1, true)));
            var battle = Lab(new[] { shear }, BattleSkills.Find("grass-leaf-dart"));
            int enemyHp = battle.EnemyHp;
            int damage = battle.PreviewSkillDamage(0);
            RaiseEnemyShield(battle, 500, 40);

            Assert.That(battle.TryUseSkill(0), Is.True);
            Assert.That(battle.LastPlayerHits, Is.EqualTo(1));
            Assert.That(battle.EnemyShield, Is.Zero);
            Assert.That(battle.LastPlayerShieldAbsorbed, Is.Zero);
            Assert.That(battle.LastPlayerReflected, Is.Zero);
            Assert.That(battle.LastPlayerDamage, Is.EqualTo(damage).And.GreaterThan(0));
            Assert.That(battle.EnemyHpAfterPlayerAction, Is.EqualTo(enemyHp - damage));
            Assert.That(battle.GetSkillUses(0), Is.EqualTo(5));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void UndertowCollapseUsesOneHitAndConsumesSoakedFromWaterloggedDrag(bool shielded)
        {
            var undertow = BattleSkillPipeline.Find(UndertowCollapseId);
            Assert.That((undertow.Kind, undertow.Target, undertow.DeliveryMethod, undertow.Effects.Delivery),
                Is.EqualTo((SkillKind.Ranged, SkillTarget.Opponent, SkillDeliveryMethod.AreaFormation, SkillDelivery.Area)));
            Assert.That((undertow.PowerPercent, undertow.MaxUses, undertow.HitCount, undertow.Effects.Exploits,
                undertow.Effects.ExploitBonusPercent, undertow.Effects.ConsumesCondition),
                Is.EqualTo((96, 8, 1, ElementalCondition.Soaked, 45, true)));
            var setup = BattleSkills.Find("water-waterlogged-drag");
            var reply = BattleSkills.Find("grass-leaf-dart");
            var player = new MonsterStats(500, 50, 20, 0);
            var enemy = new MonsterStats(300, 1, 20, 0);
            var plain = Lab(new[] { undertow }, reply, player, enemy, seed: 11);
            Assert.That(plain.TryUseSkill(0), Is.True);
            Assert.That(plain.LastPlayerCombo, Is.False);

            var combo = Lab(new[] { setup, undertow }, reply, player, enemy, seed: 11);
            Assert.That(combo.TryUseSkill(0), Is.True);
            Assert.That(combo.EnemyCondition, Is.EqualTo(ElementalCondition.Soaked));
            int enemyHp = combo.EnemyHp;
            int damage = combo.PreviewSkillDamage(1);
            Assert.That(damage, Is.GreaterThan(plain.LastPlayerDamage));
            Assert.That(combo.EnemyCondition, Is.EqualTo(ElementalCondition.Soaked), "Preview preserves Soaked.");
            if (shielded) RaiseEnemyShield(combo, 500);
            Assert.That(combo.TryUseSkill(1), Is.True);
            Assert.That(combo.LastPlayerHits, Is.EqualTo(1));
            Assert.That(combo.LastPlayerCombo, Is.True);
            Assert.That(combo.LastPlayerDamage, Is.EqualTo(shielded ? 0 : damage));
            Assert.That(combo.LastPlayerShieldAbsorbed, Is.EqualTo(shielded ? damage : 0));
            Assert.That(combo.EnemyHpAfterPlayerAction, Is.EqualTo(shielded ? enemyHp : enemyHp - damage));
            Assert.That(combo.EnemyCondition, Is.EqualTo(ElementalCondition.None));
            Assert.That(combo.GetSkillUses(0), Is.EqualTo(setup.MaxUses - 1));
            Assert.That(combo.GetSkillUses(1), Is.EqualTo(7));
        }

        [TestCase(199, 59, 58)]
        [TestCase(200, 60, 58)]
        [TestCase(201, 61, 47)]
        public void GeodeEruptionResolvesOneHitAndBoostsDamageAtOrBelowThirtyPercent(int enemyMaxHp, int remainingHp, int damage)
        {
            var geode = BattleSkillPipeline.Find("crystal-geode-eruption");
            Assert.That((geode.Kind, geode.Category, geode.DeliveryMethod, geode.HitCount),
                Is.EqualTo((SkillKind.Ranged, SkillCategory.Offensive, SkillDeliveryMethod.GroundEruption, 1)));
            var setup = BattleSkills.Find("dark-abyssal-orb");
            var reply = BattleSkills.Find("grass-leaf-dart");
            var battle = Lab(new[] { setup, geode }, reply, new MonsterStats(500, 50, 20, 0), new MonsterStats(enemyMaxHp, 1, 20, 0));
            Assert.That(battle.TryUseSkill(0), Is.True);
            Assert.That(battle.TryUseSkill(0), Is.True);
            Assert.That(battle.EnemyHp, Is.EqualTo(remainingHp));
            Assert.That(battle.PreviewSkillDamage(1), Is.EqualTo(damage));
            Assert.That(battle.TryUseSkill(1), Is.True);
            Assert.That(battle.LastPlayerHits, Is.EqualTo(1));
            Assert.That(battle.LastPlayerDamage, Is.EqualTo(damage));
            Assert.That(battle.EnemyHpAfterPlayerAction, Is.EqualTo(remainingHp - damage));
            Assert.That(battle.GetSkillUses(1), Is.EqualTo(6));
        }

        [TestCase(200, 0, 20, ElementalCondition.Mark)]
        [TestCase(200, 8, 12, ElementalCondition.Mark)]
        [TestCase(200, 44, 0, ElementalCondition.None)]
        [TestCase(20, 0, 20, ElementalCondition.None)]
        public void ShatterBloomMarksOnlyAfterDamageToASurvivingTarget(int enemyHp, int shield, int damage, ElementalCondition condition)
        {
            var bloom = BattleSkillPipeline.Find(ShatterBloomId);
            Assert.That((bloom.Kind, bloom.Category, bloom.DeliveryMethod, bloom.HitCount, bloom.Effects.ConditionTurns),
                Is.EqualTo((SkillKind.Ranged, SkillCategory.Hybrid, SkillDeliveryMethod.AreaFormation, 1, 2)));
            var reply = BattleSkills.Find("grass-leaf-dart");
            var battle = Lab(new[] { bloom }, reply, new MonsterStats(500, 50, 20, 0), new MonsterStats(enemyHp, 1, 20, 0));
            if (shield > 0) RaiseEnemyShield(battle, shield);

            Assert.That(battle.TryUseSkill(0), Is.True);
            Assert.That(battle.LastPlayerHits, Is.EqualTo(1));
            Assert.That(battle.LastPlayerDamage, Is.EqualTo(damage));
            Assert.That(battle.LastPlayerShieldAbsorbed, Is.EqualTo(Math.Min(shield, 20)));
            Assert.That(battle.LastPlayerDebuffBlocked, Is.EqualTo(shield >= 20));
            Assert.That(battle.LastPlayerDebuffApplied == true, Is.EqualTo(condition == ElementalCondition.Mark));
            Assert.That(battle.EnemyCondition, Is.EqualTo(condition));
            Assert.That(battle.EnemyConditionTurns, Is.EqualTo(condition == ElementalCondition.Mark ? 1 : 0));
            Assert.That(battle.GetSkillUses(0), Is.EqualTo(5));
        }

        [Test] public void ShatterBloomMarkMakesTheSameSliverStepRollCriticalAndIsSpent()
        {
            var bloom = BattleSkillPipeline.Find(ShatterBloomId);
            var payoff = BattleSkillPipeline.Find("glass-sliver-step");
            var reply = BattleSkills.Find("grass-leaf-dart");
            var player = new MonsterStats(500, 50, 20, 0);
            var enemy = new MonsterStats(200, 1, 20, 0);
            var marked = Lab(new[] { bloom, payoff }, reply, player, enemy);
            var ordinary = Lab(new[] { payoff }, reply, player, enemy);
            Assert.That(marked.TryUseSkill(0), Is.True);
            Assert.That(marked.EnemyCondition, Is.EqualTo(ElementalCondition.Mark));
            Assert.That(marked.TryUseSkill(1), Is.True);
            Assert.That(ordinary.TryUseSkill(0), Is.True);
            Assert.That(marked.LastPlayerCritical, Is.True);
            Assert.That(ordinary.LastPlayerCritical, Is.False);
            Assert.That(marked.LastPlayerDamage, Is.GreaterThan(ordinary.LastPlayerDamage));
            Assert.That(marked.EnemyCondition, Is.EqualTo(ElementalCondition.None));
        }

        [Test] public void EachNewSkillHasItsOwnDistinctMechanicOrNumbers()
        {
            var signature = Delivered(SkillDelivery.Area).Concat(Delivered(SkillDelivery.MultiHit)).Select(skill =>
            {
                var fx = skill.Effects;
                return string.Join("/", skill.Element, skill.Kind, skill.PowerPercent, skill.MaxUses, skill.UnlockLevel, fx.Hits, fx.PiercePercent,
                    fx.ShieldPiercePercent, fx.LifestealPercent, fx.CriticalBonusPoints, fx.FinisherBonusPercent, fx.BreakShield, fx.ConsumesPoison, fx.DisruptUses, fx.Delivery);
            }).ToArray();
            Assert.That(signature.Distinct().Count(), Is.EqualTo(signature.Length));
        }

        [Test] public void InvalidDeliveryCombinationsAreRejected()
        {
            var seed = SkillPrototypeCatalog.Load().Single(p => p.Record.name == "Quakeroot Ring").Record;
            void Reject(string label, Action<SkillPrototypeRecord> change)
            {
                var record = JsonUtility.FromJson<SkillPrototypeRecord>(JsonUtility.ToJson(seed));
                record.id = "proto-fixture-" + label;
                record.name = "Fixture " + label;
                change(record);
                string json = "{\"system\":\"AevarethSkillPrototypes\",\"version\":1,\"skills\":[" + JsonUtility.ToJson(record) + "]}";
                Assert.Throws<InvalidDataException>(() => SkillPrototypeCatalog.Parse(json), label);
            }
            Reject("area-direct", r => { r.category = "Direct"; r.animation += " returns and restores position"; });
            Reject("area-two-hits", r => r.hits = 2);
            Reject("multi-one-hit", r => { r.delivery = "MultiHit"; r.hits = 1; });
            Reject("area-buff", r => { r.category = "Buff"; r.power = 0; r.status = "Empower"; r.statusTurns = 3; r.shieldPierce = 0; });
            Reject("unknown", r => r.delivery = "Sweep");
        }

        [Test] public void ExistingSkillsKeepStandardDeliveryAndTheirOriginalKinds()
        {
            var delivered = BattleSkillPipeline.All.Where(skill => skill.Effects != null && skill.Effects.Delivery != SkillDelivery.Standard)
                .ToDictionary(s => s.Id, s => s.Effects.Delivery);
            foreach (var skill in BattleSkills.All)
            {
                // Produced Area and Multi-Hit skills keep their own delivery; every other production skill stays Standard.
                var expected = delivered.TryGetValue(skill.Id, out var delivery) ? delivery : SkillDelivery.Standard;
                Assert.That(skill.Effects?.Delivery ?? SkillDelivery.Standard, Is.EqualTo(expected), skill.Id);
            }
        }
    }
}

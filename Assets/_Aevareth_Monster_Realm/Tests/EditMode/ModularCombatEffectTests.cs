using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Aevareth.Adventure;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Aevareth.Tests.EditMode
{
    /// <summary>
    /// The modular effect engine and elemental combos, exercised through Editor lab battles with the wave-one prototypes.
    /// Fighters have no critical chance, so damage comparisons are exact; each pay-off is measured against an otherwise
    /// identical battle without its setup.
    /// </summary>
    public sealed class ModularCombatEffectTests
    {
        private readonly List<Object> _assets = new List<Object>();
        private Dictionary<string, BattleSkill> _prototypes;

        [OneTimeSetUp] public void LoadCatalog() => _prototypes = SkillPrototypeCatalog.Load().Concat(SkillPrototypeCatalog.Parse(SetupFixtures))
            .ToDictionary(p => p.Record.name, p => p.Skill);

        // Combo setups whose lab records were trimmed from the catalog on 2026-11-14. Their original rules are kept here as
        // test fixtures so the condition, curse, poison and replacement mechanics stay covered; they are not catalog skills.
        private static readonly string SetupFixtures = "{\"system\":\"AevarethSkillPrototypes\",\"version\":1,\"skills\":[" + string.Join(",",
            Fixture("proto-fixture-quarry-dust", "Quarry Dust", "Grass", "Debuff", 0, 10, 30, "Sunder", 3, "\"applies\":\"None\""),
            Fixture("proto-fixture-shadowsip", "Shadowsip", "Dark", "Ranged", 90, 20, 30, "None", 0, "\"applies\":\"None\",\"lifesteal\":30"),
            Fixture("proto-fixture-withering-curse", "Withering Curse", "Dark", "Debuff", 0, 10, 20, "None", 0, "\"applies\":\"Curse\",\"conditionTurns\":3"),
            Fixture("proto-fixture-blightdart", "Blightdart", "Poison", "Debuff", 60, 12, 10, "Poison", 3, "\"applies\":\"None\"")) + "]}";

        internal static string Fixture(string id, string name, string element, string category, int power, int uses, int unlock,
            string status, int statusTurns, string effects) =>
            "{\"id\":\"" + id + "\",\"name\":\"" + name + "\",\"element\":\"" + element + "\",\"category\":\"" + category +
            "\",\"readiness\":\"LogicOnly\",\"wave\":2,\"power\":" + power + ",\"uses\":" + uses + ",\"unlockLevel\":" + unlock +
            ",\"status\":\"" + status + "\",\"statusTurns\":" + statusTurns + ",\"behavior\":\"Standard\",\"hits\":1,\"exploits\":\"None\"," + effects +
            ",\"combos\":\"fixture\",\"counterplay\":\"fixture\",\"animation\":\"fixture\",\"camera\":\"fixture\",\"sfx\":\"fixture\",\"placeholder\":\"fixture\"}";

        [TearDown] public void DestroyFixtures()
        {
            foreach (var asset in _assets) Object.DestroyImmediate(asset);
            _assets.Clear();
        }

        private MonsterDefinition Monster(string id, MapElement element, int hp = 400)
        {
            var monster = ScriptableObject.CreateInstance<MonsterDefinition>();
            monster.Id = id; monster.DisplayName = id; monster.Element = element;
            monster.MaxHp = hp; monster.Attack = 30; monster.Defence = 12; monster.CritPercent = 0;
            _assets.Add(monster);
            return monster;
        }

        private BattleSkill P(string name) => _prototypes[name];
        private static BattleSkill Production(string id) => BattleSkills.Find(id);

        private BattleState Lab(BattleSkill[] player, params BattleSkill[] enemy) =>
            BattleLab.Create(Monster("hero", MapElement.Grass), Monster("foe", MapElement.Grass), 11, 20, 20, player,
                enemy.Length > 0 ? enemy : new[] { BattleSkillPipeline.Find("grass-grovebark-bulwark") });

        private static int Use(BattleState battle, int slot)
        {
            Assert.That(battle.TryUseSkill(slot), Is.True, battle.LastMessage);
            return battle.LastPlayerDamage;
        }

        [Test] public void OnlyTheFinishedVenomRuptureUsesProductionModularEffects()
        {
            var promoted = BattleSkillPipeline.Promoted.Where(id => BattleSkills.Find(id).Effects != null);
            var deferred=BattleSkills.All.Where(s=>s.Readiness==SkillReadiness.ReadyForVisualProduction&&s.Effects!=null).Select(s=>s.Id);
            Assert.That(BattleSkills.All.Where(skill => skill.Effects != null).Select(skill => skill.Id), Is.EqualTo(new[] { "poison-venom-rupture" }.Concat(promoted).Concat(deferred)),
                "Unpromoted prototypes remain isolated; every existing production skill retains its standard path.");
        }

        [Test] public void MultiHitPreviewAppliesDefencePerHitAndDoesNotInstallTheCondition()
        {
            var battle = Lab(new[] { P("Rimeshard Volley") });
            int hp = battle.EnemyHp, preview = battle.PreviewSkillDamage(0);
            Assert.That(battle.EnemyHp, Is.EqualTo(hp));
            Assert.That(battle.EnemyCondition, Is.EqualTo(ElementalCondition.None));
            Assert.That(battle.GetSkillUses(0), Is.EqualTo(P("Rimeshard Volley").MaxUses));
            Assert.That(preview, Is.EqualTo(Use(battle, 0)));
        }

        [Test] public void ClearvaultWardStartsAtItsOwnHpCapAndBreaksWithoutReflection()
        {
            var ward = Production("glass-clearvault-ward");
            Assert.That((ward.Element, ward.Kind, ward.Target, ward.DeliveryMethod, ward.EffectComponents),
                Is.EqualTo((MapElement.Glass, SkillKind.Shield, SkillTarget.Self, SkillDeliveryMethod.SelfActivation, SkillEffectComponents.Shield)));
            Assert.That((ward.ShieldHpPercent, ward.DurationHits, ward.HitCount, ward.MaxUses), Is.EqualTo((31, 2, 0, 3)));

            var attack = Production("grass-leaf-dart");
            var battle = BattleLab.Create(Monster("hero", MapElement.Glass), Monster("foe", MapElement.Grass), 11, 40, 40,
                new[] { ward }, new[] { attack }, playerStats: new MonsterStats(600, 40, 25, 0), enemyStats: new MonsterStats(700, 360, 25, 0));
            Assert.That(Use(battle, 0), Is.Zero);
            var applied = battle.StatusAfterPlayerAction(false);
            int capacity = battle.PlayerMaxHp * ward.ShieldHpPercent / 100;
            Assert.That(applied.Shield, Is.EqualTo(capacity));
            Assert.That(applied.ShieldHits, Is.EqualTo(2));
            Assert.That(battle.StatusAfterPlayerAction(true).Shield, Is.Zero);
            Assert.That(battle.GetSkillUses(0), Is.EqualTo(2));
            Assert.That(battle.LastEnemyShieldAbsorbed, Is.EqualTo(capacity));
            Assert.That(battle.LastEnemyDamage, Is.GreaterThan(0));
            Assert.That(battle.LastEnemyReflected, Is.Zero);
            Assert.That(battle.PlayerShield, Is.Zero);
            Assert.That(battle.PlayerShieldHits, Is.Zero);
        }

        [Test] public void ClearvaultWardBlocksSunderWhileAbsorbingTheApplyingAttack()
        {
            var ward = Production("glass-clearvault-ward");
            var sunder = Production("metal-anneal-crack");
            var battle = Lab(new[] { ward }, sunder);
            typeof(BattleState).GetProperty(nameof(BattleState.EnemyIntentSkill)).SetValue(battle, sunder);

            Assert.That(Use(battle, 0), Is.Zero);
            Assert.That(battle.LastEnemySkill, Is.SameAs(sunder));
            Assert.That(battle.LastEnemyDebuffBlocked, Is.True);
            Assert.That(battle.GetStatusHits(false, StatusKind.Sunder), Is.Zero);
            Assert.That(battle.LastEnemyShieldAbsorbed, Is.Positive);
            Assert.That(battle.LastEnemyDamage, Is.Zero);
            Assert.That(battle.PlayerShield, Is.EqualTo(battle.PlayerMaxHp * ward.ShieldHpPercent / 100 - battle.LastEnemyShieldAbsorbed));
            Assert.That(battle.PlayerShieldHits, Is.EqualTo(1));
        }

        [Test] public void WaterSoakedAmplifiesElectricAndTidecallArcConsumesIt()
        {
            var combo = Lab(new[] { P("Waterlogged Drag"), P("Tidecall Arc") });
            Use(combo, 0);
            Assert.That(combo.EnemyCondition, Is.EqualTo(ElementalCondition.Soaked));
            int amplified = Use(combo, 1);
            Assert.That(combo.LastPlayerCombo, Is.True);
            Assert.That(combo.EnemyCondition, Is.EqualTo(ElementalCondition.None), "The combo consumes Soaked.");
            int plain = Use(Lab(new[] { P("Waterlogged Drag"), P("Tidecall Arc") }), 1);
            Assert.That(amplified, Is.InRange(plain * 1.55, plain * 2.0), "Soaked (+30%) and the exploit (+35%) stack once; bonuses scale offence before defence.");
        }

        [Test] public void FireBurnTicksEachRoundAndEmberwakeGaleConsumesIt()
        {
            var moves = new[] { Production("fire-flarecaster-salvo"), P("Emberwake Gale") };
            var reply = Production("grass-leaf-dart");
            var combo = Lab(moves, reply);
            Use(combo, 0);
            Assert.That(combo.EnemyCondition, Is.EqualTo(ElementalCondition.Burn));
            Assert.That(combo.LastEnemyBurnDamage, Is.EqualTo(Math.Max(1, combo.EnemyMaxHp / 20)), "Burn deals 5% of maximum HP at the round's end.");
            int finisher = Use(combo, 1);
            Assert.That(combo.LastPlayerCombo, Is.True);
            Assert.That(combo.EnemyCondition, Is.EqualTo(ElementalCondition.None));
            Assert.That(combo.LastEnemyBurnDamage, Is.Zero, "A consumed Burn no longer ticks.");
            int plain = Use(Lab(moves, reply), 1);
            Assert.That(finisher, Is.InRange(plain * 1.3, plain * 1.6));
        }

        [TestCase("water-breakwater-tsunami", "air-hurricane-eye", ElementalCondition.Soaked, 2)]
        [TestCase("fire-flarecaster-salvo", "fire-molten-fault", ElementalCondition.Burn, 0)]
        public void LargeFormationsCanSpendTheirElementalSetup(string setupId, string payoffId, ElementalCondition condition, int conditionHits)
        {
            var setup = Production(setupId);
            var payoff = Production(payoffId);
            var reply = Production("grass-leaf-dart");
            var battle = Lab(new[] { setup, payoff }, reply);
            Use(battle, 0);
            Assert.That(battle.EnemyCondition, Is.EqualTo(condition));
            Assert.That(battle.EnemyConditionHits, Is.EqualTo(conditionHits));
            int amplified = Use(battle, 1);
            Assert.That(battle.LastPlayerCombo, Is.True);
            Assert.That(battle.EnemyCondition, Is.EqualTo(ElementalCondition.None));
            Assert.That(battle.LastPlayerHits, Is.EqualTo(1));
            Assert.That(battle.GetSkillUses(1), Is.EqualTo(payoff.MaxUses - 1));
            Assert.That(amplified, Is.GreaterThan(Use(Lab(new[] { payoff }, reply), 0)));
        }

        [Test] public void ThunderheadHitsOnceAndAppliesShock()
        {
            var thunder = Production("electric-thunderhead-verdict");
            var battle = Lab(new[] { thunder }, Production("grass-leaf-dart"));
            Assert.That(Use(battle, 0), Is.Positive);
            Assert.That(battle.LastPlayerHits, Is.EqualTo(1));
            Assert.That(battle.EnemyCondition, Is.EqualTo(ElementalCondition.Shock));
            Assert.That(battle.EnemyConditionTurns, Is.EqualTo(1));
        }

        [Test] public void GravewakeTakesOneExtraUseFromTheOpponentsMove()
        {
            var phantom = Production("dark-gravewake-phantom");
            var reply = Production("grass-leaf-dart");
            var battle = Lab(new[] { phantom }, reply);
            Assert.That(Use(battle, 0), Is.Positive);
            Assert.That(battle.LastPlayerDisrupted, Is.EqualTo(1));
            StringAssert.Contains((reply.MaxUses - 2) + "/", battle.EnemyIntent);
        }

        [TestCase("fire-flarecaster-salvo", "air-emberwake-gale", ElementalCondition.Burn, true)]
        [TestCase("fire-flarecaster-salvo", "fire-pyreclaw-swipe", ElementalCondition.Burn, false)]
        [TestCase("electric-chainspark-lash", "electric-voltstride-knee", ElementalCondition.Shock, true)]
        [TestCase("ice-rimeshard-volley", "ice-glacier-needle", ElementalCondition.Frostbite, true)]
        public void PublishedComboSurvivesPartySwitchAndResolvesFromLegalLoadouts(
            string setupId, string payoffId, ElementalCondition condition, bool consumes)
        {
            var setup = Production(setupId);
            var payoff = Production(payoffId);
            var families = ElementalLearnsetTests.LoadPublishedMonsters();
            var lead = families.First(m => m.Element == setup.Element && SkillLearning.UnlockLevel(m, setup) > 0);
            var reserve = families.First(m => m != lead && m.Element == payoff.Element && SkillLearning.UnlockLevel(m, payoff) > 0);
            int leadLevel = SkillLearning.UnlockLevel(lead, setup);
            int reserveLevel = SkillLearning.UnlockLevel(reserve, payoff);
            var enemy = Monster("combo-target", MapElement.Grass);
            var enemyMove = Production("grass-leaf-dart");
            enemy.SkillProgression = new[] { enemyMove.Id };
            var stats = new MonsterStats(1500, 100, 30, 0);
            var battle = new BattleState(lead, enemy, false, 11, leadLevel, 50, playerStats: stats,
                enemyStats: stats, equippedSkills: new[] { setup }, enemyEquipment: new[] { enemyMove });
            battle.ConfigurePlayerParty(new[] {
                new BattlePartyMember(lead, leadLevel, stats.MaxHp, stats, new[] { setup }),
                new BattlePartyMember(reserve, reserveLevel, stats.MaxHp, stats, new[] { payoff })
            });

            Assert.That(battle.TryUseSkill(0), Is.True);
            Assert.That(battle.LastPlayerHits, Is.EqualTo(3));
            Assert.That(battle.GetPartySkillUses(0, 0), Is.EqualTo(setup.MaxUses - 1));
            Assert.That(battle.EnemyCondition, Is.EqualTo(condition));
            Assert.That(battle.EnemyConditionTurns, Is.EqualTo(2));
            Assert.That(battle.TrySwitchPlayer(1), Is.True);
            Assert.That(battle.EnemyConditionTurns, Is.EqualTo(1));
            Assert.That(battle.TryUseSkill(0), Is.True);
            Assert.That(battle.LastPlayerCombo, Is.True);
            Assert.That(battle.GetPartySkillUses(1, 0), Is.EqualTo(payoff.MaxUses - 1));
            if (condition == ElementalCondition.Burn)
                Assert.That(battle.LastEnemyBurnDamage, Is.EqualTo(consumes ? 0 : stats.MaxHp / 20),
                    "Only the consuming attack prevents the final scheduled Burn tick.");
            Assert.That(battle.EnemyCondition, Is.EqualTo(ElementalCondition.None));
        }

        [TestCase("fire-flarecaster-salvo")]
        [TestCase("electric-chainspark-lash")]
        public void FullyAbsorbedSetupDoesNotApplyItsCondition(string setupId)
        {
            var shield = Production("grass-root-aegis");
            var battle = BattleLab.Create(Monster("hero", MapElement.Grass), Monster("guard", MapElement.Grass),
                11, 50, 50, new[] { Production("dark-abyssal-orb"), Production(setupId) }, new[] { shield },
                EnemyStrategy.Guardian, playerStats: new MonsterStats(800, 40, 30, 0),
                enemyStats: new MonsterStats(400, 5, 20, 0));
            for (int turn = 0; turn < 8 && battle.EnemyShield == 0; turn++) Use(battle, 0);
            Assert.That(battle.EnemyShield, Is.GreaterThan(0));
            Assert.That(Use(battle, 1), Is.Zero);
            Assert.That(battle.LastPlayerHits, Is.EqualTo(3));
            Assert.That(battle.EnemyCondition, Is.EqualTo(ElementalCondition.None));
            Assert.That(battle.LastPlayerDebuffBlocked, Is.True);
            Assert.That(battle.LastPlayerDebuffApplied, Is.Null);
        }

        [Test] public void LandRootedStrengthensDirectStrikesOnly()
        {
            var direct = Production("electric-lightning-dash");
            var ranged = Production("grass-leaf-dart");
            var rooted = Lab(new[] { P("Bramblequake Stomp"), direct, ranged });
            Use(rooted, 0);
            Assert.That(rooted.EnemyCondition, Is.EqualTo(ElementalCondition.Rooted));
            int rootedDirect = Use(rooted, 1);
            int plainDirect = Use(Lab(new[] { P("Bramblequake Stomp"), direct, ranged }), 1);
            Assert.That(rootedDirect, Is.GreaterThan(plainDirect), "Direct strikes meet 30% less defence.");
            var rangedCase = Lab(new[] { P("Bramblequake Stomp"), direct, ranged });
            Use(rangedCase, 0);
            int rootedRanged = Use(rangedCase, 2);
            Assert.That(rootedRanged, Is.EqualTo(Use(Lab(new[] { P("Bramblequake Stomp"), direct, ranged }), 2)), "Ranged attacks are unaffected.");
        }

        [Test] public void IceFrostbiteLetsPiercingIgnoreAllDefenceAndMultiHitsAreCounted()
        {
            var piercing = Production("grass-seed-lance");
            var frost = Lab(new[] { P("Rimeshard Volley"), piercing });
            Use(frost, 0);
            Assert.That(frost.LastPlayerHits, Is.EqualTo(3), "Three confirmed gameplay hits.");
            Assert.That(frost.EnemyCondition, Is.EqualTo(ElementalCondition.Frostbite));
            int pierced = Use(frost, 1);
            Assert.That(pierced, Is.GreaterThan(Use(Lab(new[] { P("Rimeshard Volley"), piercing }), 1)));
        }

        [Test] public void PoisonChargesFuelVenomRuptureAndEnd()
        {
            var venom = Lab(new[] { P("Blightdart"), P("Venom Rupture") });
            Use(venom, 0);
            Assert.That(venom.GetStatusHits(true, StatusKind.Poison) + venom.GetStatusTurns(true, StatusKind.Poison), Is.GreaterThan(0));
            int burst = Use(venom, 1);
            Assert.That(venom.LastPlayerCombo, Is.True);
            Assert.That(venom.GetStatusHits(true, StatusKind.Poison) + venom.GetStatusTurns(true, StatusKind.Poison), Is.Zero, "The charges are consumed.");
            int plain = Use(Lab(new[] { P("Blightdart"), P("Venom Rupture") }), 1);
            Assert.That(burst, Is.InRange(plain * 1.2, plain * 1.6), "At most three charges, 12% each.");
        }

        [Test] public void DarkCurseHalvesTheVictimsHealing()
        {
            var lifesteal = P("Shadowsip");
            var cursed = Lab(new[] { P("Hexfang Bite") }, lifesteal);
            Use(cursed, 0);
            Assert.That(cursed.EnemyCondition, Is.EqualTo(ElementalCondition.Curse));
            Assert.That(cursed.LastEnemySkill, Is.SameAs(lifesteal));
            int missing = cursed.EnemyMaxHp - cursed.EnemyHpAfterPlayerAction;
            Assert.That(cursed.LastEnemyHealing, Is.EqualTo(Math.Min(missing, cursed.LastEnemyDamage * 30 / 100 / 2)), "A Curse halves lifesteal.");
        }

        [TestCase(false)]
        [TestCase(true)]
        public void WyrmcoilJudgmentLifestealUsesOnlyHpDamage(bool fullyShielded)
        {
            var judgment = BattleSkillPipeline.Find("dragonic-wyrmcoil-judgment");
            Assert.That((judgment.Kind, judgment.Target, judgment.DeliveryMethod, judgment.Effects.Delivery),
                Is.EqualTo((SkillKind.Ranged, SkillTarget.Opponent, SkillDeliveryMethod.SummonedAttack, SkillDelivery.Standard)));
            Assert.That((judgment.PowerPercent, judgment.MaxUses, judgment.HitCount, judgment.Effects.LifestealPercent),
                Is.EqualTo((125, 7, 1, 25)));
            var foe = Production(fullyShielded ? "grass-root-aegis" : "grass-leaf-dart");
            var battle = BattleLab.Create(Monster("hero", MapElement.Grass), Monster("foe", MapElement.Grass),
                11, 50, 50, new[] { Production("dark-abyssal-orb"), judgment }, new[] { foe },
                fullyShielded ? EnemyStrategy.Guardian : EnemyStrategy.Balanced,
                playerStats: new MonsterStats(800, 40, 30, 0),
                enemyStats: new MonsterStats(400, fullyShielded ? 5 : 80, 20, 0));
            Use(battle, 0);
            if (fullyShielded)
            {
                for (int turn = 1; turn < 8 && battle.EnemyShield == 0; turn++) Use(battle, 0);
                Assert.That(battle.EnemyShield, Is.Positive);
            }

            int oldPlayerHp = battle.PlayerHp, oldEnemyHp = battle.EnemyHp;
            int missing = battle.PlayerMaxHp - oldPlayerHp;
            Assert.That(missing, Is.Positive);
            int damage = Use(battle, 1);
            Assert.That(battle.LastPlayerHits, Is.EqualTo(1));
            Assert.That(battle.GetSkillUses(1), Is.EqualTo(6));
            if (fullyShielded)
            {
                Assert.That(damage, Is.Zero);
                Assert.That(battle.LastPlayerShieldAbsorbed, Is.Positive);
            }
            else
                Assert.That(damage, Is.GreaterThanOrEqualTo(4));
            int healed = Math.Min(missing, damage * 25 / 100);
            Assert.That(battle.LastPlayerHealing, Is.EqualTo(healed));
            Assert.That(battle.PlayerHpAfterPlayerAction, Is.EqualTo(oldPlayerHp + healed));
            Assert.That(battle.EnemyHpAfterPlayerAction, Is.EqualTo(oldEnemyHp - damage));
        }

        [Test] public void AlloyReforgeCleansesBeforeHealingAndSpendsOneUse()
        {
            var reforge = BattleSkillPipeline.Find("metal-alloy-reforge");
            Assert.That((reforge.Kind, reforge.Status, reforge.Target, reforge.DeliveryMethod, reforge.PowerPercent),
                Is.EqualTo((SkillKind.Buff, StatusKind.None, SkillTarget.Self, SkillDeliveryMethod.SelfActivation, 0)));
            Assert.That((reforge.MaxUses, reforge.Effects.SelfHealPercent, reforge.Effects.CleanseSelf), Is.EqualTo((4, 16, true)));
            Assert.That(reforge.EffectComponents, Is.EqualTo(SkillEffectComponents.Healing | SkillEffectComponents.StatusRemoval));
            var battle = BattleLab.Create(Monster("hero", MapElement.Grass), Monster("foe", MapElement.Grass),
                11, 20, 20, new[] { Production("grass-leaf-dart"), reforge }, new[] { P("Hexfang Bite") },
                playerStats: new MonsterStats(500, 50, 20, 0), enemyStats: new MonsterStats(800, 100, 20, 0));
            Use(battle, 0);
            Assert.That(battle.PlayerCondition, Is.EqualTo(ElementalCondition.Curse));
            int oldPlayerHp = battle.PlayerHp, oldEnemyHp = battle.EnemyHp;
            int healingLimit = battle.PlayerMaxHp * 16 / 100;
            Assert.That(battle.PlayerMaxHp - oldPlayerHp, Is.GreaterThanOrEqualTo(healingLimit),
                "There is room to observe the full heal before the opponent can attack again.");

            Assert.That(Use(battle, 1), Is.Zero);
            Assert.That(battle.LastPlayerHits, Is.Zero);
            Assert.That(battle.StatusAfterPlayerAction(false).Condition, Is.EqualTo(ElementalCondition.None));
            Assert.That(battle.LastPlayerHealing, Is.EqualTo(healingLimit));
            Assert.That(battle.PlayerHpAfterPlayerAction, Is.EqualTo(oldPlayerHp + healingLimit));
            Assert.That(battle.EnemyHpAfterPlayerAction, Is.EqualTo(oldEnemyHp));
            Assert.That(battle.GetSkillUses(1), Is.EqualTo(3));
        }

        [Test] public void DawnpetalMendRestoresHealthWithoutReplacingAnExistingGuard()
        {
            var mend = P("Dawnpetal Mend");
            Assert.That(mend.Category, Is.EqualTo(SkillCategory.Recovery));
            Assert.That(mend.Target, Is.EqualTo(SkillTarget.Self));
            Assert.That(mend.EffectComponents, Is.EqualTo(SkillEffectComponents.Healing));
            var battle = Lab(new[] { mend, BattleSkillPipeline.Find("grass-grovebark-bulwark") }, Production("grass-leaf-dart"));
            Use(battle, 1);
            int guard = battle.GetStatusHits(false, StatusKind.Guard);
            Assert.That(guard, Is.Positive);
            int missing = battle.PlayerMaxHp - battle.PlayerHp;
            Assert.That(missing, Is.Positive);
            Assert.That(Use(battle, 0), Is.Zero);
            Assert.That(battle.LastPlayerHealing, Is.EqualTo(Math.Min(missing, battle.PlayerMaxHp * 17 / 100)));
            Assert.That(battle.StatusAfterPlayerAction(false).Hits(StatusKind.Guard), Is.EqualTo(guard));
            Assert.That(battle.GetSkillUses(0), Is.EqualTo(2));
        }

        [Test] public void CurseHalvesTheRetainedDawnpetalMendInTheLab()
        {
            var battle = Lab(new[] { BattleSkillPipeline.Find("grass-dawnpetal-mend") }, P("Hexfang Bite"));
            Use(battle, 0);
            Assert.That(battle.PlayerCondition, Is.EqualTo(ElementalCondition.Curse));
            int missing = battle.PlayerMaxHp - battle.PlayerHp;
            Assert.That(missing, Is.Positive);
            Use(battle, 0);
            Assert.That(battle.LastPlayerHealing, Is.EqualTo(Math.Min(missing, battle.PlayerMaxHp * 17 / 100 / 2)));
        }

        [Test] public void LightPurgeCleansesACurseBeforeItsBuffAndRecovery()
        {
            var battle = Lab(new[] { P("Dawnward Purge") }, P("Withering Curse"));
            Use(battle, 0);
            Assert.That(battle.PlayerCondition, Is.EqualTo(ElementalCondition.Curse), "The opponent's Dark setup lands.");
            Use(battle, 0);
            StringAssert.Contains("was cleansed", battle.LastMessage);
            Assert.That(battle.GetStatusHits(false, StatusKind.Guard) + battle.GetStatusTurns(false, StatusKind.Guard), Is.GreaterThan(0));
        }

        [Test] public void PsychicMarkIsSpentByTheNextHitAndDisruptionTakesOneUse()
        {
            var foe = Production("grass-leaf-dart");
            var battle = Lab(new[] { P("Psyshard Sigil"), Production("grass-leaf-dart") }, foe);
            Use(battle, 0);
            Assert.That(battle.EnemyCondition, Is.EqualTo(ElementalCondition.Mark));
            Assert.That(battle.LastPlayerDisrupted, Is.EqualTo(1));
            StringAssert.Contains("/" + foe.MaxUses + " uses", battle.EnemyIntent);
            StringAssert.Contains((foe.MaxUses - 2) + "/", battle.EnemyIntent, "One disrupted use plus one cast.");
            Use(battle, 1);
            Assert.That(battle.EnemyCondition, Is.EqualTo(ElementalCondition.None), "The next landed hit spends the mark.");
        }

        [Test] public void AReflectingShieldReturnsPartOfAbsorbedDamageOnce()
        {
            var shield = Production("poison-thornshell-ward");
            var battle = Lab(new[] { shield }, Production("grass-leaf-dart"));
            Use(battle, 0);
            Assert.That(battle.LastEnemyShieldAbsorbed, Is.GreaterThan(0));
            Assert.That(battle.LastEnemyReflected, Is.EqualTo(Math.Max(1, battle.LastEnemyShieldAbsorbed * shield.Effects.ReflectPercent / 100)));
            Assert.That(battle.EnemyHp, Is.EqualTo(battle.EnemyHpAfterPlayerAction - battle.LastEnemyReflected), "Reflection is direct and never chains.");
        }

        [Test] public void ConditionsAndDebuffStatusesReplaceEachOther()
        {
            // An opponent that only attacks: its own buff would (correctly) replace whatever debuff it carries.
            var battle = Lab(new[] { P("Bramblequake Stomp"), P("Quarry Dust") }, Production("grass-leaf-dart"));
            Use(battle, 0);
            Assert.That(battle.EnemyCondition, Is.EqualTo(ElementalCondition.Rooted));
            Use(battle, 1);
            Assert.That(battle.EnemyCondition, Is.EqualTo(ElementalCondition.None), "Sunder replaces the condition.");
            Assert.That(battle.GetStatusHits(true, StatusKind.Sunder) + battle.GetStatusTurns(true, StatusKind.Sunder), Is.GreaterThan(0));
            Use(battle, 0);
            Assert.That(battle.EnemyCondition, Is.EqualTo(ElementalCondition.Rooted));
            Assert.That(battle.GetStatusHits(true, StatusKind.Sunder) + battle.GetStatusTurns(true, StatusKind.Sunder), Is.Zero, "The condition replaces Sunder.");
        }

        [Test] public void IdenticalLabBattlesResolveIdentically()
        {
            var skills = new[] { P("Hexfang Bite"), P("Rimeshard Volley"), P("Psyshard Sigil"), P("Venom Rupture") };
            var first = Lab(skills, P("Shadowsip"), P("Cinder Brand"));
            var second = Lab(skills, P("Shadowsip"), P("Cinder Brand"));
            for (int turn = 0; turn < 6 && !first.IsOver; turn++)
            {
                Use(first, turn % 4); Use(second, turn % 4);
                Assert.That(second.PlayerHp, Is.EqualTo(first.PlayerHp)); Assert.That(second.EnemyHp, Is.EqualTo(first.EnemyHp));
                Assert.That(second.EnemyCondition, Is.EqualTo(first.EnemyCondition)); Assert.That(second.LastMessage, Is.EqualTo(first.LastMessage));
            }
        }

        [Test] public void EffectValuesOutsideTheirBoundsAreRejected()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new SkillEffects(hits: 5));
            Assert.Throws<ArgumentOutOfRangeException>(() => new SkillEffects(lifestealPercent: 51));
            Assert.Throws<ArgumentOutOfRangeException>(() => new SkillEffects(reflectPercent: 41));
            Assert.Throws<ArgumentOutOfRangeException>(() => new SkillEffects(applies: ElementalCondition.Burn, conditionTurns: 5));
            Assert.Throws<ArgumentException>(() => new SkillEffects(finisherThresholdPercent: 30));
            Assert.Throws<ArgumentException>(() => new SkillEffects(consumesCondition: true));
            Assert.That(SkillEffects.MaxBonusPercent, Is.EqualTo(60), "Every combined power bonus is capped.");
        }

        [Test] public void LegacyDrainAndModularLifestealShareTheSameLimit()
        {
            string record = Fixture("proto-fixture-siphon", "Siphon", "Dark", "Ranged", 90, 10, 1, "None", 0,
                "\"applies\":\"None\",\"lifesteal\":30").Replace("\"behavior\":\"Standard\"", "\"behavior\":\"Drain\"");
            const string start = "{\"system\":\"AevarethSkillPrototypes\",\"version\":1,\"skills\":[";
            Assert.That(SkillPrototypeCatalog.Parse(start + record + "]}").Single().Skill.Category, Is.EqualTo(SkillCategory.Hybrid));
            Assert.Throws<InvalidDataException>(() => SkillPrototypeCatalog.Parse(start + record.Replace("\"lifesteal\":30", "\"lifesteal\":31") + "]}"));
        }

        [TestCase("\"selfHeal\":10")]
        [TestCase("\"cleanseSelf\":true")]
        public void OpponentTargetedCastsRejectUnresolvedSelfSupport(string effect)
        {
            string record = Fixture("proto-fixture-disruption", "Disruption", "Dark", "Debuff", 0, 10, 1, "Weaken", 2,
                "\"applies\":\"None\"," + effect);
            Assert.Throws<InvalidDataException>(() => SkillPrototypeCatalog.Parse(
                "{\"system\":\"AevarethSkillPrototypes\",\"version\":1,\"skills\":[" + record + "]}"));
        }

        [Test] public void OlderBattleCheckpointsWithoutConditionFieldsStayValid()
        {
            var valid = typeof(BattleFighterSnapshot).GetMethod("Valid", BindingFlags.Instance | BindingFlags.NonPublic);
            var legacy = JsonUtility.FromJson<BattleFighterSnapshot>("{\"hp\":10,\"energy\":60,\"shield\":0,\"shieldTurns\":0,\"statuses\":[0,0,0,0,0,0,0]}");
            Assert.That(legacy.condition, Is.Zero);
            Assert.That((bool)valid.Invoke(legacy, new object[] { false }), Is.True, "A checkpoint saved before conditions still resumes.");
            var burning = JsonUtility.FromJson<BattleFighterSnapshot>("{\"hp\":10,\"energy\":60,\"statuses\":[0,0,0,0,0,0,0],\"condition\":1,\"conditionTurns\":2}");
            Assert.That((bool)valid.Invoke(burning, new object[] { false }), Is.True);
            foreach (string corrupt in new[]
                     {
                         "{\"hp\":10,\"energy\":60,\"statuses\":[0,0,0,0,0,0,0],\"condition\":9,\"conditionTurns\":2}",
                         "{\"hp\":10,\"energy\":60,\"statuses\":[0,0,0,0,0,0,0],\"condition\":1,\"conditionTurns\":0}",
                         "{\"hp\":10,\"energy\":60,\"statuses\":[0,0,0,0,0,0,0],\"shieldReflect\":20}"
                     })
                Assert.That((bool)valid.Invoke(JsonUtility.FromJson<BattleFighterSnapshot>(corrupt), new object[] { false }), Is.False, corrupt);
        }
    }
}

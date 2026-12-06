using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Aevareth.Adventure;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Aevareth.Tests.EditMode
{
    /// <summary>Checks the developer-only catalog, original definitions and isolated candidates in the battle lab.</summary>
    public sealed class SkillPrototypeCatalogTests
    {
        private static readonly string[] ElementNames = { "Grass", "Air", "Electric", "Fire", "Ice", "Water", "Dark", "Light", "Poison", "Psychic" };
        private IReadOnlyList<SkillPrototype> _catalog;
        private readonly List<Object> _assets = new List<Object>();

        [OneTimeSetUp] public void Load() => _catalog = SkillPrototypeCatalog.Load();

        [TearDown] public void DestroyFixtures()
        {
            foreach (var asset in _assets) Object.DestroyImmediate(asset);
            _assets.Clear();
        }

        [Test] public void OriginalNinetyFourDefinitionsKeepTheirShapeAlongsideNewPreparations()
        {
            Assert.That(_catalog.Count(p => p.Record.wave < 14), Is.EqualTo(145));
            var original = _catalog.Where(p => p.Record.wave < 4).ToArray();
            Assert.That(original, Has.Length.EqualTo(94));
            var byKind = original.GroupBy(p => p.Skill.Kind).ToDictionary(g => g.Key, g => g.Count());
            Assert.That(byKind[SkillKind.Ranged], Is.EqualTo(38)); Assert.That(byKind[SkillKind.Direct], Is.EqualTo(25));
            Assert.That(byKind[SkillKind.Buff], Is.EqualTo(10)); Assert.That(byKind[SkillKind.Debuff], Is.EqualTo(9));
            Assert.That(byKind[SkillKind.Shield], Is.EqualTo(12));
            var expectedByElement = new Dictionary<string, int>
            {
                ["Grass"] = 7, ["Air"] = 8, ["Electric"] = 8, ["Fire"] = 8, ["Ice"] = 8,
                ["Water"] = 7, ["Dark"] = 8, ["Light"] = 7, ["Poison"] = 7, ["Psychic"] = 8,
                ["Land"] = 6, ["Dragonic"] = 6, ["Mythic"] = 6,
            };
            foreach (string element in expectedByElement.Keys)
                Assert.That(original.Count(p => p.Record.element == element), Is.EqualTo(expectedByElement[element]), element);
            Assert.That(_catalog.Select(p => p.Skill.Id).Distinct().Count(), Is.EqualTo(_catalog.Count));
            Assert.That(_catalog.Select(p => p.Skill.DisplayName).Distinct().Count(), Is.EqualTo(_catalog.Count));
            Assert.That(_catalog.Select(p => p.Record.animation).Distinct().Count(), Is.EqualTo(_catalog.Count), "Every skill has its own choreography.");
            foreach (var prototype in _catalog)
            {
                Assert.That(prototype.Readiness, Is.Not.EqualTo(SkillReadiness.ProductionReady));
                Assert.That(prototype.Skill.EnergyCost, Is.Zero, "Usage counts only, never energy.");
                Assert.That(prototype.Skill.Description, Is.Not.Empty);
                Assert.That(prototype.Record.sfx, Does.Contain("Five original phases"));
                if (prototype.Skill.Kind == SkillKind.Direct) StringAssert.Contains("returns and restores position", prototype.Record.animation);
                if (prototype.Skill.Kind != SkillKind.Ranged) continue;
                string anchorDescription = prototype.Skill.Id switch
                {
                    "proto-water-waterlogged-drag" or "proto-psychic-thought-siphon" => "target stays independently positioned",
                    "proto-metal-anneal-crack" or "proto-tech-offset-scan" => "anchored",
                    _ when prototype.Record.animation.Contains("stays at its battle anchor") => "stays at its battle anchor",
                    _ => "stays at its anchor"
                };
                StringAssert.Contains(anchorDescription, prototype.Record.animation, prototype.Skill.Id);
            }
        }

        [Test] public void WaveOneHoldsTheExpectedPrototypesPerElementAllReadyForVisualProductionOrPromoted()
        {
            var wave = _catalog.Where(p => p.Record.wave == 1).ToArray();
            Assert.That(wave.Length, Is.EqualTo(75));
            Assert.That(_catalog.Where(p => p.Record.wave != 1 && p.Record.wave < 4).Select(p => p.Record.id),
                Is.EqualTo(new[] { "proto-land-leafsplit-volley" }.Concat(_catalog.Where(p => p.Record.wave == 3).Select(p => p.Record.id))),
                "The original waves retain Leafsplit Volley and the eighteen native entries; wave four is isolated preparation.");
            var expectedByElement = new Dictionary<string, int>
            {
                ["Grass"] = 6, ["Air"] = 8, ["Electric"] = 8, ["Fire"] = 8, ["Ice"] = 8,
                ["Water"] = 7, ["Dark"] = 8, ["Light"] = 7, ["Poison"] = 7, ["Psychic"] = 8,
            };
            foreach (string element in ElementNames) Assert.That(wave.Count(p => p.Record.element == element), Is.EqualTo(expectedByElement[element]), element);
            // Promotion owns runtime production; the lab readiness value remains the authored record status. Both
            // ReadyForVisualProduction and Tested records are valid once their promoted id is in the roster.
            Assert.That(_catalog.Count(p => p.Record.wave == 3), Is.EqualTo(18));
            foreach (string element in new[] { "Land", "Dragonic", "Mythic" })
                Assert.That(_catalog.Count(p => p.Record.wave == 3 && p.Record.element == element), Is.EqualTo(6), element);
            var promoted = new[] { "proto-poison-venom-rupture" }.Concat(BattleSkillPipeline.Promoted.Select(BattleSkillPipeline.PrototypeIdOf)).ToArray();
            Assert.That(promoted, Is.SubsetOf(_catalog.Select(p => p.Record.id)));
            Assert.That(wave.All(p => p.Readiness == SkillReadiness.ReadyForVisualProduction || p.Readiness == SkillReadiness.Tested), Is.True);
            var tested = typeof(ModularCombatEffectTests).GetMethods().SelectMany(m => m.GetCustomAttributes(typeof(TestAttribute), false).Length > 0 ? new[] { m } : Array.Empty<MethodInfo>()).Count();
            Assert.That(tested, Is.GreaterThanOrEqualTo(10), "The original wave-one mechanics have dedicated lab tests.");
        }

        [Test] public void FiveIndividualElementsKeepTheirAuthoredStarterLineupsInTheLab()
        {
            var newDesigns = _catalog.Where(p => p.Record.wave == 5).ToArray();
            Assert.That(newDesigns, Has.Length.EqualTo(15));
            foreach (var element in new[] { MapElement.Wood, MapElement.Metal, MapElement.Glass, MapElement.Crystal, MapElement.Tech })
            {
                var starterRoles = (SkillKind[])Enum.GetValues(typeof(SkillKind));
                if (element is MapElement.Metal or MapElement.Tech)
                    starterRoles[(int)SkillKind.Debuff] = SkillKind.Ranged;
                var group = _catalog.Where(p => p.Skill.Element == element && p.Record.wave is 4 or 5 or 7).ToArray();
                Assert.That(group.Select(p => p.Skill.Kind), Is.EquivalentTo(starterRoles), element.ToString());
                Assert.That(group.Single(p => p.Skill.UnlockLevel == 1).Skill.Kind, Is.EqualTo(SkillKind.Ranged));
            }
        }

        [Test] public void SixMissingElementsHaveOneIsolatedPrototypeEach()
        {
            var expected = new[]
            {
                ("proto-metal-seam-wedge", MapElement.Metal, SkillKind.Direct, 120, 15, 10),
                ("proto-crystal-facet-alignment", MapElement.Crystal, SkillKind.Buff, 0, 5, 5),
                ("proto-wood-sapwood-mend", MapElement.Wood, SkillKind.Buff, 0, 3, 15),
                ("proto-glass-razor-refract", MapElement.Glass, SkillKind.Ranged, 85, 25, 1),
                ("proto-hybrid-graft-draw", MapElement.Hybrid, SkillKind.Direct, 110, 15, 10),
                ("proto-tech-pulse-jammer", MapElement.Tech, SkillKind.Ranged, 75, 20, 1)
            };
            var prepared = _catalog.Where(p => p.Record.wave == 4).ToArray();
            Assert.That(prepared.Select(p => (p.Skill.Id, p.Skill.Element, p.Skill.Kind, p.Skill.PowerPercent, p.Skill.MaxUses, p.Skill.UnlockLevel)),
                Is.EqualTo(expected));
            foreach (var prototype in prepared)
            {
                string productionId = prototype.Skill.Id.Substring(SkillPrototypeCatalog.IdPrefix.Length);
                bool builtCandidate = prototype.Skill.Element != MapElement.Hybrid;
                Assert.That(prototype.Readiness, builtCandidate
                    ? Is.EqualTo(SkillReadiness.ReadyForVisualProduction).Or.EqualTo(SkillReadiness.Tested)
                    : Is.EqualTo(SkillReadiness.LogicOnly));
                Assert.That(prototype.Record.animation, Does.StartWith("Design (~"));
                Assert.That(prototype.Record.animation, Does.Contain("Signature:").And.Contain("Finish:"));
                Assert.That(BattleSkillPipeline.Find(productionId), builtCandidate ? Is.Not.Null : Is.Null);
                Assert.That(BattleSkills.Find(productionId), Is.SameAs(BattleSkillPipeline.IsPromoted(productionId)
                    ? BattleSkillPipeline.Find(productionId) : null));
                var monster = Monster(prototype.Skill.Id, prototype.Skill.Element);
                monster.SkillProgression = new[] { prototype.Skill.Id, productionId };
                Assert.That(SkillLearning.Eligible(prototype.Skill, monster, 100, MonsterStats.For(monster, 100)), Is.False);
            }
            Assert.That(prepared[0].Skill.Effects.PiercePercent, Is.EqualTo(20));
            Assert.That(prepared[1].Skill.SupportCriticalPoints, Is.EqualTo(15));
            Assert.That(prepared[1].Skill.DurationHits, Is.EqualTo(2));
            Assert.That(prepared[2].Skill.SupportDefencePercent, Is.EqualTo(15));
            Assert.That(prepared[2].Skill.Effects.SelfHealPercent, Is.EqualTo(10));
            Assert.That(prepared[3].Skill.Effects.ShieldPiercePercent, Is.EqualTo(15));
            Assert.That(prepared[4].Skill.Effects.LifestealPercent, Is.EqualTo(10));
            Assert.That(prepared[5].Skill.Effects.DisruptUses, Is.EqualTo(1));
        }

        [Test] public void AuthoredPrototypesHaveTheirOwnSequenceWithASignatureAndAFinish()
        {
            var authored = _catalog.Where(p => p.Record.animation.StartsWith("Sequence (~", StringComparison.Ordinal)).ToArray();
            Assert.That(authored.Length, Is.EqualTo(85));
            var promotedPrototypeIds = BattleSkillPipeline.Promoted.Select(BattleSkillPipeline.PrototypeIdOf).ToHashSet();
            foreach (var prototype in authored)
            {
                // Released and retired designs can keep their lab verification history.
                string id = prototype.Record.id.Substring(SkillPrototypeCatalog.IdPrefix.Length);
                bool reviewed = promotedPrototypeIds.Contains(prototype.Record.id) ||
                    id != BattleSkills.MigrateRetiredId(id) && !BattleSkills.IsAvailable(id);
                if (reviewed)
                    Assert.That(prototype.Readiness,
                        Is.EqualTo(SkillReadiness.ReadyForVisualProduction).Or.EqualTo(SkillReadiness.Tested), prototype.Skill.Id);
                else
                    Assert.That(prototype.Readiness, Is.EqualTo(SkillReadiness.ReadyForVisualProduction), prototype.Skill.Id);
                StringAssert.Contains("Signature:", prototype.Record.animation, prototype.Skill.Id);
                StringAssert.Contains("Finish:", prototype.Record.animation, prototype.Skill.Id);
            }
        }

        [Test] public void PrototypesNeverReachProductionCatalogsLearnsetsOrShippedData()
        {
            foreach (var prototype in _catalog)
            {
                Assert.That(BattleSkills.Find(prototype.Skill.Id), Is.Null, prototype.Skill.Id);
                Assert.That(BattleSkills.IsAvailable(prototype.Skill.Id), Is.False);
            }
            foreach (string guid in AssetDatabase.FindAssets("t:MonsterDefinition"))
            {
                var monster = AssetDatabase.LoadAssetAtPath<MonsterDefinition>(AssetDatabase.GUIDToAssetPath(guid));
                Assert.That(monster.SkillProgression.Any(id => id.StartsWith(SkillPrototypeCatalog.IdPrefix, StringComparison.Ordinal)), Is.False, monster.Id);
                foreach (var prototype in _catalog.Take(5))
                    Assert.That(SkillLearning.Eligible(prototype.Skill, monster, 100, default), Is.False, "Prototypes are never learnable.");
            }
            Assert.That(SkillPrototypeCatalog.RelativePath, Does.Not.Contain("/Resources/"), "The catalog is never loaded into a player build.");
        }

        [Test] public void EveryPrototypeResolvesABoundedValidTurnInTheLab()
        {
            var capture = typeof(BattleState).GetMethod("CaptureSnapshot", BindingFlags.Instance | BindingFlags.NonPublic);
            var foe = BattleSkills.Find("grass-leaf-dart");
            foreach (var prototype in _catalog)
            {
                var player = Monster("hero", prototype.Skill.Element);
                var enemy = Monster("foe", MapElement.Grass);
                var battle = BattleLab.Create(player, enemy, 3, 30, 30, new[] { prototype.Skill }, new[] { foe });
                int enemyBefore = battle.EnemyHp;
                Assert.That(battle.TryUseSkill(0), Is.True, prototype.Skill.Id + ": " + battle.LastMessage);
                Assert.That(battle.GetSkillUses(0), Is.EqualTo(prototype.Skill.MaxUses - 1), prototype.Skill.Id + " spends exactly one use.");
                Assert.That(battle.LastPlayerDamage, Is.InRange(0, enemyBefore), prototype.Skill.Id);
                Assert.That(battle.LastPlayerHits, Is.InRange(0, SkillEffects.MaxHits), prototype.Skill.Id);
                if (prototype.Skill.DealsDamage) Assert.That(battle.LastPlayerDamage + battle.LastPlayerShieldAbsorbed, Is.GreaterThan(0), prototype.Skill.Id + " lands its hit.");
                Assert.That(battle.PlayerHp, Is.InRange(0, battle.PlayerMaxHp)); Assert.That(battle.EnemyHp, Is.InRange(0, battle.EnemyMaxHp));
                var snapshot = (BattleSnapshot)capture.Invoke(battle, null);
                Assert.That(snapshot.IsValid, Is.True, prototype.Skill.Id + " leaves a valid checkpoint state.");
            }
        }

        private MonsterDefinition Monster(string id, MapElement element)
        {
            var monster = ScriptableObject.CreateInstance<MonsterDefinition>();
            monster.Id = id; monster.DisplayName = id; monster.Element = element;
            monster.MaxHp = 400; monster.Attack = 30; monster.Defence = 12; monster.CritPercent = 5;
            _assets.Add(monster);
            return monster;
        }
    }
}

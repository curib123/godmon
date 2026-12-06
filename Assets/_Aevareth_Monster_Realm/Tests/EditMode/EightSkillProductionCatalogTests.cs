using System.Collections.Generic;
using System.IO;
using System.Linq;
using Aevareth.Adventure;
using Aevareth.Editor;
using Aevareth.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Aevareth.Tests.EditMode
{
    public sealed class EightSkillProductionCatalogTests
    {
        private const string Root = "Assets/_Aevareth_Monster_Realm/";
        private static readonly string[] HandAuthored =
        {
            "grass-leaf-dart", "electric-lightning-dash", "grass-root-aegis", "grass-thornbind",
            "grass-seed-lance", "water-pressure-needle", "electric-lightning-strike",
            "air-skyfang-blitz", "dark-moonclaw-rend", "psychic-orbitfall-breaker", "dark-nightraven-volley",
            "poison-venomglass-dart", "poison-venom-rupture", "dark-abyssal-orb"
        };

        [Test]
        public void CombatCatalogContainsHandAuthoredAndPromotedSkillsInOrder()
        {
            Assert.That(BattleSkills.All.Select(skill => skill.Id),
                Is.EqualTo(HandAuthored.Concat(BattleSkillPipeline.Promoted)));
            Assert.That(BattleSkills.All.Count(skill => skill.UltimateOf == null), Is.EqualTo(125));
            Assert.That(BattleSkills.All.All(skill => skill.EnergyCost == 0 && skill.MaxUses > 0), Is.True);
            foreach (MapElement element in Elements.All)
            {
                var own = BattleSkills.All.Where(skill => skill.Element == element).OrderBy(skill => skill.UnlockLevel).ToArray();
                Assert.That(BattleSkills.NativeLearnset(element), Is.EqualTo(own), element.ToString());
                Assert.That(BattleSkills.ForElement(element), Is.EqualTo(own.Where(skill => skill.DealsDamage).Take(4)), element.ToString());
            }
            Assert.That(BattleSkills.Find("unknown-move"), Is.Null);
        }

        [TestCase("grass-ultimate-leaf-dart", "barkhart", 70, 1)]
        [TestCase("electric-ultimate-lightning-dash", "sparkit", 95, 3)]
        [TestCase("electric-ultimate-faraday-lattice", "voltalet", 90, 0)]
        [TestCase("dark-ultimate-abyssal-orb", "noctyra", 95, 1)]
        [TestCase("water-ultimate-breakwater-tsunami", "aquafin", 85, 1)]
        [TestCase("mythic-ultimate-meteor-crown", "halogryph", 95, 1)]
        [TestCase("electric-ultimate-lightning-strike", "voltalet", 95, 1)]
        [TestCase("air-ultimate-spirewind-tornado", "aerogryph", 90, 3)]
        [TestCase("dark-ultimate-moonclaw-rend", "shadillo", 95, 1)]
        [TestCase("psychic-ultimate-orbitfall-breaker", "lunabun", 95, 1)]
        [TestCase("fire-ultimate-ember-mantle", "pyrekit", 85, 0)]
        [TestCase("ice-ultimate-glacial-bastion", "geodepaw", 85, 0)]
        [TestCase("light-ultimate-radiant-lance-charge", "lumink", 95, 1)]
        [TestCase("poison-ultimate-venomglass-dart", "stinglet", 70, 1)]
        [TestCase("terra-ultimate-mesa-overturn", "relicub", 95, 1)]
        [TestCase("dragonic-ultimate-regal-piledive", "cloudcoil", 95, 1)]
        [TestCase("metal-ultimate-plate-latch", "anviljack", 85, 0)]
        [TestCase("crystal-ultimate-lattice-spear", "divine-amethyst-colossus", 70, 1)]
        [TestCase("wood-ultimate-bough-lever", "boughowl", 85, 1)]
        [TestCase("glass-ultimate-razor-refract", "glasswing", 80, 1)]
        [TestCase("tech-ultimate-grid-shear", "bytebell", 85, 1)]
        public void UltimateCounterpartUsesTheAuthoredFamilyUnlock(string id, string familyId, int level, int hits)
        {
            var skill = BattleSkills.Find(id);
            Assert.That(skill, Is.Not.Null);
            var original = BattleSkills.Find(skill.UltimateOf);
            Assert.That(original, Is.Not.Null);
            Assert.That((skill.Element, skill.Kind, skill.HitCount), Is.EqualTo((original.Element, original.Kind, hits)));
            Assert.That(skill.MaxUses, Is.LessThan(original.MaxUses));
            var monster = AssetDatabase.LoadAssetAtPath<MonsterDefinition>(Root + "Data/Adventure/Monsters/" + familyId + ".asset");
            Assert.That(SkillLearning.UnlockLevel(monster, skill, new[] { new InstanceSkillUnlock(id, 5) }), Is.EqualTo(level));
            var stats = MonsterStats.For(monster, level);
            Assert.That(SkillLearning.Eligible(skill, monster, level - 1, stats), Is.False);
            Assert.That(SkillLearning.Eligible(skill, monster, level, stats), Is.True);
            var spec = PipelineSkillProduction.FindSpec(id);
            var presentation = LoadPresentationCatalog().Find(id);
            Assert.That(PipelineSkillProduction.Validate(spec, presentation), Is.Empty);
            var atlas = ((TextureImporter)AssetImporter.GetAtPath(spec.atlas)).GetPlatformTextureSettings("Android");
            Assert.That(atlas.overridden, Is.True);
            Assert.That(atlas.format, Is.EqualTo(TextureImporterFormat.ASTC_6x6));
            Assert.That(atlas.maxTextureSize, Is.LessThanOrEqualTo(2048));
            if (hits > 1)
            {
                var contacts = presentation.AuthoredSequence.StrikeMarkers;
                Assert.That(contacts, Has.Length.EqualTo(hits));
                Assert.That(contacts, Is.Ordered.Ascending.And.Unique);
                Assert.That(contacts[0], Is.EqualTo(presentation.ContactTime).Within(.0001f));
                Assert.That(contacts[^1], Is.LessThan(presentation.RecoveryTime));
            }
            if (skill.Kind == SkillKind.Shield)
            {
                var orbit = presentation.GetComponentInChildren<SkillStatusPresentation>(true).Aura;
                Assert.That(orbit.HasShieldOrbit, Is.True);
                Assert.That(AssetDatabase.GetAssetPath(orbit.FrontRibbon.Style.Master), Is.EqualTo(spec.shieldMaster));
                Assert.That(orbit.FrontRibbon.Style.FaceCount, Is.EqualTo(4));
                var master = ((TextureImporter)AssetImporter.GetAtPath(spec.shieldMaster)).GetPlatformTextureSettings("Android");
                Assert.That(master.format, Is.EqualTo(TextureImporterFormat.ASTC_6x6));
                Assert.That(master.maxTextureSize, Is.EqualTo(512));
            }
        }

        [Test]
        public void EnemyIntentSpendsTheUltimateBeforeReturningToTheOriginalAttack()
        {
            var family = AssetDatabase.LoadAssetAtPath<MonsterDefinition>(Root + "Data/Adventure/Monsters/sparkit.asset");
            var original = BattleSkills.Find("electric-lightning-dash");
            var ultimate = BattleSkills.Find("electric-ultimate-lightning-dash");
            var starter = BattleSkills.Find("electric-tidecall-arc");
            var stats = new MonsterStats(2000, 100, 15, 0);
            var battle = new BattleState(family, family, true, 51, 95, 95,
                playerStats: stats, enemyStats: stats, equippedSkills: new[] { starter },
                enemyEquipment: new[] { original, ultimate });
            Assert.That(battle.EnemyIntentSkill, Is.SameAs(ultimate));
            Assert.That(battle.TryUseSkill(0), Is.True);
            Assert.That(battle.LastEnemySkill, Is.SameAs(ultimate));
            Assert.That(battle.EnemyIntentSkill, Is.SameAs(original));
        }

        [Test]
        public void EveryActiveSkillHasASavedPrefabAndRegisteredRune()
        {
            var prefabs = Directory.GetFiles(Root + "Prefabs/Skills", "*.prefab")
                .Select(Path.GetFileNameWithoutExtension).Where(BattleSkills.IsAvailable);
            Assert.That(prefabs, Is.EquivalentTo(HandAuthored.Concat(BattleSkillPipeline.Promoted)));

            var presentation = LoadPresentationCatalog();
            Assert.That(presentation.Count, Is.EqualTo(BattleSkills.All.Count));
            var runes = AssetDatabase.LoadAssetAtPath<SkillRuneLibrary>(Root + "Resources/Aevareth/SkillRunes.asset");
            Assert.That(runes, Is.Not.Null);
            foreach (var skill in BattleSkills.All)
            {
                var prefab = presentation.Find(skill.Id);
                Assert.That(prefab, Is.Not.Null, skill.Id);
                Assert.That(AssetDatabase.GetAssetPath(prefab), Is.EqualTo(Root + "Prefabs/Skills/" + skill.Id + ".prefab"));
                Assert.That(prefab.AuthoredSequence, Is.Not.Null, skill.Id);
                var rune = runes.Find(skill.Id);
                Assert.That(rune, Is.Not.Null, skill.Id);
                Assert.That(rune, Is.SameAs(prefab.Artwork), skill.Id);
                // Leafsplit Volley intentionally uses Leaf Dart's rune in both registries.
                string runeId = skill.Id == "grass-leafsplit-volley" ? "grass-leaf-dart" : skill.Id;
                Assert.That(Path.GetFileName(AssetDatabase.GetAssetPath(rune)), Is.EqualTo("rune_" + runeId + ".png"), skill.Id);
            }
        }

        [Test]
        public void EachFinishedSkillKeepsItsOwnFiveCueAudioSet()
        {
            var presentation = LoadPresentationCatalog();
            string[] phases = { "charge", "release", "impact", "block", "recovery" };
            var used = new HashSet<AudioClip>();
            foreach (var skill in BattleSkills.All)
            {
                var prefab = presentation.Find(skill.Id);
                Assert.That(prefab, Is.Not.Null, skill.Id);
                for (int phase = 0; phase < phases.Length; phase++)
                {
                    var cue = phase == 4 ? prefab.RecoveryCue : prefab.Cue(phase);
                    string label = skill.Id + " " + phases[phase];
                    Assert.That(cue, Is.Not.Null, label);
                    string file = Path.GetFileName(AssetDatabase.GetAssetPath(cue));
                    Assert.That(file, Is.EqualTo(skill.Id + "-" + phases[phase] + ".wav")
                        .Or.EqualTo(phases[phase] + ".wav"), label);
                    Assert.That(used.Add(cue), Is.True, label + " must have its own audio asset.");
                }
            }
        }

        [Test]
        public void CurrentMonsterProgressionsUseActiveSkillsAndWaterStartsWithPressureNeedle()
        {
            var files = Directory.GetFiles(Root + "Data/Adventure/Monsters", "*.asset");
            var active = BattleSkills.All.Select(skill => skill.Id).ToArray();
            foreach (string path in files)
            {
                var monster = AssetDatabase.LoadAssetAtPath<MonsterDefinition>(path);
                Assert.That(monster, Is.Not.Null, path);
                if (monster.IsRemovedFromRoster) continue;
                Assert.That(monster.SkillProgression, Is.SubsetOf(active), monster.Id + " must not reference retired skills.");
                Assert.That(monster.SkillProgression, Is.Unique, monster.Id);
                Assert.That(monster.SkillProgression.Length, Is.InRange(4, SkillLearning.MaximumAutomaticSkills), monster.Id);
                if (monster.Element == MapElement.Water)
                    Assert.That(monster.SkillProgression[0], Is.EqualTo("water-pressure-needle"), monster.Id);
                foreach (string id in monster.SkillProgression)
                    Assert.That(SkillLearning.UnlockLevel(monster, BattleSkills.Find(id)), Is.InRange(1, MonsterGrowth.MaxLevel), monster.Id + " " + id);
            }
        }

        private static BattleSkillPresentationCatalog LoadPresentationCatalog()
        {
            var presentation = AssetDatabase.LoadAssetAtPath<BattleSkillPresentationCatalog>(
                Root + "Data/Adventure/Skills/ElementalSkillPresentations.asset");
            Assert.That(presentation, Is.Not.Null);
            return presentation;
        }
    }
}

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
            Assert.That(BattleSkills.All.Count(skill => skill.UltimateOf == null), Is.EqualTo(127));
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
        [TestCase("grass-ultimate-thornbind", "bramblekin", 65, 1)]
        [TestCase("water-ultimate-undertow-collapse", "mantarill", 75, 1)]
        [TestCase("fire-ultimate-flarecaster-salvo", "flampio", 80, 3)]
        [TestCase("air-ultimate-swiftwing-rush", "bronzeling", 95, 2)]
        [TestCase("electric-ultimate-chainspark-lash", "sparkit", 80, 3)]
        [TestCase("ice-ultimate-iceberg-rise", "frosthind", 75, 1)]
        [TestCase("light-ultimate-sunpierce-ray", "auram", 70, 1)]
        [TestCase("dark-ultimate-hexfang-bite", "divine-corona-dragon", 90, 1)]
        [TestCase("poison-ultimate-toxic-spore-rain", "toxitoad", 75, 3)]
        [TestCase("psychic-ultimate-psyshard-sigil", "divine-astralith", 70, 1)]
        [TestCase("terra-ultimate-fault-shoulder", "dawnfen", 85, 1)]
        [TestCase("dragonic-ultimate-crown-vise", "divine-prismwing", 90, 1)]
        [TestCase("mythic-ultimate-fable-accordion", "auroracorn", 90, 1)]
        [TestCase("metal-ultimate-ferric-salvo", "cogwyrm", 85, 3)]
        [TestCase("crystal-ultimate-geode-eruption", "divine-amethyst-isle", 90, 1)]
        [TestCase("wood-ultimate-acorn-knock", "divine-florantler", 70, 1)]
        [TestCase("glass-ultimate-sliver-step", "gleamgecko", 90, 1)]
        [TestCase("tech-ultimate-pulse-jammer", "circuitbun", 70, 1)]
        [TestCase("grass-ultimate-root-aegis", "barkskip", 75, 0)]
        [TestCase("water-ultimate-mirrorpool-shield", "rillkit", 80, 0)]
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

        [TestCase("light-zenith-crown-ray", "lumink", 7, 28, ElementalCondition.None)]
        [TestCase("water-abyssal-pressure-beam", "aquafin", 8, 0, ElementalCondition.Soaked)]
        public void ContinuousBeamsFollowBothSocketsThroughOneContact(string id, string family, int uses, int pierce,
            ElementalCondition condition)
        {
            var skill = BattleSkills.Find(id);
            Assert.That((skill.Kind, skill.DeliveryMethod, skill.HitCount, skill.MaxUses),
                Is.EqualTo((SkillKind.Ranged, SkillDeliveryMethod.ContinuousBeam, 1, uses)));
            Assert.That((skill.Effects.PiercePercent, skill.Effects.Applies, skill.Effects.ConditionTurns),
                Is.EqualTo((pierce, condition, condition == ElementalCondition.Soaked ? 2 : 0)));
            var monster = AssetDatabase.LoadAssetAtPath<MonsterDefinition>(Root + "Data/Adventure/Monsters/" + family + ".asset");
            Assert.That(SkillLearning.UnlockLevel(monster, skill), Is.EqualTo(70));

            var prefab = LoadPresentationCatalog().Find(id);
            Assert.That(PipelineSkillProduction.Validate(PipelineSkillProduction.FindSpec(id), prefab), Is.Empty);
            var score = Object.Instantiate(prefab.AuthoredSequence);
            try
            {
                var stage = (RectTransform)score.transform;
                stage.sizeDelta = new Vector2(540, 1200);
                var beam = score.Sprites.Single(track => track.Anchor == SkillAuthoredSequence.Anchor.Beam);
                Assert.That(beam.Image.preserveAspect || beam.EndAtContact, Is.False);
                Vector2 near = new Vector2(265, 710), far = new Vector2(820, 1210);
                foreach (bool enemy in new[] { false, true })
                {
                    Vector2 from = enemy ? far : near, to = enemy ? near : far;
                    score.ConfigureCasterMotion(Vector2.zero, Vector2.zero, enemy);
                    float time = (prefab.ContactTime + prefab.RecoveryTime) * .5f;
                    score.Sample(from, to, time, prefab.Duration, prefab.ReleaseTime, prefab.ContactTime, true, true);
                    Assert.That(beam.Image.enabled, Is.True);
                    var rect = beam.Image.rectTransform;
                    Vector2 half = (Vector2)(rect.localRotation * Vector3.right) * rect.sizeDelta.x * .5f;
                    Vector2 expectedOrigin = from + new Vector2(score.EmissionOffset.x * (enemy ? -1 : 1), score.EmissionOffset.y);
                    Vector2 viewport = stage.rect.size / new Vector2(1080, 1920);
                    Assert.That(Vector2.Distance(rect.anchoredPosition - half, stage.rect.min + Vector2.Scale(expectedOrigin, viewport)), Is.LessThan(.01f));
                    Assert.That(Vector2.Distance(rect.anchoredPosition + half, stage.rect.min + Vector2.Scale(to, viewport)), Is.LessThan(.01f));
                }
                score.ResetEffect();
                Assert.That(beam.Image.enabled, Is.False);
            }
            finally { Object.DestroyImmediate(score.gameObject); }
        }

        [Test]
        public void PublishedUltimatesResolveAgainstEveryElementAndSpendOneUse()
        {
            var families = ElementalLearnsetTests.LoadPublishedMonsters();
            var opponents = Elements.All.Select(element => families.First(family => family.Element == element)).ToArray();
            var stats = new MonsterStats(4000, 130, 29, 0);
            int casts = 0;
            foreach (var skill in BattleSkills.All.Where(skill => skill.UltimateOf != null))
            {
                var caster = families.First(family => family.SkillProgression.Contains(skill.Id));
                int level = SkillLearning.UnlockLevel(caster, skill);
                foreach (var opponent in opponents)
                {
                    string matchup = skill.Id + " versus " + opponent.Element;
                    var battle = new BattleState(caster, opponent, true, 19, level, level, playerStats: stats,
                        enemyStats: stats, equippedSkills: new[] { skill });
                    Assert.That(battle.TryUseSkill(0), Is.True, matchup);
                    Assert.That(battle.LastPlayerSkill, Is.SameAs(skill), matchup);
                    Assert.That(battle.GetSkillUses(0), Is.EqualTo(skill.MaxUses - 1), matchup);
                    if (skill.Kind == SkillKind.Shield)
                        Assert.That(battle.StatusAfterPlayerAction(false).Shield, Is.Positive, matchup);
                    else
                    {
                        Assert.That(battle.EnemyHpAfterPlayerAction, Is.LessThan(stats.MaxHp), matchup);
                        if (skill.HitCount > 1) Assert.That(battle.LastPlayerHits, Is.EqualTo(skill.HitCount), matchup);
                    }
                    casts++;
                }
            }
            TestContext.WriteLine($"Resolved {casts} Ultimate casts across {opponents.Length} defending elements.");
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
        public void EveryShieldUsesItsOwnFaceAndDefensiveProfile()
        {
            var presentations = LoadPresentationCatalog();
            var sprites = new HashSet<Sprite>();
            var profiles = new HashSet<(int, int, int, int, SkillBehavior)>();
            foreach (var skill in BattleSkills.All.Where(skill => skill.Kind == SkillKind.Shield))
            {
                var presentation = presentations.Find(skill.Id);
                var status = presentation.GetComponentInChildren<SkillStatusPresentation>(true);
                var style = status.Aura.FrontRibbon.Style;
                Assert.That(status.Aura.RearRibbon.Style, Is.SameAs(style), skill.Id);
                Assert.That(style.IndicatorSprite, Is.Not.Null, skill.Id);
                Assert.That(style.IndicatorSprite.texture, Is.SameAs(style.Master), skill.Id);
                Assert.That(SkillArtworkView.Resolve(skill), Is.SameAs(presentation.Artwork), skill.Id);
                string facePath = AssetDatabase.GetAssetPath(style.Master);
                string runePath = AssetDatabase.GetAssetPath(presentation.Artwork);
                Assert.That(File.ReadAllBytes(runePath).SequenceEqual(File.ReadAllBytes(facePath)), Is.True,
                    skill.Id + " uses its Shield face as its skill icon");
                Assert.That(sprites.Add(style.IndicatorSprite), Is.True, skill.Id);
                Assert.That(profiles.Add((skill.ShieldHpPercent, skill.DurationHits, skill.MaxUses,
                    skill.Effects?.ReflectPercent ?? 0, skill.Behavior)), Is.True, skill.Id);
            }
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

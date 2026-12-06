using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Aevareth.Adventure;
using Aevareth.Editor;
using Aevareth.UI;
using NUnit.Framework;
using UnityEditor;

namespace Aevareth.Tests.EditMode
{
    /// <summary>
    /// The code-ready production pipeline: every prototype that is ready for visual production has generated production
    /// rules identical to its lab record, a presentation/audio/art spec, and stays unplayable until the explicit production
    /// tool promotes it. Promoted skills must be complete. See docs/skill-production-pipeline.md.
    /// </summary>
    public sealed class SkillPipelineTests
    {
        private const string Root = "Assets/_Aevareth_Monster_Realm/";

        [Test] public void EveryReadyPrototypeHasGeneratedProductionRulesIdenticalToItsLabRecord()
        {
            // Ready records plus produced pipeline records (marked Tested); Venom Rupture was promoted by hand-written code.
            var ready = SkillPrototypeCatalog.Load().Where(p =>
                (p.Skill.DealsDamage || p.Skill.Kind == SkillKind.Shield) &&
                (p.Readiness == SkillReadiness.ReadyForVisualProduction ||
                 p.Readiness == SkillReadiness.Tested && p.Record.id != "proto-poison-venom-rupture")).ToArray();
            foreach (var prototype in ready.Where(p => p.Readiness == SkillReadiness.Tested))
                Assert.That(BattleSkillPipeline.Promoted.Select(BattleSkillPipeline.PrototypeIdOf), Does.Contain(prototype.Record.id),
                    prototype.Record.id + " is marked Tested only after the pipeline promoted it.");
            Assert.That(BattleSkillPipeline.All, Has.Count.EqualTo(ready.Length));
            foreach (var prototype in ready)
            {
                var lab = prototype.Skill;
                var production = BattleSkillPipeline.All.SingleOrDefault(s => BattleSkillPipeline.PrototypeIdOf(s.Id) == prototype.Record.id);
                Assert.That(production, Is.Not.Null, prototype.Record.id);
                Assert.That(production.Id, Does.Not.StartWith(SkillPrototypeCatalog.IdPrefix));
                Assert.That(production.DisplayName, Is.EqualTo(lab.DisplayName));
                Assert.That((production.Element, production.Kind, production.PowerPercent, production.MaxUses, production.UnlockLevel),
                    Is.EqualTo((lab.Element, lab.Kind, lab.PowerPercent, lab.MaxUses, lab.UnlockLevel)), production.Id);
                Assert.That((production.Status, production.DurationHits, production.Behavior, production.EnergyCost),
                    Is.EqualTo((lab.Status, lab.DurationHits, lab.Behavior, 0)), production.Id);
                Assert.That(production.DeliveryMethod, Is.EqualTo(lab.DeliveryMethod), production.Id);
                if (production.Id == "fire-cinder-brand")
                {
                    // 2026-11-14 owner decision: production Cinder Brand is a plain Fire ranged hit without the lab's Burn.
                    Assert.That(production.Effects, Is.Null);
                    Assert.That(lab.Effects.Applies, Is.EqualTo(ElementalCondition.Burn));
                    continue;
                }
                Assert.That(production.Effects == null, Is.EqualTo(lab.Effects == null), production.Id);
                if (lab.Effects == null) continue;
                foreach (var property in typeof(SkillEffects).GetProperties(BindingFlags.Public | BindingFlags.Instance))
                    Assert.That(property.GetValue(production.Effects), Is.EqualTo(property.GetValue(lab.Effects)), production.Id + " " + property.Name);
            }
        }

        [Test] public void PipelineSkillsAreUnplayableUntilPromoted()
        {
            var handAuthored = BattleSkills.All.Where(s => !BattleSkillPipeline.IsPromoted(s.Id)).Select(s => s.Id).ToArray();
            Assert.That(handAuthored, Has.Length.EqualTo(14));
            Assert.That(BattleSkills.All.Where(s => BattleSkillPipeline.IsPromoted(s.Id)).Select(s => s.Id), Is.EqualTo(BattleSkillPipeline.Promoted), "Promoted skills follow in roster order.");
            Assert.That(BattleSkillPipeline.All.Select(s => s.Id).Distinct().Count(), Is.EqualTo(BattleSkillPipeline.All.Count));
            Assert.That(BattleSkillPipeline.All.Select(s => s.Id).Intersect(handAuthored), Is.Empty, "Pipeline ids never collide with hand-authored skills.");
            var progressions = ElementalLearnsetTests.LoadPublishedMonsters();
            foreach (var skill in BattleSkillPipeline.All)
            {
                bool promoted = BattleSkillPipeline.IsPromoted(skill.Id);
                Assert.That(BattleSkills.IsAvailable(skill.Id), Is.EqualTo(promoted), skill.Id);
                Assert.That(BattleSkills.Find(skill.Id), promoted ? Is.SameAs(skill) : Is.Null, skill.Id);
                foreach (var monster in progressions)
                {
                    bool learns = monster.SkillProgression.Contains(skill.Id);
                    if (!promoted) Assert.That(learns, Is.False, monster.Id + " " + skill.Id);
                    // Elemental learnsets: every monster of the skill's element learns it; others do while a slot remains.
                    else if (learns) Assert.That(monster.SkillProgression.Count(id => id == skill.Id), Is.EqualTo(1), monster.Id);
                    if (learns) Assert.That(SkillLearning.UnlockLevel(monster, skill), Is.InRange(1, MonsterGrowth.MaxLevel),
                        monster.Id + ": a promoted skill must be learnable from its progression slot.");
                }
            }
        }

        [Test] public void StandaloneStatusMovesHaveSaveAliasesAndNoProductionSpecs()
        {
            var retired = new[]
            {
                "air-eagle-eye", "electric-static-interference", "fire-kiln-heart", "ice-permafrost-seal",
                "water-restoring-current", "dark-hollow-curse", "psychic-lucid-focus"
            };
            foreach (string id in retired)
            {
                var legacy = BattleSkillPipeline.Find(id);
                Assert.That(legacy, Is.Not.Null, id);
                Assert.That(BattleSkillPipeline.IsPromoted(id), Is.False, id);
                Assert.That(PipelineSkillProduction.FindSpec(id), Is.Null, id);
                var replacement = BattleSkills.Find(BattleSkills.MigrateRetiredId(id));
                Assert.That(replacement, Is.Not.Null, id);
                Assert.That(replacement.Type, Is.EqualTo(SkillType.Attack), id);
                Assert.That(replacement.Element, Is.EqualTo(legacy.Element), id);
            }
        }

        [Test] public void EverySpecMatchesItsDefinitionAndTheFrameAndPhaseContracts()
        {
            var specs = PipelineSkillProduction.LoadSpecs();
            Assert.That(specs.Select(s => s.productionId), Is.EqualTo(BattleSkillPipeline.All.Select(s => s.Id)));
            foreach (var spec in specs)
            {
                var skill = BattleSkillPipeline.Find(spec.productionId);
                string slug = spec.productionId.Substring(spec.productionId.IndexOf('-') + 1);
                Assert.That(spec.name, Is.EqualTo(skill.DisplayName));
                Assert.That(spec.category, Is.EqualTo(skill.Kind.ToString()));
                Assert.That(spec.prototypeId, Is.EqualTo(BattleSkillPipeline.PrototypeIdOf(skill.Id)));
                Assert.That(spec.preparation >= .04f && spec.preparation < spec.release && spec.release >= .18f && spec.release <= .8f &&
                    spec.release < spec.contact && spec.contact >= .45f && spec.contact <= .88f && spec.contact < spec.recovery && spec.recovery <= .95f,
                    Is.True, spec.productionId + " markers must satisfy BattleSkillPresentation.ConfigureSequence.");
                var duration = spec.productionId == "wood-bark-palisade" || skill.Category == SkillCategory.Recovery
                    ? Is.InRange(1f, 1.4f) : Is.InRange(1.5f, skill.UltimateOf == null ? 2.6f : 3f);
                Assert.That(spec.duration, duration, spec.productionId);
                Assert.That(spec.tracks, Has.Length.EqualTo(4)); Assert.That(spec.tracks.Distinct().Count(), Is.EqualTo(4), spec.productionId);
                bool persistent = skill.Kind == SkillKind.Shield;
                Assert.That(spec.persistent, Is.EqualTo(persistent), spec.productionId);
                var phases = new[] { "charge", "release", "impact", "block", "recovery" }.Concat(persistent ? new[] { "status-hit", "status-exit" } : Array.Empty<string>());
                Assert.That(spec.phases, Is.EqualTo(phases), spec.productionId);
                Assert.That(spec.conditionIndicator, Is.EqualTo(skill.Effects != null && skill.Effects.Applies != ElementalCondition.None), spec.productionId);
                Assert.That(spec.hits, Is.EqualTo(skill.Effects?.Hits ?? 1), spec.productionId);
                Assert.That(spec.prefab, Is.EqualTo(Root + "Prefabs/Skills/" + skill.Id + ".prefab"));
                if (spec.productionId == "grass-leafsplit-volley")
                {
                    Assert.That(spec.atlas, Is.EqualTo(Root + "Art/VFX/LeafDart/leaf-dart-atlas.png"));
                    Assert.That(spec.icon, Is.EqualTo(Root + "Art/UI/Generated/Icons/Skills/rune_grass-leaf-dart.png"));
                    Assert.That(spec.smallIcon, Is.EqualTo(Root + "Resources/Aevareth/BattleHud/Skills/grass-leaf-dart.png"));
                }
                else
                {
                    Assert.That(spec.icon, Is.EqualTo(Root + "Art/UI/Generated/Icons/Skills/rune_" + skill.Id + ".png"));
                    StringAssert.EndsWith("/" + slug + "-atlas.png", spec.atlas);
                }
                Assert.That(spec.audioPrefix, Is.EqualTo(Root + "Audio/Skills/V2/" + skill.Id + "-"));
                Assert.That(File.Exists(Path.Combine(spec.artSource, "source.json")), Is.True, spec.productionId + " art prompts");
                Assert.That(spec.accent, Has.Length.EqualTo(3)); Assert.That(spec.edge, Has.Length.EqualTo(4)); Assert.That(spec.core, Has.Length.EqualTo(4));
            }
        }

        [Test] public void UnpromotedSkillsShipNothingAndPromotedSkillsAreComplete()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<BattleSkillPresentationCatalog>(ElementalSkillAssetBuilder.CatalogPath);
            Assert.That(catalog, Is.Not.Null);
            bool conditionHudReady = BattleStatusHudAuthoring.HasSavedBindings();
            foreach (var spec in PipelineSkillProduction.LoadSpecs())
            {
                if (!BattleSkillPipeline.IsPromoted(spec.productionId))
                {
                    Assert.That(catalog.Find(spec.productionId), Is.Null, spec.productionId + " must not be registered before promotion.");
                    continue;
                }
                if (spec.conditionIndicator)
                    Assert.That(conditionHudReady, Is.True, spec.productionId + " needs the saved condition HUD indicator.");
                Assert.That(PipelineSkillProduction.MissingAssets(spec), Is.Empty, spec.productionId);
                var presentation = AssetDatabase.LoadAssetAtPath<BattleSkillPresentation>(spec.prefab);
                Assert.That(PipelineSkillProduction.Validate(spec, presentation), Is.Empty, spec.productionId);
                Assert.That(catalog.Find(spec.productionId), Is.SameAs(presentation), spec.productionId);
            }
        }

        [Test] public void LeafsplitVolleyHasTheApprovedCodeReadyContract()
        {
            var prototype = SkillPrototypeCatalog.Load().SingleOrDefault(p => p.Record.id == "proto-land-leafsplit-volley");
            Assert.That(prototype, Is.Not.Null, "Leafsplit Volley lab record");
            var skill = BattleSkillPipeline.Find("grass-leafsplit-volley");
            Assert.That(skill, Is.Not.Null, "Leafsplit Volley generated definition");
            Assert.That((skill.DisplayName, skill.Element, skill.Kind, skill.PowerPercent, skill.MaxUses, skill.UnlockLevel),
                Is.EqualTo(("Leafsplit Volley", MapElement.Grass, SkillKind.Ranged, 120, 12, 45)));
            Assert.That(skill.Effects, Is.Not.Null);
            Assert.That((skill.Effects.Hits, skill.Effects.Delivery), Is.EqualTo((3, SkillDelivery.MultiHit)));
            var specs = File.ReadAllText(PipelineSkillProduction.SpecPath);
            Assert.That(specs, Does.Contain("\"productionId\": \"grass-leafsplit-volley\""));
            Assert.That(specs, Does.Contain("\"assetReuse\": \"grass-leaf-dart\""));
            Assert.That(specs, Does.Contain("Art/VFX/LeafDart/leaf-dart-atlas.png"));
            Assert.That(specs, Does.Contain("Art/UI/Generated/Icons/Skills/rune_grass-leaf-dart.png"));
            Assert.That(specs, Does.Contain("Resources/Aevareth/BattleHud/Skills/grass-leaf-dart.png"));
        }

        [Test] public void RazorRefractRegistersItsOriginalPrefab()
        {
            const string id = "glass-razor-refract";
            var spec = PipelineSkillProduction.FindSpec(id);
            Assert.That(spec, Is.Not.Null);
            Assert.That(PipelineSkillProduction.MissingAssets(spec), Is.Empty);
            var presentation = AssetDatabase.LoadAssetAtPath<BattleSkillPresentation>(spec.prefab);
            Assert.That(PipelineSkillProduction.Validate(spec, presentation), Is.Empty);
            var sequence = presentation.AuthoredSequence;
            Assert.That(sequence.ProjectileArcShape.Evaluate(.35f), Is.GreaterThan(sequence.ProjectileArcShape.Evaluate(.57f)));
            Assert.That(sequence.Sprites.Any(track => track.Anchor == SkillAuthoredSequence.Anchor.Caster &&
                track.Start > presentation.ContactTime && track.Frames.Length == 4), Is.True);
            Assert.That(BattleSkills.Find(id), Is.SameAs(BattleSkillPipeline.Find(id)));
        }

        [Test] public void HollowCurseGathersAtTheOpponentAndDissipatesIntoNativeContact()
        {
            const string id = "dark-hollow-curse";
            var presentation = AssetDatabase.LoadAssetAtPath<BattleSkillPresentation>(SkillPresentationPolishAuthoring.PrefabPath(id));
            var score = presentation.AuthoredSequence;
            var ring = score.Sprites.Single(track => track.Anchor == SkillAuthoredSequence.Anchor.Target);
            Assert.That(score.Sprites.Any(track => track.Anchor == SkillAuthoredSequence.Anchor.Projectile), Is.False);
            Assert.That((ring.Start, ring.End), Is.EqualTo((presentation.ReleaseTime, presentation.ContactTime)));
            Assert.That((ring.Offset.x, ring.Travel.x), Is.EqualTo((0f, 0f)));
            Assert.That(ring.Scale.Evaluate(0), Is.LessThan(.6f));
            Assert.That(ring.Scale.Evaluate(.6f), Is.EqualTo(1f).Within(.001f));
            Assert.That(ring.Scale.Evaluate(1), Is.LessThan(.75f));
            Assert.That(ring.Opacity.Evaluate(1), Is.LessThan(.1f));
            Assert.That(score.ImpactParticles.Any(track => track.Anchor == SkillAuthoredSequence.Anchor.Target &&
                track.Start == presentation.ContactTime && track.OnlyWhenBlocked), Is.True);
            Assert.That(score.ImpactParticles.Any(track => track.Anchor == SkillAuthoredSequence.Anchor.Target &&
                track.Start == presentation.ContactTime && track.SuppressWhenBlocked), Is.True);
        }
    }
}

using System;
using System.IO;
using System.Linq;
using Aevareth.Adventure;
using Aevareth.Editor;
using Aevareth.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Aevareth.Tests.EditMode
{
    /// <summary>
    /// Proves the code-ready path without real art: every pipeline spec builds its presentation from a temporary synthetic
    /// 16-frame atlas, rune and cue set, in memory, and passes the same validation the production tool applies. Nothing is
    /// saved as a prefab, registered, or left behind; the temporary assets are deleted after the run.
    /// </summary>
    public sealed class SkillPipelineDryRunTests
    {
        private const string Folder = "Assets/_Aevareth_Monster_Realm/Tests/Fixtures/PipelineDryRun";
        private string _atlas, _icon, _audioPrefix;

        [OneTimeSetUp] public void CreateSyntheticAssets()
        {
            if (AssetDatabase.IsValidFolder(Folder)) AssetDatabase.DeleteAsset(Folder);
            AssetDatabase.CreateFolder("Assets/_Aevareth_Monster_Realm/Tests/Fixtures", "PipelineDryRun");
            _atlas = Folder + "/dry-run-atlas.png";
            _icon = Folder + "/rune_dry-run.png";
            _audioPrefix = Folder + "/dry-run-";
            File.WriteAllBytes(_atlas, Png(2048, true));
            File.WriteAllBytes(_icon, Png(512, false));
            foreach (string phase in new[] { "charge", "release", "impact", "block", "recovery", "status-hit", "status-exit" })
                File.WriteAllBytes(_audioPrefix + phase + ".wav", Wav());
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            var icon = (TextureImporter)AssetImporter.GetAtPath(_icon);
            icon.textureType = TextureImporterType.Sprite; icon.spriteImportMode = SpriteImportMode.Single; icon.SaveAndReimport();
        }

        [OneTimeTearDown] public void DeleteSyntheticAssets()
        {
            if (AssetDatabase.IsValidFolder(Folder)) AssetDatabase.DeleteAsset(Folder);
        }

        [Test] public void EverySpecBuildsAValidPresentationFromSuppliedAssets()
        {
            foreach (var original in PipelineSkillProduction.LoadSpecs())
            {
                var spec = JsonUtility.FromJson<PipelineSkillProduction.Spec>(JsonUtility.ToJson(original));
                spec.atlas = _atlas; spec.icon = _icon; spec.smallIcon = _icon; spec.audioPrefix = _audioPrefix;
                var skill = BattleSkillPipeline.Find(spec.productionId);
                var root = PipelineSkillProduction.BuildPresentation(spec, skill);
                try
                {
                    var presentation = root.GetComponent<BattleSkillPresentation>();
                    if (spec.hits > 1)
                    {
                        var impact = Enumerable.Repeat(presentation.Cue(2), spec.hits).ToArray();
                        var block = Enumerable.Repeat(presentation.Cue(3), spec.hits).ToArray();
                        presentation.ConfigureStrikeCues(impact, block);
                    }
                    Assert.That(PipelineSkillProduction.Validate(spec, presentation), Is.Empty, spec.productionId);
                    Assert.That(presentation.SkillId, Is.EqualTo(skill.Id));
                    Assert.That(presentation.Duration, Is.EqualTo(spec.duration).Within(.001f), spec.productionId);
                    Assert.That(presentation.ContactTime, Is.EqualTo(spec.contact).Within(.001f), spec.productionId);
                    var score = presentation.AuthoredSequence;
                    if (skill.Kind == SkillKind.Ranged || skill.Kind == SkillKind.Buff || skill.Kind == SkillKind.Shield || skill.Kind == SkillKind.Debuff)
                        Assert.That(score.CasterAdvance.keys.All(k => Mathf.Abs(k.value) < .001f), Is.True, spec.productionId + " stays at its anchor.");
                    else
                        Assert.That(score.CasterAdvance.Evaluate(spec.contact), Is.EqualTo(1).Within(.01f), spec.productionId + " reaches the target at contact.");
                    for (float t = 0; t <= 1; t += .01f)
                        Assert.That(score.CasterOpacity.Evaluate(t), Is.InRange(-.001f, 1.001f), spec.productionId);
                    if (spec.motion == "world-tree")
                        Assert.That(score.Sprites.Select(track => track.Frames.Length), Is.EqualTo(new[] { 4, 4, 4, 4 }), spec.productionId);
                    else if (spec.UsesLargeFormation)
                        Assert.That(score.Sprites.Select(track => track.Frames.Length), Is.EqualTo(new[] { 4, 8, 4 }), spec.productionId);
                    else if (spec.motion is "heartwood-cadence" or "clearvault-ward")
                    {
                        Assert.That(score.Sprites[1].Frames.Distinct().Count(), Is.GreaterThanOrEqualTo(8), spec.productionId);
                        Assert.That(score.Sprites.All(track => track.Frames.Length >= 2), Is.True, spec.productionId);
                    }
                    else
                        foreach (var track in score.Sprites)
                        {
                            int expected = spec.motion == "falling" && track.Image.name == spec.tracks[1] ? 8 : 4;
                            Assert.That(track.Frames, Has.Length.EqualTo(expected), spec.productionId + " / " + track.Image.name);
                        }
                    Assert.That(score.Sprites.All(track => track.Start < track.End && track.Start >= 0 && track.End <= 1), Is.True, spec.productionId);
                    if (spec.motion is "split-wing" or "long-night-bite" or "continental-shoulder" or "sliver-waltz")
                        foreach (var track in score.Sprites)
                        {
                            Assert.That(track.MeleeReach.x, Is.InRange(0f, 1f), spec.productionId);
                            Assert.That(track.MeleeReach.y, Is.InRange(0f, 1f), spec.productionId);
                        }
                    if (spec.productionId == "metal-ferric-salvo" || spec.UsesVolley)
                    {
                        var wedges = score.Sprites.Where(track => track.IndependentFlight).ToArray();
                        Assert.That(wedges, Has.Length.EqualTo(spec.hits));
                        Assert.That(wedges.Select(track => track.End), Is.EqualTo(score.StrikeMarkers));
                        Assert.That(wedges.All(track => !track.EndAtContact), Is.True);
                        Assert.That(score.Sprites.Any(track => track.Anchor == SkillAuthoredSequence.Anchor.Caster &&
                            track.Start == spec.recovery), Is.True);
                    }
                    if (spec.motion == "world-tree")
                    {
                        Assert.That(score.Sprites[1].Anchor, Is.EqualTo(SkillAuthoredSequence.Anchor.TargetGround));
                        Assert.That(score.Sprites[2].Anchor, Is.EqualTo(SkillAuthoredSequence.Anchor.Target));
                        Assert.That(score.Sprites[2].End, Is.EqualTo(spec.contact));
                    }
                    else if (spec.UsesTargetFormation)
                        AssertTargetFormation(spec, presentation);
                }
                finally { Object.DestroyImmediate(root); }
            }
        }

        private static void AssertTargetFormation(PipelineSkillProduction.Spec spec, BattleSkillPresentation presentation)
        {
            var score = presentation.AuthoredSequence;
            bool heartwood = spec.motion == "heartwood-cadence", clearvault = spec.motion == "clearvault-ward";
            bool ground = spec.UsesLargeFormation || heartwood || clearvault || spec.motion is "ground-crown" or "undertow-collapse"
                or "wyrmcoil" or "alloy-reforge";
            var anchor = ground ? SkillAuthoredSequence.Anchor.TargetGround : SkillAuthoredSequence.Anchor.Target;
            Assert.That(score.Sprites.Select(track => track.Anchor), Is.EqualTo(new[]
            {
                SkillAuthoredSequence.Anchor.Caster, anchor, SkillAuthoredSequence.Anchor.Caster
            }));
            var formation = score.Sprites[1];
            Assert.That(formation.Start, Is.EqualTo(spec.release));
            if (spec.UsesLargeFormation)
            {
                Assert.That(score.Sprites[0].Start, Is.EqualTo(spec.preparation));
                Assert.That(formation.End, Is.GreaterThan(spec.contact).And.LessThanOrEqualTo(spec.recovery));
                if (spec.hits > 1)
                {
                    Assert.That(score.StrikeMarkers, Is.EqualTo(spec.strikeMarkers));
                    Assert.That(formation.End, Is.GreaterThan(score.StrikeMarkers.Last()));
                }
            }
            else if (heartwood)
            {
                Assert.That(score.StrikeMarkers, Is.EqualTo(new[] { 1.00f / 2.18f, 1.29f / 2.18f, 1.59f / 2.18f }).Within(.0001f));
                Assert.That(formation.End, Is.GreaterThan(score.StrikeMarkers.Last()));
            }
            else if (clearvault)
            {
                Assert.That(formation.End, Is.GreaterThan(spec.contact));
                var status = presentation.GetComponentInChildren<SkillStatusPresentation>(true);
                Assert.That(status, Is.Not.Null);
                Assert.That(status.IsShield, Is.True);
                Assert.That(status.SourceSkillId, Is.EqualTo(spec.productionId));
                Assert.That(status.Artwork.Loops, Is.Not.Empty);
                Assert.That(status.Artwork.HitCue, Is.Not.Null);
                Assert.That(status.Artwork.ExitCue, Is.Not.Null);
            }
            else Assert.That(formation.End, Is.EqualTo(spec.contact));
            Assert.That(score.Sprites[2].Start, Is.EqualTo(spec.recovery));
            Assert.That(score.UseParticleImpacts, Is.True);
            Assert.That(score.ImpactParticles, Is.Not.Empty);
            if (spec.motion is "undertow-collapse" or "alloy-reforge")
                Assert.That(score.ImpactParticles.Select(track => track.Anchor).Distinct(), Is.EqualTo(new[] { anchor }));
            foreach (bool farCaster in new[] { false, true })
            {
                var from = farCaster ? new Vector2(832, 1030) : new Vector2(214, 810);
                var to = farCaster ? new Vector2(214, 775) : new Vector2(832, 980);
                // The battle player passes the caster's floor point for a self-targeted cast.
                var floor = (clearvault ? from : to) + new Vector2(8, -142);
                var time = Mathf.Lerp(spec.release, spec.contact, .86f);
                foreach (bool reduced in new[] { false, true })
                {
                    presentation.Sample(from, to, time, reduced, false, floor);
                    Assert.That(formation.Image.enabled, Is.True);
                    var position = formation.Image.rectTransform.anchoredPosition;
                    if (spec.UsesLargeFormation)
                    {
                        // A push on the monster's ground point moves the whole formation, regardless of the illustrated travel.
                        var groundMove = new Vector2(17f, -31f);
                        presentation.Sample(from, to, time, reduced, false, floor + groundMove);
                        Assert.That(Vector2.Distance(formation.Image.rectTransform.anchoredPosition, position + groundMove), Is.LessThan(.01f));
                    }
                    else
                    {
                        var expected = (ground ? floor : to) + formation.Offset - new Vector2(540, 960);
                        Assert.That(Vector2.Distance(position, expected), Is.LessThan(.01f));
                    }
                }
                if (spec.UsesLargeFormation || heartwood || clearvault)
                {
                    float lastContact = score.StrikeMarkers.Length == 0 ? spec.contact : score.StrikeMarkers.Last();
                    presentation.Sample(from, to, lastContact, false, false, floor);
                    Assert.That(formation.Image.enabled, Is.True);
                }
                presentation.Sample(from, to, formation.End, false, false, floor);
                Assert.That(formation.Image.enabled, Is.False);
            }
        }

        private static byte[] Png(int size, bool atlas)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            try
            {
                var pixels = new Color32[size * size];
                int cell = atlas ? size / 4 : size;
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                    {
                        int cx = x % cell - cell / 2, cy = y % cell - cell / 2;
                        bool inside = cx * cx + cy * cy < cell * cell / 10;
                        pixels[y * size + x] = inside ? new Color32(200, 120, 60, 255) : new Color32(0, 0, 0, 0);
                    }
                texture.SetPixels32(pixels);
                return texture.EncodeToPNG();
            }
            finally { Object.DestroyImmediate(texture); }
        }

        private static byte[] Wav()
        {
            const int rate = 48000, samples = 4800;
            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream);
            writer.Write(new[] { 'R', 'I', 'F', 'F' }); writer.Write(36 + samples * 2);
            writer.Write(new[] { 'W', 'A', 'V', 'E', 'f', 'm', 't', ' ' }); writer.Write(16); writer.Write((short)1); writer.Write((short)1);
            writer.Write(rate); writer.Write(rate * 2); writer.Write((short)2); writer.Write((short)16);
            writer.Write(new[] { 'd', 'a', 't', 'a' }); writer.Write(samples * 2);
            for (int i = 0; i < samples; i++) writer.Write((short)(Math.Sin(i * .05) * 2000 * (1 - i / (double)samples)));
            writer.Flush();
            return stream.ToArray();
        }
    }
}

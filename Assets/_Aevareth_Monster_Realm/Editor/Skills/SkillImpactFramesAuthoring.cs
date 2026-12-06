using System;
using System.Collections.Generic;
using System.Linq;
using Aevareth.Adventure;
using Aevareth.UI;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Aevareth.Editor
{
    /// <summary>Retires illustrated contact layers from an explicitly opened skill prefab or unsaved production hierarchy.</summary>
    public static partial class SkillImpactFramesAuthoring
    {
        public static void Remove(BattleSkillPresentation owner, BattleSkill skill)
        {
            var score = owner.AuthoredSequence;
            var original = score.Sprites;
            PreserveStrikeMarkers(owner, skill);
            var retained = new List<SkillAuthoredSequence.SpriteTrack>();
            var removedSprites = new HashSet<Sprite>();
            var remap = new int[original.Length];
            for (int i = 0; i < original.Length; i++)
            {
                var track = original[i];
                if (track.Image == null) throw new InvalidOperationException("Missing cast image on " + skill.Id);
                bool casterReturn = (skill.Kind == SkillKind.Direct || score.CasterAnimatesAfterContact) &&
                    track.Anchor == SkillAuthoredSequence.Anchor.Caster &&
                    track.Start > owner.ContactTime + .1f;
                bool volleyFlight = track.Anchor == SkillAuthoredSequence.Anchor.Projectile &&
                    (track.IndependentFlight || skill.Id == "grass-leafsplit-volley");
                bool wolfContact = skill.Id == MoonclawRendAuthoring.Id && track.Image.name == "Claw rends, slam and dissolve";
                bool orbitContact = skill.Id == OrbitfallBreakerAuthoring.Id && track.Image.name == "Spiral strike";
                bool retire = track.Suppressed || wolfContact || orbitContact ||
                    (!casterReturn && !volleyFlight && track.Start >= owner.ContactTime - .0001f);
                remap[i] = retire ? -1 : retained.Count;
                if (retire)
                {
                    foreach (var sprite in track.Frames) removedSprites.Add(sprite);
                    Object.DestroyImmediate(track.Image.gameObject);
                }
                else
                {
                    if (skill.Id == MoonclawRendAuthoring.Id && track.Image.name == "Shadow wolf leaps")
                    {
                        track.End = owner.ContactTime;
                        track.FramesPerSecond = track.Frames.Length / ((track.End - track.Start) * owner.Duration);
                    }
                    // An established ground formation can keep moving after the first contact.
                    bool groundFormation = track.Anchor == SkillAuthoredSequence.Anchor.TargetGround && track.Start < owner.ContactTime;
                    if (track.End > owner.ContactTime && !casterReturn && !volleyFlight && !groundFormation &&
                        track.Anchor != SkillAuthoredSequence.Anchor.Beam)
                        track.EndAtContact = true;
                    retained.Add(track);
                }
            }
            score.Sprites = retained.ToArray();
            var glows = new List<SkillAuthoredSequence.GlowTrack>();
            foreach (var glow in score.Glows)
            {
                if (glow.Source < 0 || glow.Source >= remap.Length)
                    throw new InvalidOperationException("Invalid glow source on " + skill.Id);
                if (remap[glow.Source] < 0)
                {
                    if (glow.Image != null) Object.DestroyImmediate(glow.Image.gameObject);
                    continue;
                }
                glow.Source = remap[glow.Source];
                glows.Add(glow);
            }
            score.Glows = glows.ToArray();
            foreach (string name in new[] { "Original contact frames - target or caster", "Authored Impact Frames" })
            {
                var overlay = owner.transform.Find(name);
                if (overlay != null) Object.DestroyImmediate(overlay.gameObject);
            }

            removedSprites.ExceptWith(retained.SelectMany(t => t.Frames));
            ReplaceParticleStamps(score, removedSprites);
        }

        private static bool ReplaceParticleStamps(SkillAuthoredSequence score, HashSet<Sprite> retired)
        {
            bool changed = false;
            foreach (var track in score.Particles.Concat(score.ImpactParticles))
            {
                if (track.System == null) continue;
                var sheet = track.System.textureSheetAnimation;
                if (!UsesAnyStamp(track.System, retired)) continue;
                for (int i = sheet.spriteCount - 1; i >= 0; i--) sheet.RemoveSprite(i);
                sheet.enabled = false;
                var material = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Aevareth_Monster_Realm/Art/VFX/skill-impact-soft.mat");
                if (material == null) throw new InvalidOperationException("Missing procedural particle material for " + score.name);
                track.System.GetComponent<ParticleSystemRenderer>().sharedMaterial = material;
                changed = true;
            }
            return changed;
        }

        private static void PreserveStrikeMarkers(BattleSkillPresentation owner, BattleSkill skill)
        {
            var score = owner.AuthoredSequence;
            int hits = skill.Effects?.Hits ?? 1;
            if (hits <= 1 || score.StrikeMarkers.Length != 0) return;
            // Older casts aligned strikes to the target flipbook's exact frame boundaries.
            // Carry that rhythm into explicit timing data before unbinding the art.
            var contact = score.Sprites.FirstOrDefault(t => t.Anchor == SkillAuthoredSequence.Anchor.Target &&
                t.Frames != null && t.Frames.Length >= hits && t.FramesPerSecond > 0 &&
                Mathf.Abs(t.Start - owner.ContactTime) < .0001f);
            score.StrikeMarkers = new float[hits];
            score.StrikeMarkers[0] = owner.ContactTime;
            for (int i = 1; i < hits; i++)
                score.StrikeMarkers[i] = contact == null ? Mathf.Lerp(owner.ContactTime, owner.RecoveryTime, (float)i / hits) :
                    contact.Start + i / (contact.FramesPerSecond * owner.Duration);
        }
    }
}

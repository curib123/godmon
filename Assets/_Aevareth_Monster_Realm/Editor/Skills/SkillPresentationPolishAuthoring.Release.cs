using System;
using System.Collections.Generic;
using System.Linq;
using Aevareth.Adventure;
using Aevareth.Core;
using Aevareth.UI;
using UnityEditor;
using UnityEngine;
using static Aevareth.Editor.CinematicAssetAuthoring;

namespace Aevareth.Editor
{
    public static partial class SkillPresentationPolishAuthoring
    {
        public const string ElementalContactLabel = "aevareth-elemental-contact";
        private const string StagedContactLabel = "aevareth-staged-contact";
        private const string HollowCurseId = "dark-hollow-curse";
        private const string HollowCurseFormationTrack = "Curse ring travels";

        [MenuItem("Tools/Aevareth/Skills/Refine Catalog Releases and Elemental Contacts")]
        public static void RefineCatalog() => ApplyCatalogRefinement(false);

        [MenuItem("Tools/Aevareth/Skills/Recompose Elemental Contact Silhouettes")]
        public static void RecomposeContactOptics() => ApplyCatalogRefinement(true);

        [MenuItem("Tools/Aevareth/Skills/Refine Hollow Curse Formation")]
        public static void RefineHollowCurseFormation()
        {
            if (!Application.isBatchMode || !JourneySavePaths.IsTestSession)
                throw new InvalidOperationException("Use a closed batch Editor with AEVARETH_TEST_SESSION.");
            PlatformerWorldSceneAuthoring.RequireIdleCleanScenes();
            string path = PrefabPath(HollowCurseId);
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var view = root.GetComponent<BattleSkillPresentation>();
                var ring = view.AuthoredSequence.Sprites.Single(track => track.Image != null && track.Image.name == HollowCurseFormationTrack);
                if (ring.Anchor != SkillAuthoredSequence.Anchor.Target || ring.Start != view.ReleaseTime || ring.End != view.ContactTime)
                    throw new InvalidOperationException("Hollow Curse has no matching target-centered release track.");
                if (ScoreHollowCurseFormation(ring) && PrefabUtility.SaveAsPrefabAsset(root, path) == null)
                    throw new InvalidOperationException("Could not save the Hollow Curse formation.");
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        internal static void MarkRefinedContact(GameObject prefab)
        {
            string[] labels = AssetDatabase.GetLabels(prefab);
            if (labels.Contains(ElementalContactLabel) && labels.Contains(StagedContactLabel)) return;
            AssetDatabase.SetLabels(prefab, labels.Append(ElementalContactLabel).Append(StagedContactLabel).Distinct().ToArray());
        }

        private static void ApplyCatalogRefinement(bool contactsOnly)
        {
            if (!Application.isBatchMode || !JourneySavePaths.IsTestSession)
                throw new InvalidOperationException("Use a closed batch Editor with AEVARETH_TEST_SESSION.");
            PlatformerWorldSceneAuthoring.RequireIdleCleanScenes();
            var catalog = AssetDatabase.LoadAssetAtPath<BattleSkillPresentationCatalog>(ElementalSkillAssetBuilder.CatalogPath);
            if (catalog == null || catalog.Count != BattleSkills.All.Count)
                throw new InvalidOperationException("The saved cast catalog must match the playable skills.");
            var specs = PipelineSkillProduction.LoadSpecs().ToDictionary(s => s.productionId, StringComparer.Ordinal);
            // Saving a prefab can invalidate the catalog's loaded component references.
            var pending = new List<(BattleSkill Skill, string Path, bool Refined, bool Staged)>();
            foreach (var skill in BattleSkills.All)
            {
                var view = catalog.Find(skill.Id);
                string path = PrefabPath(skill.Id);
                if (view == null || AssetDatabase.GetAssetPath(view) != path || view.AuthoredSequence == null ||
                    view.Artwork == null || view.Cues.Any(c => c == null) || view.RecoveryCue == null)
                    throw new InvalidOperationException("Incomplete saved skill: " + skill.Id);
                string[] labels = AssetDatabase.GetLabels(view.gameObject);
                bool refined = labels.Contains(ElementalContactLabel);
                bool staged = labels.Contains(StagedContactLabel);
                if (contactsOnly && !refined)
                    throw new InvalidOperationException("Refine the initial catalog before restaging contact: " + skill.Id);
                if (!refined || !staged || MissingDebuffGuard(view.AuthoredSequence, skill))
                    pending.Add((skill, path, refined, staged));
            }
            foreach (var (skill, path, refined, staged) in pending)
            {
                var root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    var view = root.GetComponent<BattleSkillPresentation>();
                    specs.TryGetValue(skill.Id, out var spec);
                    if (!refined) RefineSkill(view, skill, spec);
                    else if (!staged) RefineContact(view, skill, spec);
                    else AddDebuffGuard(view, skill);
                    if (view.AuthoredSequence.ImpactParticles.Length == 0 || view.AuthoredSequence.Sprites.Length == 0)
                        throw new InvalidOperationException("Incomplete release or contact: " + skill.Id);
                    if (PrefabUtility.SaveAsPrefabAsset(root, path) == null)
                        throw new InvalidOperationException("Could not save " + path);
                }
                finally { PrefabUtility.UnloadPrefabContents(root); }
                MarkRefinedContact(AssetDatabase.LoadAssetAtPath<GameObject>(path));
            }
            if (pending.Count > 0) AssetDatabase.SaveAssets();
            Debug.Log($"AEVARETH_ELEMENTAL_CONTACTS: updated {pending.Count} of {BattleSkills.All.Count} saved presentations.");
        }

        public static void RefineSkill(BattleSkillPresentation owner, BattleSkill skill, PipelineSkillProduction.Spec spec = null)
        {
            SkillImpactFramesAuthoring.Remove(owner, skill);
            RefineRelease(owner, skill, spec);
            RefineContact(owner, skill, spec);
            ApplyWorldReview(owner, skill);
        }

        private static bool ApplyWorldReview(BattleSkillPresentation owner, BattleSkill skill)
        {
            bool changed = RefineCoastSkyIceRelease(owner);
            changed |= ApplyWorldContrast(owner, skill);
            changed |= RefineRemainingWorldContrast(owner, skill);
            changed |= RefineDirectReach(owner, skill);
            return changed;
        }

        [MenuItem("Tools/Aevareth/Skills/Apply World Battle Camera Corrections")]
        public static void ApplyWorldBattleCameraCorrections()
        {
            if (!Application.isBatchMode || !JourneySavePaths.IsTestSession)
                throw new InvalidOperationException("Use a closed batch Editor with AEVARETH_TEST_SESSION.");
            PlatformerWorldSceneAuthoring.RequireIdleCleanScenes();
            const string label = "aevareth-world-camera-correction";
            var requested = (Environment.GetEnvironmentVariable("AEVARETH_WORLD_SKILL_IDS") ?? "")
                .Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(id => id.Trim()).ToHashSet(StringComparer.Ordinal);
            var unknown = requested.Except(BattleSkills.All.Select(skill => skill.Id)).ToArray();
            if (unknown.Length > 0)
                throw new ArgumentException("Unknown skill IDs: " + string.Join(", ", unknown));
            int saved = 0;
            foreach (var skill in BattleSkills.All)
            {
                string path = PrefabPath(skill.Id);
                var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                var labels = AssetDatabase.GetLabels(asset);
                if (requested.Count > 0 ? !requested.Contains(skill.Id) : labels.Contains(label)) continue;
                var root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    if (!ApplyWorldReview(root.GetComponent<BattleSkillPresentation>(), skill)) continue;
                    if (PrefabUtility.SaveAsPrefabAsset(root, path) == null) throw new InvalidOperationException(path);
                }
                finally { PrefabUtility.UnloadPrefabContents(root); }
                AssetDatabase.SetLabels(AssetDatabase.LoadAssetAtPath<GameObject>(path), labels.Append(label).Distinct().ToArray());
                saved++;
            }
            AssetDatabase.SaveAssets();
            Debug.Log($"World battle camera corrections saved {saved} skill prefabs.");
        }

        // All times are local to the existing release/contact window. The score owns the results in the Inspector.
        private enum Flight { Line, Crest, Skim, Undulate, Skip, Fall }
        private static void FlightPath(SkillAuthoredSequence score, Flight path, float height, float launchSpeed, float arrivalSpeed)
        {
            score.ProjectileProgress = new AnimationCurve(new Keyframe(0, 0, 0, launchSpeed), new Keyframe(1, 1, arrivalSpeed, 0));
            score.ProjectileArc = height;
            score.ProjectileArcShape = path switch
            {
                Flight.Crest => Curve(0, 0, .35f, 1, .76f, .48f, 1, 0),
                Flight.Skim => Curve(0, 0, .28f, -.36f, .72f, 1, 1, 0),
                Flight.Undulate => Curve(0, 0, .24f, 1, .64f, -.64f, 1, 0),
                Flight.Skip => Curve(0, 0, .22f, 1, .48f, 0, .68f, .58f, .84f, 0, .93f, .15f, 1, 0),
                Flight.Fall => Curve(0, 0, .28f, .54f, .68f, 1, 1, 0),
                _ => AnimationCurve.Linear(0, 0, 1, 0)
            };
        }

        // Paths follow the pictured material. Needles take a line, heavier projectiles drop late,
        // while fans, sheets, birds and spores use different elevations and pacing.
        private static void SetFlight(SkillAuthoredSequence s, string id)
        {
            switch (id)
            {
                case "grass-leaf-dart": FlightPath(s, Flight.Crest, 51, .49f, 1.38f); break;
                case "grass-seed-lance": FlightPath(s, Flight.Line, 0, .42f, 1.8f); break;
                case "water-pressure-needle": FlightPath(s, Flight.Line, 0, 1.6f, .8f); break;
                case "dark-nightraven-volley": FlightPath(s, Flight.Fall, 72, .65f, 1.56f); break;
                case "dark-abyssal-orb": FlightPath(s, Flight.Skim, 24, .32f, 1.68f); break;
                case "poison-venomglass-dart": FlightPath(s, Flight.Crest, 15, .62f, 1.74f); break;
                case "grass-thornspire-barrage": FlightPath(s, Flight.Fall, 52, 1.18f, 1.35f); break;
                case "air-emberwake-gale": FlightPath(s, Flight.Undulate, 34, .7f, 1.4f); break;
                case "air-featherfan-flurry": FlightPath(s, Flight.Crest, 81, 1.28f, 1.16f); break;
                case "electric-tidecall-arc": FlightPath(s, Flight.Crest, 49, .45f, 1.84f); break;
                case "electric-chainspark-lash": FlightPath(s, Flight.Undulate, 19, 1.5f, 1.38f); break;
                case "fire-cinder-brand": FlightPath(s, Flight.Skim, 22, 1.38f, 1.1f); break;
                case "fire-flarecaster-salvo": FlightPath(s, Flight.Fall, 91, 1.35f, 1.5f); break;
                case "ice-rimeshard-volley": FlightPath(s, Flight.Fall, 28, .8f, 1.62f); break;
                case "ice-glacier-needle": FlightPath(s, Flight.Line, 0, .58f, 1.95f); break;
                case "water-riptide-lance": FlightPath(s, Flight.Undulate, 16, .56f, 1.72f); break;
                case "dark-gloomshard-spread": FlightPath(s, Flight.Crest, 44, .45f, 1.72f); break;
                case "light-sunpierce-ray": FlightPath(s, Flight.Line, 0, 2.15f, .7f); break;
                case "poison-toxic-spore-rain": FlightPath(s, Flight.Fall, 104, .62f, 1.42f); break;
                case "psychic-psyshard-sigil": FlightPath(s, Flight.Skim, 36, .35f, 1.85f); break;
                case "psychic-mindwave-ripple": FlightPath(s, Flight.Undulate, 21, .85f, 1.34f); break;
                case "grass-quakeroot-ring": FlightPath(s, Flight.Skim, 17, .58f, 1.18f); break;
                case "air-skyspiral-cyclone": FlightPath(s, Flight.Crest, 43, .42f, 1.35f); break;
                case "electric-stormveil-surge": FlightPath(s, Flight.Fall, 31, 1.78f, .95f); break;
                case "fire-cinderstorm-nova": FlightPath(s, Flight.Fall, 66, .7f, 1.46f); break;
                case "ice-whiteout-basin": FlightPath(s, Flight.Skim, -14, 1.29f, 1.13f); break;
                case "water-tidebloom-surge": FlightPath(s, Flight.Skim, 45, .64f, 1.22f); break;
                case "dark-eclipse-shroud": FlightPath(s, Flight.Fall, 34, .48f, 1.5f); break;
                case "light-dawnbreak-halo": FlightPath(s, Flight.Crest, 32, 1.32f, .66f); break;
                case "poison-miasma-bloom": FlightPath(s, Flight.Undulate, 24, .55f, 1.16f); break;
                case "psychic-mindquake-dome": FlightPath(s, Flight.Line, 0, .32f, 1.52f); break;
                case "air-gale-talon-volley": FlightPath(s, Flight.Skim, 54, 1.44f, 1.2f); break;
                case "ice-hailstep-volley": FlightPath(s, Flight.Fall, 83, 1.28f, 1.72f); break;
                case "light-prism-lance-salvo": FlightPath(s, Flight.Line, 0, 1.79f, 1.14f); break;
                case "poison-venomthorn-spray": FlightPath(s, Flight.Crest, 33, 1.52f, 1.13f); break;
                case "grass-leafsplit-volley": FlightPath(s, Flight.Crest, 23, .96f, 1.26f); break;
                case "terra-scree-skip": FlightPath(s, Flight.Skip, 66, 1.42f, .82f); break;
                case "terra-closing-escarpment": FlightPath(s, Flight.Skim, -22, .46f, 1.32f); break;
                case "dragonic-scale-piston": FlightPath(s, Flight.Line, 0, .65f, 1.89f); break;
                case "dragonic-crown-vise": FlightPath(s, Flight.Fall, 49, .65f, 1.44f); break;
                case "mythic-weft-shuttle": FlightPath(s, Flight.Undulate, 26, 1.25f, 1.2f); break;
                case "mythic-fable-accordion": FlightPath(s, Flight.Skim, 19, 1.2f, .85f); break;
            }
        }

        private static void RefineRelease(BattleSkillPresentation view, BattleSkill skill, PipelineSkillProduction.Spec spec)
        {
            var score = view.AuthoredSequence;
            SetFlight(score, skill.Id);
            if (skill.Kind == SkillKind.Direct) score.CasterAnimatesAfterContact = true;
            if (spec != null && spec.motion != "falling" && !spec.UsesTargetFormation && !spec.UsesBeam)
            {
                float release = view.ReleaseTime, contact = view.ContactTime;
                var flight = score.Sprites.First(t => t.Image != null && t.Image.name == spec.tracks[1]);
                // Direction and amount follow the existing art's gesture. Wide horizontal rings stay level.
                var (tilt, stretch, lift) = ReleaseGesture(skill, spec);
                if (spec.delivery == "Area") tilt = 0;
                flight.Rotation = Curve(0, -tilt, .56f, tilt * .28f, 1, 0);
                flight.ScaleX = Curve(0, 1 - stretch * .45f, .56f, 1 + stretch, 1, 1);
                flight.ScaleY = Curve(0, 1 + stretch * .32f, .56f, 1 - stretch * .56f, 1, 1);
                if (lift != 0 && !score.AnchorCasterSpritesAboveMonster)
                {
                    float landingOffset = flight.Offset.y + flight.Travel.y;
                    flight.Offset.y = landingOffset - lift;
                    flight.Travel.y = lift;
                }
                if (skill.Id == HollowCurseId) ScoreHollowCurseFormation(flight);
                if (skill.Id == "grass-leafsplit-volley")
                {
                    var leaves = score.Sprites.Where(t => t.Anchor == SkillAuthoredSequence.Anchor.Projectile).ToArray();
                    for (int i = 0; i < leaves.Length; i++)
                    {
                        leaves[i].IndependentFlight = true;
                        leaves[i].FlightLaneHeight = (1 - i) * 68;
                        leaves[i].Offset = leaves[i].Travel = Vector2.zero;
                    }
                }
                if (spec.motion == "transform")
                    score.CasterOpacity = Curve(0, 1, release - .05f, 1, release + .04f, 0, contact - .045f, 0, contact, .75f, contact + .035f, 1, 1, 1);
                if (skill.Kind == SkillKind.Direct && spec.hits > 1) ScoreCombo(view, spec.hits);
            }
            else if (skill.Id == "dark-moonclaw-rend")
            {
                float c = view.ContactTime;
                // Trade silhouettes as the wolf's nose reaches the body; show the original monster on the way back.
                var leap = score.Sprites.Single(t => t.Image.name == "Shadow wolf leaps");
                leap.Opacity = Curve(0, 1, .86f, 1, 1, 0);
                score.CasterOpacity = Curve(0, 1, .05f, 1, .13f, 0, c - .028f, 0, c, 1, 1, 1);
                score.CasterAdvance = Curve(0, 0, view.ReleaseTime, 0, .43f, .40f, c, .9f, .64f, .94f, .73f, .65f, .89f, 0, 1, 0);
                score.CasterLift = Curve(0, 0, view.ReleaseTime, 0, .40f, 62, c, 0, .67f, 2, .75f, 24, .89f, 0, 1, 0);
            }
        }

        private static bool ScoreHollowCurseFormation(SkillAuthoredSequence.SpriteTrack ring)
        {
            var scale = Curve(0, .5f, .6f, 1f, 1f, .67f);
            var opacity = Curve(0, 0, .24f, .66f, .65f, .84f, .87f, .65f, 1f, .05f);
            if (ring.Scale.keys.SequenceEqual(scale.keys) && ring.Opacity.keys.SequenceEqual(opacity.keys)) return false;
            ring.Scale = scale;
            ring.Opacity = opacity;
            return true;
        }

        private static (float tilt, float stretch, float lift) ReleaseGesture(BattleSkill skill, PipelineSkillProduction.Spec spec)
        {
            if (skill.Kind == SkillKind.Buff || skill.Kind == SkillKind.Shield || skill.Kind == SkillKind.Debuff)
                return skill.Element switch
                {
                    MapElement.Grass => (-8, -.09f, 20), MapElement.Air => (15, .08f, 26),
                    MapElement.Electric => (3, .13f, -6), MapElement.Fire => (-7, -.12f, 33),
                    MapElement.Ice => (2, -.08f, 15), MapElement.Water => (9, .11f, -14),
                    MapElement.Dark => (-13, -.07f, -18), MapElement.Light => (5, -.06f, 24),
                    MapElement.Poison => (-8, .14f, 17), MapElement.Psychic => (14, -.05f, 9),
                    MapElement.Land => (1, .09f, -22), MapElement.Dragonic => (-6, .07f, -12),
                    _ => (10, .15f, 10)
                };
            return spec.motion switch
            {
                "bound" => (-8, -.15f, 18), "burrow" => (4, .13f, -14), "aerial" => (-12, .12f, 26),
                "zigzag" => (8, .16f, 0), "surf" => (9, .14f, -8), "glide" => (-5, .10f, 4),
                "vanish" => (-13, .16f, 9), "transform" => (3, .13f, 0), "lunge" => (-4, .15f, 0),
                "recoil" => (4, .10f, 0), "puff" => (-6, -.08f, 0), "levitate" => (8, .05f, 0),
                "still" => (0, .06f, 0), "hop" => (-5, .09f, 0), _ => (3, .11f, 0)
            };
        }

        private static void ScoreCombo(BattleSkillPresentation view, int hits)
        {
            var score = view.AuthoredSequence;
            var advance = score.CasterAdvance.keys.Where(k => k.time < view.ContactTime).ToList();
            var recoil = new AnimationCurve(new Keyframe(0, 0), new Keyframe(view.ContactTime - .002f, 0));
            for (int i = 0; i < hits; i++)
            {
                float strike = view.StrikeTime(i, hits);
                advance.Add(new Keyframe(strike, 1));
                recoil.AddKey(new Keyframe(strike, 13 + 4 * i));
                if (i + 1 == hits) continue;
                float next = view.StrikeTime(i + 1, hits);
                float draw = Mathf.Lerp(strike, next, .52f);
                advance.Add(new Keyframe(draw, .93f));
                recoil.AddKey(new Keyframe(draw, 3));
            }
            float last = view.StrikeTime(hits - 1, hits);
            advance.Add(new Keyframe(Mathf.Lerp(last, 1, .64f), .27f));
            advance.Add(new Keyframe(.98f, 0));
            advance.Add(new Keyframe(1, 0));
            score.CasterAdvance = new AnimationCurve(advance.ToArray());
            recoil.AddKey(new Keyframe(Mathf.Lerp(last, 1, .55f), 0));
            recoil.AddKey(new Keyframe(1, 0));
            score.TargetRecoil = recoil;
        }
    }
}

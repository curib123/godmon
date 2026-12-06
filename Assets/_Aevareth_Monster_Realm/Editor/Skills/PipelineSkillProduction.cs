using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Aevareth.Adventure;
using Aevareth.Core;
using Aevareth.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using static Aevareth.Editor.CinematicAssetAuthoring;

namespace Aevareth.Editor
{
    /// <summary>
    /// One explicit production path for every code-ready pipeline skill (<see cref="BattleSkillPipeline"/>). The rules,
    /// spec (Data/Adventure/Skills/Pipeline/skill-production-specs.json), art contract and audio score already exist; a skill
    /// is produced by supplying its atlas, runes and cues at the spec's paths and running this tool twice in a closed batch
    /// Editor: the first run builds and validates the saved prefab and adds the id to the roster, the second (after the
    /// recompile) registers the presentation. Existing prefabs are kept in place. Layered Shield masters and bindings
    /// are refreshed by the elemental Shield authoring tool. See docs/skill-production-pipeline.md.
    /// </summary>
    public static partial class PipelineSkillProduction
    {
        private const string Root = "Assets/_Aevareth_Monster_Realm/";
        public const string SpecPath = Root + "Data/Adventure/Skills/Pipeline/skill-production-specs.json";
        public const string RosterPath = Root + "Runtime/Adventure/Combat/BattleSkillPipeline.Roster.cs";
        public const string SkillVariable = "AEVARETH_PIPELINE_SKILL";

        [Serializable]
        public sealed class Spec
        {
            public string productionId, prototypeId, name, element, category, motion, delivery, assetReuse;
            public float duration, preparation, release, contact, recovery;
            public float[] strikeMarkers;
            public int hits;
            public string[] tracks, phases;
            public bool persistent, conditionIndicator;
            public float[] accent, edge, core;
            public string atlas, icon, smallIcon, audioPrefix, prefab, artSource, shieldMaster;
            public bool UsesLargeFormation => motion != null && LargeFormations.ContainsKey(motion);
            public bool UsesBeam => motion is "zenith-ray" or "pressure-beam" or "heliograph";
            public bool UsesVolley => motion is "furnace-gates" or "stormsmith-chain" or "venom-garden" or "magnetic-siege";
            public bool UsesTargetFormation => UsesLargeFormation || motion is "ground-crown" or "mirror-bloom" or "grid-shear"
                or "undertow-collapse" or "wyrmcoil" or "alloy-reforge" or "heartwood-cadence" or "clearvault-ward";
            public Color Accent => Rgba(accent);
            public Color Edge => Rgba(edge);
            public Color Core => Rgba(core);
            private static Color Rgba(float[] v) => new Color(v[0], v[1], v[2], v.Length > 3 ? v[3] : 1);
        }

        [Serializable]
        private sealed class Document { public string system; public int version; public Spec[] skills; }

        public static IReadOnlyList<Spec> LoadSpecs()
        {
            var document = JsonUtility.FromJson<Document>(File.ReadAllText(SpecPath));
            if (document == null || document.system != "AevarethSkillProductionSpecs" || document.version != 1 || document.skills == null)
                throw new InvalidDataException("Unknown skill production spec document.");
            return document.skills;
        }

        public static Spec FindSpec(string productionId) => LoadSpecs().FirstOrDefault(s => s.productionId == productionId);

        /// <summary>The supplied files a spec still lacks (art, runes, cues), as asset paths.</summary>
        public static IReadOnlyList<string> MissingAssets(Spec spec) => MissingAssets(spec, SavedShieldStyle(spec));

        private static IReadOnlyList<string> MissingAssets(Spec spec, ElementalShieldStyle shieldStyle)
        {
            string artPath = shieldStyle != null ? WaterShieldOrbitAuthoring.MasterArtworkPath(shieldStyle.Element) : spec.atlas;
            var paths = new[] { artPath, spec.icon, spec.smallIcon }.Concat(spec.phases.Select(p => spec.audioPrefix + p + ".wav"));
            if (!string.IsNullOrEmpty(spec.shieldMaster)) paths = paths.Append(spec.shieldMaster);
            if (spec.hits > 1) paths = paths.Concat(StrikePaths(spec, "impact")).Concat(StrikePaths(spec, "block"));
            return paths.Where(p => !File.Exists(p)).ToArray();
        }

        private static ElementalShieldStyle SavedShieldStyle(Spec spec)
        {
            if (spec.category != "Shield" || !string.IsNullOrEmpty(spec.shieldMaster)) return null;
            var presentation = AssetDatabase.LoadAssetAtPath<BattleSkillPresentation>(spec.prefab);
            var aura = presentation != null ? presentation.GetComponentInChildren<SkillStatusPresentation>(true)?.Aura : null;
            return aura != null && aura.HasShieldOrbit ? aura.FrontRibbon.Style : null;
        }

        private static IEnumerable<string> StrikePaths(Spec spec, string phase) => Enumerable.Range(1, spec.hits)
            .Select(index => spec.audioPrefix + phase + "-hit-" + index + ".wav");

        private static void BindStrikeCues(Spec spec, BattleSkillPresentation presentation)
        {
            if (spec.hits <= 1) return;
            AudioClip[] Load(string phase) => StrikePaths(spec, phase).Select(path => {
                SkillCueImportAuthoring.ConfigureClip(path);
                return AssetDatabase.LoadAssetAtPath<AudioClip>(path) ?? throw new InvalidOperationException("Missing " + path);
            }).ToArray();
            presentation.ConfigureStrikeCues(Load("impact"), Load("block"));
            EditorUtility.SetDirty(presentation);
            PrefabUtility.SavePrefabAsset(presentation.gameObject);
        }

        [MenuItem("Tools/Aevareth/Skills/Pipeline/Bind Authored Multi Hit Cues")]
        public static void BindPromotedStrikeCues()
        {
            if (!Application.isBatchMode || !JourneySavePaths.IsTestSession)
                throw new InvalidOperationException("Use a closed batch Editor with AEVARETH_TEST_SESSION.");
            PlatformerWorldSceneAuthoring.RequireIdleCleanScenes();
            var specs = LoadSpecs().Where(s => s.hits > 1 && BattleSkillPipeline.IsPromoted(s.productionId)).ToArray();
            foreach (var spec in specs)
                if (MissingAssets(spec).Count > 0 || !File.Exists(spec.prefab))
                    throw new InvalidOperationException("Incomplete authored hit assets for " + spec.productionId);
            foreach (var spec in specs) BindStrikeCues(spec, AssetDatabase.LoadAssetAtPath<BattleSkillPresentation>(spec.prefab));
            AssetDatabase.SaveAssets();
            Debug.Log("AEVARETH_STRIKE_CUES_BOUND: " + specs.Length + " existing prefabs.");
        }

        [MenuItem("Tools/Aevareth/Skills/Pipeline/Report Pipeline Skill Assets")]
        public static void Report()
        {
            var text = new StringBuilder("AEVARETH_PIPELINE_REPORT\n");
            foreach (var spec in LoadSpecs())
            {
                var missing = MissingAssets(spec);
                string state = BattleSkills.Find(spec.productionId) != null ? "playable" : BattleSkillPipeline.IsPromoted(spec.productionId) ? "promoted" :
                    File.Exists(spec.prefab) ? "prefab saved" : missing.Count == 0 ? "assets ready" : "awaiting " + missing.Count + " assets";
                text.Append(spec.productionId).Append(": ").Append(state).Append(spec.conditionIndicator ? " (needs the condition HUD indicator)" : string.Empty).Append('\n');
            }
            Debug.Log(text.ToString());
        }

        /// <summary>Batch entry: produces the skill named by AEVARETH_PIPELINE_SKILL, or every skill with complete assets for "all".</summary>
        [MenuItem("Tools/Aevareth/Skills/Pipeline/Produce Pipeline Skill")]
        public static void ProduceFromEnvironment()
        {
            string requested = Environment.GetEnvironmentVariable(SkillVariable);
            if (string.IsNullOrWhiteSpace(requested))
                throw new InvalidOperationException("Set " + SkillVariable + " to a comma-separated list of skill IDs or 'all'.");
            bool registerOnly = Environment.GetEnvironmentVariable("AEVARETH_PIPELINE_REGISTER_ONLY") == "1";
            bool prepareOnly = Environment.GetEnvironmentVariable("AEVARETH_PIPELINE_PREPARE_ONLY") == "1";
            if (registerOnly && (requested.Trim() == "all" || prepareOnly))
                throw new InvalidOperationException("Select the exact prepared skill IDs to register.");
            var all = LoadSpecs();
            Spec[] specs;
            if (requested.Trim() == "all")
            {
                bool conditionHudReady = !all.Any(s => s.conditionIndicator && MissingAssets(s).Count == 0) ||
                    BattleStatusHudAuthoring.HasSavedBindings();
                specs = all.Where(s => MissingAssets(s).Count == 0 &&
                    (!s.conditionIndicator || conditionHudReady)).ToArray();
            }
            else
            {
                var byId = all.ToDictionary(s => s.productionId, StringComparer.Ordinal);
                specs = requested.Split(',').Select(id => id.Trim()).Distinct(StringComparer.Ordinal)
                    .Select(id => byId.TryGetValue(id, out var spec) ? spec :
                        throw new InvalidOperationException("Unknown pipeline skill " + id + ".")).ToArray();
            }
            Produce(specs, prepareOnly, registerOnly);
        }

        /// <summary>
        /// Builds and validates each saved prefab; adds new ids to the roster (then stop: the roster compiles first), and
        /// registers every promoted skill in one catalog pass so several skills can be produced together.
        /// </summary>
        public static void Produce(IReadOnlyList<Spec> specs, bool prepareOnly = false, bool registerOnly = false)
        {
            if (!Application.isBatchMode || !JourneySavePaths.IsTestSession)
                throw new InvalidOperationException("Use a closed batch Editor with AEVARETH_TEST_SESSION.");
            PlatformerWorldSceneAuthoring.RequireIdleCleanScenes();
            foreach (var spec in specs)
                if (BattleSkillPipeline.Find(spec.productionId) is BattleSkill skill && !skill.DealsDamage && skill.Kind != SkillKind.Shield)
                    throw new InvalidOperationException("Standalone status casts have been retired: " + spec.productionId);
            bool conditionHudReady = !specs.Any(s => s.conditionIndicator) || BattleStatusHudAuthoring.HasSavedBindings();
            var roster = new List<string>();
            var register = new Dictionary<string, (BattleSkillPresentation presentation, string icon)>(StringComparer.Ordinal);
            var refreshedShields = new HashSet<MapElement>();
            foreach (var spec in specs)
            {
                if (registerOnly && !BattleSkillPipeline.IsPromoted(spec.productionId))
                    throw new InvalidOperationException(spec.productionId + " must be prepared and compiled into the roster before registration.");
                var presentation = Prepare(spec, conditionHudReady, registerOnly, refreshedShields);
                if (prepareOnly)
                {
                    Debug.Log("AEVARETH_PIPELINE_PREPARED: " + spec.productionId + " saved prefab and import bindings.");
                    continue;
                }
                if (!BattleSkillPipeline.IsPromoted(spec.productionId)) roster.Add(spec.productionId);
                else if (BattleSkills.Find(spec.productionId) != null) register[spec.productionId] = (presentation, spec.icon);
                else throw new InvalidOperationException(spec.productionId + " is on the roster but not compiled into BattleSkills yet; rerun after the recompile.");
            }
            if (register.Count > 0)
            {
                SkillAssetImport.Register(register);
                if (registerOnly)
                    foreach (var entry in register.Values)
                        SkillPresentationPolishAuthoring.MarkRefinedContact(entry.presentation.gameObject);
                foreach (string id in register.Keys)
                    Debug.Log("AEVARETH_PIPELINE_REGISTERED: " + id + " presentation, rune and " + SkillAssetImport.AssignToMonsters(id) + " monster progressions.");
            }
            if (roster.Count > 0)
            {
                // Admission and family learnsets are separate reviewed authoring decisions.
                WriteRoster(BattleSkillPipeline.Promoted.Concat(roster));
                Debug.Log("AEVARETH_PIPELINE_ROSTER: added " + string.Join(", ", roster) + "; run the tool again after the recompile to register.");
            }
            AssetDatabase.SaveAssets();
        }

        private static BattleSkillPresentation Prepare(Spec spec, bool conditionHudReady, bool registerOnly, HashSet<MapElement> refreshedShields)
        {
            var skill = BattleSkillPipeline.Find(spec.productionId) ??
                throw new InvalidOperationException(spec.productionId + " has no generated production definition.");
            if (spec.conditionIndicator && !conditionHudReady)
                throw new InvalidOperationException(spec.name + " applies an elemental condition, but the saved Battle condition indicators are not authored. " +
                    "Run Tools/Aevareth/Project/Author Battle Condition Indicators first.");
            var shieldStyle = SavedShieldStyle(spec);
            var missing = MissingAssets(spec, shieldStyle);
            if (missing.Count > 0) throw new InvalidOperationException(spec.name + " is missing: " + string.Join(", ", missing));
            if (!registerOnly)
            {
                if (shieldStyle != null)
                {
                    if (refreshedShields.Add(shieldStyle.Element)) WaterShieldOrbitAuthoring.AuthorElement(shieldStyle.Element);
                    SkillAssetImport.ConfigureImporters(spec.name, spec.atlas, spec.icon, spec.smallIcon, spec.audioPrefix, spec.phases, reuseArt: true);
                }
                else
                {
                    SkillAssetImport.ConfigureImporters(spec.name, spec.atlas, spec.icon, spec.smallIcon, spec.audioPrefix, spec.phases, !string.IsNullOrEmpty(spec.assetReuse));
                    if (AssetDatabase.LoadAssetAtPath<BattleSkillPresentation>(spec.prefab) == null) CreatePrefab(spec, skill);
                }
            }
            var presentation = AssetDatabase.LoadAssetAtPath<BattleSkillPresentation>(spec.prefab);
            if (!registerOnly) BindStrikeCues(spec, presentation);
            var problems = Validate(spec, presentation);
            if (problems.Count > 0) throw new InvalidOperationException(spec.name + " prefab is incomplete: " + string.Join("; ", problems));
            return presentation;
        }

        /// <summary>Checks a saved prefab against its spec; an empty list means valid. Shared with the EditMode tests.</summary>
        public static IReadOnlyList<string> Validate(Spec spec, BattleSkillPresentation presentation)
        {
            var problems = new List<string>();
            if (presentation == null) { problems.Add("no saved presentation at " + spec.prefab); return problems; }
            if (presentation.SkillId != spec.productionId) problems.Add("skill id " + presentation.SkillId);
            var score = presentation.AuthoredSequence;
            if (score == null) { problems.Add("no authored sequence"); return problems; }
            var cast = score.Sprites.Where(t => t?.Image != null).Select(t => t.Image.name).ToArray();
            var required = spec.tracks.Take(2);
            if (spec.category == "Direct") required = required.Append(spec.tracks[3]);
            foreach (string name in required)
                if (!cast.Contains(name)) problems.Add("missing cast track " + name);
            if (score.Sprites.Any(t => t.Frames == null || t.Frames.Length == 0 || t.Frames.Any(f => f == null))) problems.Add("a cast track has missing frames");
            if (score.Sprites.Any(t => t.Start >= presentation.ContactTime && t.Anchor != SkillAuthoredSequence.Anchor.Caster))
                problems.Add("an impact sprite is still bound");
            if (!score.UseParticleImpacts || !score.ImpactParticles.Any(t => t.System != null)) problems.Add("no procedural contact");
            if (presentation.RecoveryCue == null) problems.Add("no recovery cue");
            if (spec.hits > 1 && (presentation.ImpactStrikeCues.Count != spec.hits || presentation.BlockStrikeCues.Count != spec.hits ||
                presentation.ImpactStrikeCues.Any(c => c == null) || presentation.BlockStrikeCues.Any(c => c == null)))
                problems.Add("authored per-hit impact/block cues");
            var status = presentation.GetComponentInChildren<SkillStatusPresentation>(true);
            if (spec.persistent)
            {
                var art = status != null ? status.Artwork : null;
                var aura = status != null ? status.Aura : null;
                if (aura != null && aura.HasShieldOrbit)
                {
                    var style = aura.FrontRibbon.Style;
                    if (!status.IsShield || style == null || style.Master == null || aura.RearRibbon.Style != style ||
                        !string.Equals(style.Element.ToString(), spec.element, StringComparison.Ordinal) ||
                        aura.FrontRibbon.Rear || !aura.RearRibbon.Rear ||
                        aura.FrontRibbon.GetComponent<Canvas>()?.overrideSorting != true ||
                        aura.RearRibbon.GetComponent<Canvas>()?.overrideSorting != true ||
                        aura.Voice == null || aura.HitCue == null || aura.ExitCue == null)
                        problems.Add("persistent shield master, orbit layers or status cues");
                    else if (!string.IsNullOrEmpty(spec.shieldMaster) && AssetDatabase.GetAssetPath(style.Master) != spec.shieldMaster)
                        problems.Add("incorrect individual shield master");
                }
                else if (art == null || art.Loops.Length == 0 || art.Loops.Any(l => l.Image == null || l.Frames.Length != 4))
                    problems.Add("persistent loop artwork");
                else if (art.Reaction == null || art.Reaction.name != spec.tracks[3] || art.HitCue == null || art.ExitCue == null)
                    problems.Add("persistent reaction or status cues");
            }
            else if (status != null) problems.Add("an attack has a persistent status template");
            if (spec.category == "Direct" && !score.CasterAnimatesAfterContact) problems.Add("a Direct caster must animate its return");
            float end = score.CasterOpacity.Evaluate(1);
            if (Mathf.Abs(end - 1) > .001f) problems.Add("caster opacity does not restore to 1");
            if (Mathf.Abs(score.CasterAdvance.Evaluate(1)) > .001f || Mathf.Abs(score.CasterLift.Evaluate(1)) > .001f)
                problems.Add("caster does not return to its anchor");
            return problems;
        }

        internal static void WriteRoster(IEnumerable<string> ids)
        {
            var list = ids.Distinct(StringComparer.Ordinal).ToArray();
            foreach (string id in list)
                if (BattleSkillPipeline.Find(id) == null) throw new InvalidOperationException("Unknown pipeline skill " + id + ".");
            var text = new StringBuilder();
            text.Append("// <auto-generated>\n// Written by the explicit Editor tool Tools/Aevareth/Skills/Pipeline/Produce Pipeline Skill after it has validated a\n");
            text.Append("// skill's saved prefab, art and audio. Review the diff; do not add ids by hand.\n// </auto-generated>\n");
            text.Append("namespace Aevareth.Adventure\n{\n    public static partial class BattleSkillPipeline\n    {\n");
            text.Append("        // A method, not a field: static field initializers in different partial files have no defined order.\n");
            text.Append("        private static string[] RosterIds() => new string[]\n        {\n");
            foreach (string id in list) text.Append("            \"").Append(id).Append("\",\n");
            text.Append("        };\n    }\n}\n");
            File.WriteAllText(RosterPath, text.ToString().Replace("\n", "\r\n"));
            AssetDatabase.ImportAsset(RosterPath, ImportAssetOptions.ForceUpdate);
        }

        // ---------------------------------------------------------------- prefab templates

        private static float Fps(Spec s, int count, float start, float end) => count / Mathf.Max(.05f, (end - start) * s.duration);

        private static void CreatePrefab(Spec spec, BattleSkill skill)
        {
            var root = BuildPresentation(spec, skill);
            try
            {
                if (!string.IsNullOrEmpty(spec.shieldMaster))
                    WaterShieldOrbitAuthoring.BindIndividualOrbit(root, skill, spec.shieldMaster);
                var saved = PrefabUtility.SaveAsPrefabAsset(root, spec.prefab);
                if (saved == null) throw new InvalidOperationException("Could not save " + spec.name + ".");
                SkillPresentationPolishAuthoring.MarkRefinedContact(saved);
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        /// <summary>
        /// Builds the unsaved presentation hierarchy from the spec's category template and the supplied art and cues. The
        /// caller owns (saves or destroys) the returned root; SkillPipelineDryRunTests exercises it with synthetic assets.
        /// </summary>
        public static GameObject BuildPresentation(Spec spec, BattleSkill skill)
        {
            string slug = spec.productionId.Substring(spec.productionId.IndexOf('-') + 1);
            var frames = ImportFrames(spec.atlas, slug);
            if (frames.Length != 16) throw new InvalidOperationException(spec.name + " requires sixteen original frames.");
            var root = new GameObject(spec.name + " Presentation", typeof(RectTransform), typeof(BattleSkillPresentation));
            root.layer = 5;
            root.GetComponent<RectTransform>().sizeDelta = new Vector2(1080, 1920);
            try
            {
                var view = root.GetComponent<BattleSkillPresentation>();
                var score = root.AddComponent<SkillAuthoredSequence>();
                switch (spec.category)
                {
                    case "Direct": DirectScore(spec, root, score, frames); break;
                    case "Ranged":
                        if (spec.motion == "leafsplit") LeafsplitScore(spec, root, score, frames);
                        else if (spec.productionId == "metal-ferric-salvo" || spec.UsesVolley) VolleyScore(spec, root, score, frames);
                        else if (spec.motion == "falling") FallingScore(spec, root, score, frames);
                        else if (spec.motion == "grid-shear") GridShearScore(spec, root, score, frames);
                        else if (spec.motion == "undertow-collapse") UndertowScore(spec, root, score, frames);
                        else if (spec.motion == "wyrmcoil") WyrmcoilScore(spec, root, score, frames);
                        else if (spec.motion == "heartwood-cadence") HeartwoodCadenceScore(spec, root, score, frames);
                        else if (spec.UsesBeam) BeamScore(spec, root, score, frames);
                        else if (spec.UsesLargeFormation) LargeFormationScore(spec, root, score, frames);
                        else if (spec.UsesTargetFormation) TargetFormationScore(spec, root, score, frames);
                        else RangedScore(spec, root, score, frames);
                        break;
                    case "Debuff": DebuffScore(spec, root, score, frames, skill.DealsDamage); break;
                    case "Buff" when spec.motion == "alloy-reforge": AlloyReforgeScore(spec, root, score, frames); break;
                    case "Shield" when spec.motion == "clearvault-ward": ClearvaultWardScore(spec, root, score, frames); break;
                    default: SupportScore(spec, root, score, frames); break;
                }
                view.Configure(skill, null, null, AssetDatabase.LoadAssetAtPath<Sprite>(spec.icon), Cue(spec, "charge"), Cue(spec, "release"),
                    Cue(spec, "impact"), spec.duration, Cue(spec, "block"), Cue(spec, "recovery"));
                bool attack = skill.DealsDamage;
                view.ConfigureSequence(null, spec.preparation, spec.release, spec.contact, spec.recovery, attack ? .65f : 1f, attack ? .035f : .02f);
                view.ConfigureAuthoredSequence(score);
                if (spec.motion == "split-wing") score.StrikeMarkers = spec.strikeMarkers;
                if (attack)
                {
                    SkillPresentationPolishAuthoring.AddContactParticles(root, view, spec.Accent, spec.Edge, spec.Core,
                        spec.category == "Direct" ? .72f : .65f, new Vector2(0, -65), "Impact " + spec.name.ToLowerInvariant() + " fragments");
                    if (spec.motion != "leafsplit" && spec.productionId != "metal-ferric-salvo" && spec.strikeMarkers is not { Length: > 0 })
                        SkillPresentationPolishAuthoring.AddDirectTargetReaction(score, spec.contact, spec.recovery,
                            spec.category == "Direct" ? 23 : 16, spec.category == "Direct" ? 4 : 2, spec.category == "Direct" ? -4 : -3);
                }
                if (spec.persistent) AuthorStatus(spec, root, skill, frames);
                SkillPresentationPolishAuthoring.RefineSkill(view, skill, spec);
                if (spec.motion == "godspeed") GodspeedScore(spec, score);
                if (!string.IsNullOrEmpty(spec.shieldMaster)) DivineShieldScore(spec, score);
                if (spec.motion is "eclipse-reaper" or "universal-collapse" or "high-noon" or "atlas-overturn" or "jade-descent" or "worldbough-lever")
                    DivineDirectScore(spec, root, score, frames);
                if (spec.motion is "split-wing" or "long-night-bite" or "continental-shoulder" or "sliver-waltz")
                    RefineUltimateDirect(spec, root, score, frames);
                score.ResetEffect();
                return root;
            }
            catch
            {
                UnityEngine.Object.DestroyImmediate(root);
                throw;
            }
        }

        private static AudioClip Cue(Spec spec, string phase) => AssetDatabase.LoadAssetAtPath<AudioClip>(spec.audioPrefix + phase + ".wav") ??
            throw new InvalidOperationException("Missing " + spec.name + " cue: " + phase);

        private static void DivineDirectScore(Spec spec, GameObject root, SkillAuthoredSequence score, Sprite[] frames)
        {
            float r = spec.release, c = spec.contact, v = spec.recovery;
            var edge = score.Sprites[1];
            if (spec.motion == "eclipse-reaper")
            {
                score.CasterAdvance = Curve(0, 0, r, 0, .35f, .36f, .45f, .26f, .55f, .79f, c, 1,
                    c + .07f, 1, v, .52f, .96f, 0, 1, 0);
                score.CasterLift = Curve(0, 0, r, 0, .37f, 45, .49f, 18, c, 16, c + .07f, 16, .97f, 0, 1, 0);
                score.CasterOpacity = Curve(0, 1, r, 1, .36f, .36f, .45f, .59f, .53f, .28f, c - .036f, 1, 1, 1);
                edge.Rotation = Curve(0, -28, .45f, 19, .75f, -14, 1, 8);
                edge.MeleeReach = new Vector2(92, 23);
            }
            else if (spec.motion == "universal-collapse")
            {
                score.CasterAdvance = Curve(0, 0, r, 0, .43f, .48f, .52f, .66f, c, 1, c + .07f, 1,
                    v, .55f, .96f, 0, 1, 0);
                score.CasterLift = Curve(0, 0, r, 12, .36f, 80, .52f, 102, c, 6, c + .07f, 6, v, 26, .96f, 0, 1, 0);
                score.CasterLean = Curve(0, 0, r, -11, .44f, -17, c, 14, c + .07f, 14, v, -4, 1, 0);
                edge.Rotation = Curve(0, 17, .47f, 35, .74f, -21, 1, -36);
                edge.MeleeReach = new Vector2(55, 13);
                var orbit = Track(root, "Outer moons mark the target", frames.Skip(4).Take(4).ToArray(),
                    SkillAuthoredSequence.Anchor.TargetGround, r, c, new Vector2(520, 486), new Vector2(0, 244),
                    Fps(spec, 4, r, c), false, false, Curve(0, .56f, .58f, .96f, 1, .65f),
                    Curve(0, 0, .31f, .68f, .78f, .57f, 1, 0));
                orbit.Rotation = Curve(0, -20, .53f, 22, 1, 44);
                score.Sprites = score.Sprites.Append(orbit).ToArray();
            }
            else if (spec.motion == "high-noon")
            {
                score.CasterAdvance = Curve(0, 0, r, 0, .36f, .22f, .43f, .34f, .52f, .78f, c, 1,
                    c + .07f, 1, v, .63f, 1, 0);
                score.CasterLift = Curve(0, 0, r, 0, .44f, 25, .53f, 35, c, 0, v, 11, 1, 0);
                score.CasterLean = Curve(0, 0, r, -10, .44f, 2, c, 13, c + .07f, 13, .92f, -2, 1, 0);
                edge.Rotation = Curve(0, -12, .46f, -3, 1, 1);
                edge.MeleeReach = new Vector2(149, 28);
            }
            else if (spec.motion == "atlas-overturn")
            {
                score.CasterAdvance = Curve(0, 0, r, 0, .48f, .24f, .58f, .67f, c, 1,
                    c + .085f, 1, v, .72f, .98f, 0, 1, 0);
                score.CasterLift = Curve(0, 0, r, -7, .47f, 33, .57f, 63, c, 5, v, 0, 1, 0);
                score.CasterLean = Curve(0, 0, r, -16, .49f, -9, .59f, 18, c, 20, c + .08f, 20, .94f, -5, 1, 0);
                edge.Rotation = Curve(0, -24, .6f, -6, 1, 25);
                edge.ScaleX = Curve(0, .77f, .54f, .87f, 1, 1.08f);
                edge.MeleeReach = new Vector2(62, -21);
            }
            else if (spec.motion == "worldbough-lever")
            {
                score.CasterAdvance = Curve(0, 0, r, 0, .42f, .53f, .47f, .51f, c, 1,
                    c + .08f, 1, v, .62f, .98f, 0, 1, 0);
                score.CasterLift = Curve(0, 0, r, -3, .42f, 18, .46f, 2, .54f, 32, c, 5, v, 13, 1, 0);
                score.CasterLean = Curve(0, 0, r, -11, .45f, -15, .55f, 3, c, 18, c + .07f, 17, .92f, -2, 1, 0);
                edge.Rotation = Curve(0, 7, .29f, -30, .58f, -14, 1, 26);
                edge.MeleeReach = new Vector2(66, 38);
            }
            else
            {
                score.CasterAdvance = Curve(0, 0, r, 0, .34f, .23f, .47f, .61f, .57f, .78f,
                    c, 1, c + .073f, 1, v, .48f, 1, 0);
                score.CasterLift = Curve(0, 0, r, 0, .38f, 116, .48f, 154, .56f, 112, c, 12,
                    c + .073f, 12, v, 39, .97f, 0, 1, 0);
                score.CasterLean = Curve(0, 0, r, -9, .47f, -12, .61f, 19, c, 15, c + .074f, 15, 1, 0);
                edge.Rotation = Curve(0, 15, .41f, 6, .75f, -21, 1, -30);
                edge.MeleeReach = new Vector2(83, -16);
            }
        }

        private static void DivineShieldScore(Spec spec, SkillAuthoredSequence score)
        {
            score.AnchorCasterSpritesAboveMonster = false;
            score.CameraZoom = Curve(0, 1, 1, 1);
            var gather = score.Sprites[0];
            gather.Size = Vector2.one * 335;
            gather.Offset = new Vector2(0, -125);
            gather.Travel = new Vector2(0, 80);
            gather.TravelProgress = Curve(0, 0, .55f, .28f, 1, 1);
            var gate = score.Sprites[1];
            gate.Size = Vector2.one * 395;
            gate.Offset = new Vector2(0, 12);
            gate.Travel = new Vector2(0, 24);
            gate.ScaleX = Curve(0, .66f, .61f, .93f, 1, 1.04f);
            gate.Opacity = Curve(0, 0, .2f, .54f, .76f, .78f, 1, .42f);
            if (spec.motion == "crucible-wall")
            {
                gather.Travel = new Vector2(0, 48);
                gate.Offset = new Vector2(0, -11);
                gate.Travel = new Vector2(0, 64);
                gate.ScaleY = Curve(0, .52f, .3f, .76f, .9f, 1.03f, 1, 1);
                gate.Opacity = Curve(0, 0, .32f, .72f, .71f, .86f, 1, .48f);
            }
            else if (spec.motion == "polar-vault")
            {
                gather.Offset = new Vector2(0, 38);
                gather.Travel = new Vector2(0, -33);
                gate.Size = Vector2.one * 433;
                gate.ScaleX = Curve(0, .40f, .45f, .71f, .77f, 1.03f, 1, .98f);
                gate.Rotation = Curve(0, -12, .61f, 4, 1, 0);
            }
            else if (spec.motion == "four-gate-ancile")
            {
                gather.Offset = new Vector2(0, -36);
                gather.Rotation = Curve(0, -21, .6f, 7, 1, 0);
                gate.Offset = new Vector2(0, -20);
                gate.ScaleX = Curve(0, .48f, .28f, .53f, .67f, 1.01f, 1, 1);
                gate.ScaleY = Curve(0, .73f, .48f, .98f, 1, 1);
                gate.Rotation = Curve(0, 14, .4f, -8, .75f, 0, 1, 0);
            }
            else if (spec.motion == "living-citadel")
            {
                gather.Offset = new Vector2(0, -164);
                gather.Travel = new Vector2(0, 99);
                gate.ScaleY = Curve(0, .42f, .33f, .58f, .78f, 1.04f, 1, 1);
                gate.Rotation = Curve(0, -11, .43f, 8, 1, 0);
            }
            else if (spec.motion == "drowned-palace")
            {
                gather.Offset = new Vector2(0, -92);
                gather.Rotation = Curve(0, -27, .64f, 18, 1, 5);
                gate.Offset = new Vector2(0, -25);
                gate.Travel = new Vector2(0, 72);
                gate.ScaleX = Curve(0, .57f, .42f, 1.07f, 1, .94f);
            }
        }

        private static SkillAuthoredSequence.SpriteTrack Row(Spec s, GameObject root, Sprite[] frames, int row, int count,
            SkillAuthoredSequence.Anchor anchor, float start, float end, float size, Vector2 offset, bool aim, AnimationCurve scale, AnimationCurve opacity) =>
            Track(root, s.tracks[row], frames.Skip(row * 4).Take(count).ToArray(), anchor, start, end, Vector2.one * size, offset,
                Fps(s, count, start, end), false, aim, scale, opacity);

        private static void Camera(SkillAuthoredSequence score, Spec s, float zoom, float shake)
        {
            score.CameraZoom = Curve(0, 1, s.release, 1 + zoom * .35f, s.contact - .01f, 1 + zoom * .6f, s.contact, 1 + zoom, s.recovery, 1 + zoom * .25f, 1, 1);
            score.CameraShake = shake <= 0 ? Curve(0, 0, 1, 0) : Curve(0, 0, s.contact - .005f, 0, s.contact, shake, s.contact + .09f, 0, 1, 0);
        }

        private static void BeamScore(Spec s, GameObject root, SkillAuthoredSequence score, Sprite[] frames)
        {
            bool water = s.motion == "pressure-beam";
            bool heliograph = s.motion == "heliograph";
            float r = s.release, c = s.contact, v = s.recovery;
            score.EmissionOffset = new Vector2(water ? 59 : 51, water ? 41 : 55);
            score.CasterAnimatesAfterContact = true;
            score.CasterLean = Curve(0, 0, r - .075f, water ? 4 : 2, c, water ? -5 : -2, v, -1, 1, 0);
            score.ProjectileProgress = Curve(0, 0, .38f, water ? .32f : .58f, 1, 1);

            var charge = Row(s, root, frames, 0, 4, SkillAuthoredSequence.Anchor.Caster, s.preparation, r,
                water ? 242 : 234, Vector2.zero, false, Curve(0, .46f, .7f, 1.04f, 1, .94f),
                Curve(0, 0, .26f, .68f, .76f, .9f, 1, .74f));
            charge.Rotation = water ? Curve(0, -48, .66f, 12, 1, 38) : Curve(0, -26, .82f, 4, 1, 0);

            var beam = Row(s, root, frames, 1, 4, SkillAuthoredSequence.Anchor.Beam, r, v,
                water ? 1400 : heliograph ? 1090 : 1280, Vector2.zero, false,
                water ? Curve(0, .42f, .24f, 1.06f, .46f, .98f, .64f, 1.03f, .83f, .77f, 1, .21f)
                    : heliograph ? Curve(0, .16f, .24f, .83f, .37f, 1.04f, .75f, .94f, 1, .07f)
                    : Curve(0, .25f, .26f, 1.02f, .65f, .99f, .84f, .67f, 1, .055f),
                Curve(0, .36f, .21f, .95f, .67f, .93f, .85f, .72f, 1, 0));
            beam.Image.preserveAspect = false;

            var lens = Row(s, root, frames, 2, 4, SkillAuthoredSequence.Anchor.Target, (s.preparation + r) * .5f, c,
                water ? 230 : heliograph ? 340 : 268, new Vector2(0, 10), false, Curve(0, .66f, .57f, 1, 1, .78f),
                Curve(0, 0, .31f, .6f, .81f, .8f, 1, .27f));
            lens.Rotation = water ? Curve(0, -31, .72f, 21, 1, 48) : Curve(0, -42, .62f, -8, 1, 0);
            if (heliograph) lens.Rotation = Curve(0, 46, .36f, 22, .66f, -12, 1, 0);

            var recovery = Row(s, root, frames, 3, 4, SkillAuthoredSequence.Anchor.Caster, v, .98f,
                water ? 186 : 172, Vector2.zero, false, Curve(0, .93f, 1, .73f),
                Curve(0, .71f, .47f, .38f, 1, 0));
            score.Sprites = new[] { charge, beam, lens, recovery };
        }

        private static void RangedScore(Spec s, GameObject root, SkillAuthoredSequence score, Sprite[] f)
        {
            float r = s.release, c = s.contact;
            score.EmissionOffset = new Vector2(115, 90);
            score.CasterAdvance = Curve(0, 0, 1, 0);
            score.ProjectileArc = s.motion == "still" ? 0 : s.motion == "levitate" ? 18 : s.motion == "puff" || s.motion == "hop" ? 46 : 32;
            switch (s.motion)
            {
                case "hop": score.CasterLift = Curve(0, 0, r - .08f, -7, r, 26, r + .12f, 0, 1, 0); break;
                case "levitate": score.CasterLift = Curve(0, 0, .14f, 12, c, 16, s.recovery, 8, .96f, 0, 1, 0); break;
                case "recoil": score.CasterLean = Curve(0, 0, r - .06f, 3, r, -8, r + .05f, -2, r + .12f, -7, r + .2f, 0, 1, 0); break;
                case "squash": score.CasterScaleY = Curve(0, 1, r - .1f, .93f, r, 1.06f, r + .1f, 1, 1, 1); break;
                // Ranged leans stay small: the stage keeps each monster's feet grounded, so a large lean on a big evolved
                // sprite becomes a visible slide toward the enemy. Flick was -9/+10 before 2026-11-14 (see RetuneFlickLean).
                case "flick": score.CasterLean = FlickLean(r); break;
                case "refract":
                    score.CasterLean = Curve(0, 0, r - .07f, -3, r + .055f, 2, c, 0, 1, 0);
                    score.ProjectileArc = 72;
                    score.ProjectileArcShape = Curve(0, 0, .35f, .67f, .57f, .28f, 1, 0);
                    score.CasterAnimatesAfterContact = true;
                    break;
                case "brace": score.CasterScaleX = Curve(0, 1, r - .1f, 1.05f, r, .98f, r + .12f, 1, 1, 1); break;
                case "still": score.CasterLean = Curve(0, 0, r, -2, r + .06f, 1, r + .16f, 0, 1, 0); break;
                case "puff": score.CasterScaleX = Curve(0, 1, r - .1f, 1.06f, r, .97f, r + .1f, 1, 1, 1); break;
                default: score.CasterLean = Curve(0, 0, .2f, -5, r, -3, r + .06f, 4, r + .2f, 0, 1, 0); break;
            }
            score.CasterScaleX = s.motion == "brace" || s.motion == "puff" ? score.CasterScaleX : Curve(0, 1, r - .1f, 1.025f, r + .06f, .98f, r + .2f, 1, 1, 1);
            if (s.motion != "squash") score.CasterScaleY = Curve(0, 1, r - .1f, .975f, r + .06f, 1.025f, r + .2f, 1, 1, 1);
            Camera(score, s, .035f, 4);
            bool casterRecovery = s.motion == "refract";
            score.Sprites = new[]
            {
                Row(s, root, f, 0, 4, SkillAuthoredSequence.Anchor.Caster, .02f, r, 430, Vector2.zero, false, Curve(0, .75f, 1, 1), Curve(0, 0, .15f, 1, 1, 1)),
                // An Area flight frame set is a ground ring, curtain or dome drawn level; aiming it along the travel line would stand it
                // up as a tilted oval. Only single projectiles are aimed.
                Row(s, root, f, 1, 4, SkillAuthoredSequence.Anchor.Projectile, r, c, 390, Vector2.zero, s.delivery != "Area", Curve(0, 1, 1, .85f), Curve(0, 1, .95f, 1, 1, .9f)),
                Row(s, root, f, 2, 4, SkillAuthoredSequence.Anchor.Target, c, .76f, 450, Vector2.zero, false, Curve(0, .7f, 1, 1), Curve(0, 1, .75f, 1, 1, .65f)),
                Row(s, root, f, 3, 4, casterRecovery ? SkillAuthoredSequence.Anchor.Caster : SkillAuthoredSequence.Anchor.Target,
                    .76f, .98f, casterRecovery ? 260 : 450, Vector2.zero, false, Curve(0, 1, 1, 1.07f), Curve(0, .7f, 1, 0))
            };
        }

        private static void TargetFormationScore(Spec spec, GameObject root, SkillAuthoredSequence score, Sprite[] frames)
        {
            bool ground = spec.motion == "ground-crown";
            float release = spec.release, contact = spec.contact;
            score.CasterAnimatesAfterContact = true;
            score.CasterLean = ground
                ? Curve(0, 0, release - .07f, -3, release, 2, contact, 1, spec.recovery, 0)
                : Curve(0, 0, release - .05f, 2, release + .06f, -3, contact, -1, spec.recovery, 0);
            if (ground)
                score.CasterScaleY = Curve(0, 1, release - .07f, .97f, release, 1.035f, contact, 1, 1, 1);
            Camera(score, spec, ground ? .022f : .014f, ground ? 2 : 0);

            var charge = Row(spec, root, frames, 0, 4, SkillAuthoredSequence.Anchor.Caster, .03f, release,
                ground ? 260 : 214, new Vector2(50, 42), false, Curve(0, .84f, 1, 1),
                Curve(0, 0, .23f, .88f, .86f, 1, 1, .72f));
            // The mineral atlas grows upwards from a common baseline. The mirror atlas instead
            // narrows toward the hit socket as progressively taller panes open around it.
            var formation = Row(spec, root, frames, 1, 4,
                ground ? SkillAuthoredSequence.Anchor.TargetGround : SkillAuthoredSequence.Anchor.Target,
                release, contact, ground ? SkillEffectScaleAuthoring.GeodeEruptionFormationSize : SkillEffectScaleAuthoring.ShatterBloomFormationSize,
                new Vector2(0, ground ? SkillEffectScaleAuthoring.GeodeEruptionFormationHeight : 42), false,
                Curve(0, 1, 1, 1), ground ? Curve(0, .54f, .24f, .95f, .88f, 1, 1, .94f)
                    : Curve(0, .33f, .23f, .72f, .76f, .9f, 1, .8f));
            if (!ground)
            {
                formation.ScaleX = Curve(0, 1.04f, .45f, 1, .76f, .78f, 1, .59f);
                formation.Rotation = Curve(0, -7, .5f, 3, .78f, -2, 1, 0);
            }
            var recovery = Row(spec, root, frames, 3, 4, SkillAuthoredSequence.Anchor.Caster,
                spec.recovery, .98f, ground ? 194 : 216, new Vector2(42, -40), false,
                Curve(0, 1, 1, .93f), Curve(0, .55f, .5f, .35f, 1, 0));
            score.Sprites = new[] { charge, formation, recovery };
        }

        private static void GridShearScore(Spec s, GameObject root, SkillAuthoredSequence score, Sprite[] frames)
        {
            float r = s.release, c = s.contact;
            score.CasterAnimatesAfterContact = true;
            score.CasterLean = Curve(0, 0, r - .06f, 2, r + .04f, -2.5f, c, -1, s.recovery, 0);
            var charge = Row(s, root, frames, 0, 4, SkillAuthoredSequence.Anchor.Caster, .03f, r,
                214, new Vector2(54, 40), false, Curve(0, .83f, 1, 1), Curve(0, 0, .23f, .92f, 1, .82f));
            var grid = Row(s, root, frames, 1, 4, SkillAuthoredSequence.Anchor.Target, r, c,
                SkillEffectScaleAuthoring.GridShearFormationSize, new Vector2(0, 76), false,
                Curve(0, 1, 1, 1), Curve(0, .32f, .19f, .82f, .63f, .86f, 1, 1));
            grid.ScaleX = Curve(0, .91f, .62f, .91f, .8f, 1, 1, .85f);
            var recovery = Row(s, root, frames, 3, 4, SkillAuthoredSequence.Anchor.Caster, s.recovery, .98f,
                182, new Vector2(36, 45), false, Curve(0, 1, 1, .88f), Curve(0, .64f, .38f, .57f, 1, 0));
            score.Sprites = new[] { charge, grid, recovery };
        }

        private static void UndertowScore(Spec s, GameObject root, SkillAuthoredSequence score, Sprite[] frames)
        {
            float r = s.release, c = s.contact;
            score.CasterAnimatesAfterContact = true;
            score.CasterScaleX = Curve(0, 1, r - .08f, .97f, r + .06f, 1.025f, c, 1, 1, 1);
            score.CasterLift = Curve(0, 0, r - .08f, 5, r + .08f, 10, c, 0, 1, 0);
            var charge = Row(s, root, frames, 0, 4, SkillAuthoredSequence.Anchor.Caster, .03f, r,
                274, new Vector2(52, 12), false, Curve(0, .75f, .6f, 1, 1, 1), Curve(0, 0, .21f, .86f, 1, .75f));
            var pool = Row(s, root, frames, 1, 4, SkillAuthoredSequence.Anchor.TargetGround, r, c,
                SkillEffectScaleAuthoring.UndertowFormationSize, new Vector2(0, 42), false, Curve(0, .82f, .46f, 1.07f, .76f, 1, 1, .84f),
                Curve(0, .37f, .25f, .78f, .7f, .91f, 1, .96f));
            pool.ScaleY = Curve(0, .7f, .54f, .76f, 1, .61f);
            pool.Rotation = Curve(0, -6, .38f, 3, .7f, 6, 1, 1);
            var recovery = Row(s, root, frames, 3, 4, SkillAuthoredSequence.Anchor.Caster, s.recovery, .98f,
                190, new Vector2(36, -31), false, Curve(0, .86f, 1, 1), Curve(0, .51f, .45f, .35f, 1, 0));
            score.Sprites = new[] { charge, pool, recovery };
        }

        private static void WyrmcoilScore(Spec s, GameObject root, SkillAuthoredSequence score, Sprite[] frames)
        {
            float r = s.release, c = s.contact;
            score.CasterAnimatesAfterContact = true;
            score.CasterLean = Curve(0, 0, r - .09f, -4, r + .035f, 2.5f, c, 1, s.recovery, 0);
            score.CasterScaleY = Curve(0, 1, r - .08f, .97f, r + .05f, 1.026f, c, 1);
            var charge = Row(s, root, frames, 0, 4, SkillAuthoredSequence.Anchor.Caster, .03f, r,
                288, new Vector2(53, 48), false, Curve(0, .72f, .72f, 1, 1, 1), Curve(0, 0, .24f, .92f, 1, .84f));
            var jaws = Row(s, root, frames, 1, 4, SkillAuthoredSequence.Anchor.TargetGround, r, c,
                538, new Vector2(0, 200), false, Curve(0, .86f, .62f, 1, 1, 1),
                Curve(0, .46f, .22f, .91f, .82f, 1, 1, .97f));
            // The silhouette opens first. Only the final pose closes on the hit socket.
            jaws.ScaleX = Curve(0, 1, .53f, 1.07f, .79f, 1.025f, 1, .80f);
            jaws.ScaleY = Curve(0, .94f, .62f, 1, 1, 1);
            var recovery = Row(s, root, frames, 3, 4, SkillAuthoredSequence.Anchor.Caster, s.recovery, .98f,
                232, new Vector2(34, 39), false, Curve(0, 1, 1, .75f), Curve(0, .64f, .36f, .53f, 1, 0));
            score.Sprites = new[] { charge, jaws, recovery };
        }

        private static void AlloyReforgeScore(Spec s, GameObject root, SkillAuthoredSequence score, Sprite[] frames)
        {
            float r = s.release, c = s.contact;
            score.CasterAnimatesAfterContact = true;
            score.CasterScaleY = Curve(0, 1, r, .985f, c, 1.03f, s.recovery, 1);
            var charge = Row(s, root, frames, 0, 4, SkillAuthoredSequence.Anchor.Caster, .03f, r,
                244, new Vector2(45, -17), false, Curve(0, .76f, 1, 1), Curve(0, 0, .2f, .89f, 1, .83f));
            var plates = Row(s, root, frames, 1, 4, SkillAuthoredSequence.Anchor.TargetGround, r, c,
                522, new Vector2(0, 66), false, Curve(0, .90f, .64f, 1, 1, 1),
                Curve(0, .45f, .18f, .86f, .74f, .97f, 1, .97f));
            plates.ScaleY = Curve(0, .73f, .7f, .82f, 1, .78f);
            plates.Rotation = Curve(0, 6, .62f, -2, 1, 0);
            var recovery = Row(s, root, frames, 3, 4, SkillAuthoredSequence.Anchor.Caster, s.recovery, .98f,
                210, new Vector2(27, -61), false, Curve(0, 1, 1, .8f), Curve(0, .54f, 1, 0));
            score.Sprites = new[] { charge, plates, recovery };
        }

        private static void HeartwoodCadenceScore(Spec s, GameObject root, SkillAuthoredSequence score, Sprite[] frames)
        {
            float release = s.release, recovery = s.recovery;
            score.StrikeMarkers = s.strikeMarkers;
            score.CasterAnimatesAfterContact = true;
            score.CasterLean = Curve(0, 0, release - .08f, -3, release + .04f, 3, s.contact, 1.5f, recovery, 0);
            score.CasterScaleY = Curve(0, 1, release - .07f, .963f, release + .05f, 1.025f, s.contact, 1);
            var charge = Row(s, root, frames, 0, 4, SkillAuthoredSequence.Anchor.Caster, s.preparation, release,
                240, new Vector2(52, -18), false, Curve(0, .8f, 1, 1), Curve(0, 0, .2f, .94f, 1, .78f));
            // Lead with small roots, then unfold, compress and split at the three resolved contacts.
            var poses = new[] { 4, 4, 5, 6, 7, 8, 9, 10, 9, 10, 11, 13, 14 }.Select(index => frames[index]).ToArray();
            var trunks = Track(root, s.tracks[1], poses, SkillAuthoredSequence.Anchor.TargetGround, release, recovery,
                Vector2.one * 564, new Vector2(0, 230), Fps(s, poses.Length, release, recovery), false, false,
                Curve(0, .94f, .33f, 1, 1, 1), Curve(0, .4f, .17f, .91f, .77f, .99f, .90f, .83f, 1, 0));
            var settle = Row(s, root, frames, 3, 4, SkillAuthoredSequence.Anchor.Caster, recovery, .98f,
                148, new Vector2(55, -47), false, Curve(0, 1, 1, .83f), Curve(0, .55f, 1, 0));
            score.Sprites = new[] { charge, trunks, settle };
        }

        private static void ClearvaultWardScore(Spec s, GameObject root, SkillAuthoredSequence score, Sprite[] frames)
        {
            float release = s.release, contact = s.contact;
            score.CasterAnimatesAfterContact = true;
            score.CasterScaleY = Curve(0, 1, release, .981f, contact, 1.03f, s.recovery, 1);
            var charge = Row(s, root, frames, 0, 3, SkillAuthoredSequence.Anchor.Caster, s.preparation, release,
                253, new Vector2(43, 27), false, Curve(0, .85f, 1, 1), Curve(0, 0, .24f, .93f, 1, .79f));
            var panes = frames.Skip(4).Take(8).Concat(new[] { frames[10], frames[11] }).ToArray();
            // Match the feet to the self-targeted ground point; the opening remains clear at activation.
            var vault = Track(root, s.tracks[1], panes, SkillAuthoredSequence.Anchor.TargetGround, release, s.recovery,
                Vector2.one * 508, new Vector2(0, 222), Fps(s, panes.Length, release, s.recovery), false, false,
                Curve(0, .95f, .5f, 1, 1, 1), Curve(0, .45f, .28f, .92f, .67f, .96f, 1, 0));
            vault.ScaleX = Curve(0, .93f, .52f, 1.04f, .68f, 1, 1, 1);
            var settle = Track(root, s.tracks[3], frames.Skip(14).Take(2).ToArray(), SkillAuthoredSequence.Anchor.Caster,
                s.recovery, .98f, Vector2.one * 192, new Vector2(38, -53), Fps(s, 2, s.recovery, .98f), false, false,
                Curve(0, 1, 1, .84f), Curve(0, .64f, 1, 0));
            score.Sprites = new[] { charge, vault, settle };
        }

        private static void FallingScore(Spec s, GameObject root, SkillAuthoredSequence score, Sprite[] frames)
        {
            float release = s.release, contact = s.contact;
            score.CasterLean = Curve(0, 0, release - .06f, -3, release, 2, contact, 0, 1, 0);
            var charge = Row(s, root, frames, 0, 4, SkillAuthoredSequence.Anchor.Caster, .04f, release,
                280, new Vector2(0, 70), false, Curve(0, .48f, 1, 1), Curve(0, 0, .18f, 1, 1, 1));
            var fall = Track(root, s.tracks[1], frames.Skip(4).Take(8).ToArray(), SkillAuthoredSequence.Anchor.Target,
                release, contact, Vector2.one * SkillEffectScaleAuthoring.TimberfallFormationSize, new Vector2(0, 330),
                Fps(s, 8, release, contact), false, false,
                Curve(0, .86f, 1, 1), Curve(0, .48f, .22f, 1, 1, 1));
            fall.Travel = new Vector2(0, -287);
            fall.TravelProgress = Curve(0, 0, .28f, .061f, .69f, .46f, 1, 1);
            score.Sprites = new[] { charge, fall };
            if (s.productionId == "wood-ultimate-acorn-knock")
            {
                score.CasterAnimatesAfterContact = true;
                fall.Size = new Vector2(455, 490);
                fall.Offset = new Vector2(-86, 332);
                fall.Travel = new Vector2(86, -326);
                fall.Rotation = Curve(0, -35, .54f, -18, 1, 9);
                var caps = Row(s, root, frames, 3, 4, SkillAuthoredSequence.Anchor.Caster, s.recovery, .98f, 208,
                    new Vector2(44, 24), false, Curve(0, 1, 1, .71f), Curve(0, .63f, .4f, .37f, 1, 0));
                score.Sprites = new[] { charge, fall, caps };
            }
        }

        private static void VolleyScore(Spec spec, GameObject root, SkillAuthoredSequence score, Sprite[] frames)
        {
            float release = spec.release, contact = spec.contact, recovery = spec.recovery;
            score.CasterAnimatesAfterContact = true;
            score.CasterScaleX = Curve(0, 1, release - .08f, 1.04f, release, .98f, release + .18f, 1, 1, 1);
            score.ProjectileProgress = new AnimationCurve(new Keyframe(0, 0, 0, .55f), new Keyframe(1, 1, 1.5f, 0));
            score.StrikeMarkers = Enumerable.Range(0, spec.hits)
                .Select(index => Mathf.Lerp(contact, recovery, index / (float)spec.hits)).ToArray();
            if (spec.UsesVolley) score.StrikeMarkers = spec.strikeMarkers;
            var (arc, lane, width, height, stagger, aim) = spec.motion switch
            {
                "furnace-gates" => (32f, 75f, 390f, 220f, .097f, true),
                "stormsmith-chain" => (118f, 47f, 456f, 236f, .105f, true),
                "venom-garden" => (304f, 70f, 280f, 330f, .112f, false),
                "magnetic-siege" => (19f, 98f, 365f, 226f, .102f, true),
                _ => (0f, 33f, 225f, 225f, .065f, true)
            };
            if (spec.UsesVolley) score.ProjectileArc = arc;
            var tracks = new List<SkillAuthoredSequence.SpriteTrack>
            {
                Row(spec, root, frames, 0, 4, SkillAuthoredSequence.Anchor.Caster, .02f, release, 310, new Vector2(42, 25), false,
                    Curve(0, .57f, 1, 1), Curve(0, 0, .24f, 1, 1, 1))
            };
            for (int i = 0; i < spec.hits; i++)
            {
                float start = release + i * stagger, end = score.StrikeMarkers[i];
                var flight = Track(root, i == 0 ? spec.tracks[1] : spec.tracks[1] + " " + (i + 1), frames.Skip(4).Take(4).ToArray(),
                    SkillAuthoredSequence.Anchor.Projectile, start, end, new Vector2(width, height), Vector2.zero,
                    Fps(spec, 4, start, end), false, aim, Curve(0, .72f, .42f, 1, 1, .84f), Curve(0, 1, 1, 1));
                flight.IndependentFlight = true;
                flight.FlightLaneHeight = (i - 1) * lane;
                if (spec.UsesVolley) flight.Image.preserveAspect = !aim;
                flight.Rotation = Curve(0, (i - 1) * 10f, 1, 0);
                tracks.Add(flight);
            }
            tracks.Add(Row(spec, root, frames, 3, 4, SkillAuthoredSequence.Anchor.Caster, recovery, .98f, 225, new Vector2(40, -28), false,
                Curve(0, .85f, 1, 1), Curve(0, .65f, 1, 0)));
            score.Sprites = tracks.ToArray();
        }

        private static void LeafsplitScore(Spec s, GameObject root, SkillAuthoredSequence score, Sprite[] f)
        {
            float r = s.release, c = s.contact, step = (.76f - c) / 4f;
            score.EmissionOffset = new Vector2(135, 115);
            score.CasterAnimatesAfterContact = true;
            score.CasterAdvance = Curve(0, 0, 1, 0);
            score.CasterLean = Curve(0, 0, r - .06f, -3, r, 3, c, 0, 1, 0);
            score.CasterScaleX = Curve(0, 1, r - .06f, 1.025f, c, 1, 1, 1);
            score.CasterScaleY = Curve(0, 1, r - .06f, .975f, c, 1, 1, 1);
            score.ProjectileArc = 20;
            Camera(score, s, .025f, 0);
            score.CameraShake = Curve(0, 0, c - .001f, 0, c, 3, c + step * .65f, 0,
                c + step, 3, c + step * 1.65f, 0, c + step * 2, 3, c + step * 2.65f, 0, 1, 0);
            score.AuthoredTargetReaction = true;
            score.TargetRecoil = Curve(0, 0, c - .001f, 0, c, 16, c + step * .65f, 2,
                c + step, 18, c + step * 1.65f, 2, c + step * 2, 20, s.recovery, 0, 1, 0);
            score.TargetLean = Curve(0, 0, c - .001f, 0, c, -3, c + step * .65f, 0,
                c + step, 3, c + step * 1.65f, 0, c + step * 2, -3, s.recovery, 0, 1, 0);
            var charge = Row(s, root, f, 0, 4, SkillAuthoredSequence.Anchor.Caster, .02f, r, 480,
                Vector2.zero, false, Curve(0, .55f, 1, 1.15f), Curve(0, 0, .2f, .8f, 1, 1));
            var flights = new SkillAuthoredSequence.SpriteTrack[3];
            for (int i = 0; i < 3; i++)
            {
                float end = c + i * step;
                flights[i] = Track(root, i == 0 ? s.tracks[1] : "Split leaf " + (i + 1), f.Skip(4).Take(4).ToArray(),
                    SkillAuthoredSequence.Anchor.Projectile, r + i * .025f, end, new Vector2(270, 190),
                    new Vector2(-i * 90, (i - 1) * 48), Fps(s, 4, r + i * .025f, end), false, true,
                    Curve(0, .8f, 1, 1), Curve(0, 1, 1, 1));
                flights[i].Travel = new Vector2(i * 90, -(i - 1) * 48);
                flights[i].Rotation = Curve(0, (i - 1) * 12, 1, (i - 1) * 6);
            }
            var contact = Row(s, root, f, 2, 4, SkillAuthoredSequence.Anchor.Target, c, .76f, 350,
                Vector2.zero, false, Curve(0, .8f, 1, 1), Curve(0, 1, .85f, 1, 1, 0));
            contact.Rotation = Curve(0, -12, .33f, 10, .66f, -6, 1, 0);
            var dissolve = Row(s, root, f, 3, 4, SkillAuthoredSequence.Anchor.Target, .76f, .98f, 360,
                Vector2.zero, false, Curve(0, 1, 1, 1.1f), Curve(0, .8f, 1, 0));
            score.Sprites = new[] { charge, flights[0], flights[1], flights[2], contact, dissolve };
            var material = AssetDatabase.LoadAssetAtPath<Material>(Root + "Art/VFX/LeafDart/leaf-dart-pollen.mat") ?? throw new InvalidOperationException("Missing Leaf Dart pollen material.");
            score.Particles = new[] {
                Particles(root, "Leafsplit gathering pollen", material, f[15], SkillAuthoredSequence.Anchor.Caster, .08f, r, 10, 12, 18, true),
                Particles(root, "Leafsplit flight pollen", material, f[15], SkillAuthoredSequence.Anchor.Projectile, r, c + 2 * step, 12, 20, 24, false),
                Particles(root, "Leafsplit dissolving motes", material, f[15], SkillAuthoredSequence.Anchor.Target, .76f, .98f, 10, 0, 55, false)
            };
            var glowMaterial = AssetDatabase.LoadAssetAtPath<Material>(SkillShaderParticlePolishAuthoring.MaterialPath("grass-leaf-dart")) ?? throw new InvalidOperationException("Missing Leaf Dart glow material.");
            var glowObject = new GameObject("Leafsplit charge glow", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(SkillGlowLayer));
            glowObject.layer = root.layer; glowObject.transform.SetParent(root.transform, false);
            glowObject.transform.SetSiblingIndex(charge.Image.transform.GetSiblingIndex());
            var image = glowObject.GetComponent<Image>(); image.sprite = f[0]; image.material = glowMaterial; image.raycastTarget = false; image.enabled = false;
            score.Glows = new[] { new SkillAuthoredSequence.GlowTrack { Image = image, Layer = glowObject.GetComponent<SkillGlowLayer>(), Source = 0,
                Tint = new Color(.55f, 1, .35f), Intensity = Curve(0, 0, .12f, .18f, r, .45f, 1, 0) } };
        }

        private static AnimationCurve FlickLean(float release) => Curve(0, 0, release - .08f, -6, release, 4, release + .1f, 0, 1, 0);

        /// <summary>
        /// Explicit, narrow fix for prefabs saved with the original flick lean (-9 then +10 degrees), which made large evolved
        /// casters slide toward the enemy through grounding. Only an untouched original curve is replaced; Inspector-tuned curves
        /// and every other prefab value are left alone.
        /// </summary>
        [MenuItem("Tools/Aevareth/Skills/Pipeline/Retune Flick Lean")]
        public static void RetuneFlickLean()
        {
            if (!Application.isBatchMode || !JourneySavePaths.IsTestSession)
                throw new InvalidOperationException("Use a closed batch Editor with AEVARETH_TEST_SESSION.");
            PlatformerWorldSceneAuthoring.RequireIdleCleanScenes();
            int changed = 0;
            foreach (var spec in LoadSpecs().Where(s => s.motion == "flick" && File.Exists(s.prefab)))
            {
                var root = PrefabUtility.LoadPrefabContents(spec.prefab);
                try
                {
                    var score = root.GetComponent<SkillAuthoredSequence>();
                    var keys = score != null ? score.CasterLean.keys : Array.Empty<Keyframe>();
                    bool original = keys.Length == 5 && Mathf.Approximately(keys[1].value, -9) && Mathf.Approximately(keys[2].value, 10) &&
                        Mathf.Approximately(keys[2].time, spec.release);
                    if (!original) continue;
                    score.CasterLean = FlickLean(spec.release);
                    if (PrefabUtility.SaveAsPrefabAsset(root, spec.prefab) == null) throw new InvalidOperationException("Could not save " + spec.prefab + ".");
                    changed++;
                }
                finally { PrefabUtility.UnloadPrefabContents(root); }
            }
            AssetDatabase.SaveAssets();
            Debug.Log("AEVARETH_FLICK_LEAN: " + changed + " prefab(s) retuned.");
        }

        /// <summary>
        /// Explicit, narrow fix for Area prefabs saved while the Ranged template still aimed its flight frame set: a level ground
        /// ring or dome rotated along the travel line stood up as a tilted oval. Only the aim flag of the projectile-anchored
        /// flight track changes; every other prefab value is left alone. Idempotent.
        /// </summary>
        [MenuItem("Tools/Aevareth/Skills/Pipeline/Level Area Flight Tracks")]
        public static void LevelAreaFlightTracks()
        {
            if (!Application.isBatchMode || !JourneySavePaths.IsTestSession)
                throw new InvalidOperationException("Use a closed batch Editor with AEVARETH_TEST_SESSION.");
            PlatformerWorldSceneAuthoring.RequireIdleCleanScenes();
            int changed = 0;
            foreach (var spec in LoadSpecs().Where(s => s.delivery == "Area" && File.Exists(s.prefab)))
            {
                var root = PrefabUtility.LoadPrefabContents(spec.prefab);
                try
                {
                    var score = root.GetComponent<SkillAuthoredSequence>();
                    var flight = score != null ? score.Sprites.Where(t => t.Anchor == SkillAuthoredSequence.Anchor.Projectile && t.Aim).ToArray() : Array.Empty<SkillAuthoredSequence.SpriteTrack>();
                    if (flight.Length == 0) continue;
                    foreach (var track in flight) track.Aim = false;
                    if (PrefabUtility.SaveAsPrefabAsset(root, spec.prefab) == null) throw new InvalidOperationException("Could not save " + spec.prefab + ".");
                    changed++;
                }
                finally { PrefabUtility.UnloadPrefabContents(root); }
            }
            AssetDatabase.SaveAssets();
            Debug.Log("AEVARETH_AREA_FLIGHT_LEVEL: " + changed + " prefab(s) levelled.");
        }

        private static void DirectScore(Spec s, GameObject root, SkillAuthoredSequence score, Sprite[] f)
        {
            float r = s.release, c = s.contact, v = s.recovery;
            score.CasterAnimatesAfterContact = true;
            score.CasterAdvance = Curve(0, 0, r, 0, r + .10f, .24f, r + .20f, .78f, c, 1, c + .13f, 1, v - .02f, .85f, v + .08f, .3f, .96f, 0, 1, 0);
            score.CasterLean = Curve(0, 0, .18f, -8, r, -5, r + .14f, 11, c, 16, c + .09f, 9, v - .08f, -5, v + .08f, -3, .96f, 0, 1, 0);
            score.CasterScaleX = Curve(0, 1, .18f, 1.04f, r, .98f, r + .16f, 1, 1, 1);
            score.CasterScaleY = Curve(0, 1, .18f, .94f, r, 1.04f, r + .16f, 1, 1, 1);
            switch (s.motion)
            {
                case "bound": score.CasterLift = Curve(0, 0, r, 0, r + .07f, 34, r + .14f, 0, r + .21f, 30, c, 0, v, 0, v + .07f, 22, .94f, 0, 1, 0); break;
                case "aerial": score.CasterLift = Curve(0, 0, r, 0, r + .12f, 20, c - .04f, 64, c, 42, c + .1f, 30, v + .04f, 46, .94f, 0, 1, 0); break;
                case "surf": score.CasterLift = Curve(0, 0, .16f, 18, r, 26, c - .05f, 30, c, 12, v, 10, v + .08f, 22, .95f, 0, 1, 0); break;
                case "glide": score.CasterLift = Curve(0, 0, r, 6, c, 10, v, 10, .95f, 0, 1, 0); break;
                case "burrow":
                    score.CasterLift = Curve(0, 0, r, -14, c - .04f, -18, c, 22, c + .08f, 0, v, -14, .95f, 0, 1, 0);
                    score.CasterOpacity = Curve(0, 1, r - .02f, 1, r + .05f, .35f, c - .04f, .35f, c, 1, v, 1, v + .04f, .35f, .93f, .35f, .98f, 1, 1, 1);
                    break;
                case "vanish":
                    score.CasterOpacity = Curve(0, 1, r - .03f, 1, r + .03f, 0, c - .06f, 0, c - .005f, 1, v, 1, v + .04f, 0, .93f, 0, .98f, 1, 1, 1);
                    break;
                case "transform":
                    // The caster cross-fades into the lance track (row 2 on the caster anchor) and back; both are never fully visible.
                    score.CasterOpacity = Curve(0, 1, r - .05f, 1, r + .04f, 0, c + .1f, 0, v + .02f, 0, v + .1f, 1, 1, 1);
                    break;
                case "zigzag": score.CasterLean = Curve(0, 0, r, -6, r + .06f, 12, r + .12f, -10, r + .18f, 12, c, 18, c + .1f, 6, v + .06f, -10, v + .12f, 8, .96f, 0, 1, 0); break;
                case "lunge": score.CasterLift = Curve(0, 0, r, 0, r + .14f, 18, c, 4, v + .06f, 14, .95f, 0, 1, 0); break;
            }
            Camera(score, s, .045f, 5);
            bool transform = s.motion == "transform";
            score.Sprites = new[]
            {
                Row(s, root, f, 0, 4, SkillAuthoredSequence.Anchor.Caster, .03f, r, 530, new Vector2(35, 0), false, Curve(0, .65f, 1, 1), Curve(0, 0, .2f, 1, 1, .9f)),
                Row(s, root, f, 1, 4, SkillAuthoredSequence.Anchor.Caster, r, c, transform ? 560 : 540, new Vector2(70, 5), false, Curve(0, 1, 1, .9f),
                    transform ? Curve(0, 0, .18f, 1, .9f, 1, 1, .6f) : Curve(0, 1, .85f, 1, 1, .5f)),
                Row(s, root, f, 2, 4, SkillAuthoredSequence.Anchor.Target, c, .70f, 480, Vector2.zero, false, Curve(0, .65f, .3f, 1, 1, 1.04f), Curve(0, 1, .8f, 1, 1, .7f)),
                Row(s, root, f, 3, 4, SkillAuthoredSequence.Anchor.Caster, v, .98f, 500, new Vector2(-30, 0), false, Curve(0, 1, 1, .8f), Curve(0, .75f, 1, 0))
            };
        }

        private static void DebuffScore(Spec s, GameObject root, SkillAuthoredSequence score, Sprite[] f, bool damaging)
        {
            float r = s.release, c = s.contact;
            float formationSize = s.productionId switch
            {
                "dark-hollow-curse" => SkillEffectScaleAuthoring.HollowCurseFormationSize,
                "ice-permafrost-seal" => SkillEffectScaleAuthoring.PermafrostSealFormationSize,
                _ => 460f
            };
            score.CasterAdvance = Curve(0, 0, 1, 0);
            score.CasterLean = Curve(0, 0, .18f, -5, r, -3, r + .08f, 4, r + .2f, 0, 1, 0);
            score.CasterScaleY = Curve(0, 1, .18f, .975f, r + .06f, 1.025f, r + .2f, 1, 1, 1);
            Camera(score, s, damaging ? .035f : .025f, damaging ? 4 : 0);
            score.Sprites = new[]
            {
                Row(s, root, f, 0, 4, SkillAuthoredSequence.Anchor.Caster, .02f, r, 420, Vector2.zero, false, Curve(0, .75f, 1, 1), Curve(0, 0, .15f, 1, 1, 1)),
                Row(s, root, f, 1, 4, SkillAuthoredSequence.Anchor.Target, r, c, formationSize, Vector2.zero, false, Curve(0, .8f, 1, 1), Curve(0, 0, .15f, 1, .9f, 1, 1, .85f)),
                Row(s, root, f, 2, 4, SkillAuthoredSequence.Anchor.Target, c, .95f, 380, Vector2.zero, false, Curve(0, .9f, 1, 1), Curve(0, 1, .8f, 1, 1, 0))
            };
        }

        private static void SupportScore(Spec s, GameObject root, SkillAuthoredSequence score, Sprite[] f)
        {
            float p = s.preparation, r = s.release, c = s.contact;
            bool shield = s.category == "Shield";
            bool blossom = s.motion == "blossom";
            Vector2 offset = blossom ? new Vector2(65, 85) : Vector2.zero;
            var (gatherSize, openingSize, contactSize) = blossom ? (180, 225, 245) : shield ? (260, 270, 260) : (360, 420, 300);
            score.CasterAdvance = Curve(0, 0, 1, 0);
            score.CasterLean = Curve(0, 0, p, -4, r, -2, c, 2, 1, 0);
            score.CasterScaleX = Curve(0, 1, p, 1.03f, c, 1.03f, 1, 1);
            score.CasterScaleY = Curve(0, 1, p, .95f, c, .95f, 1, 1);
            score.CameraZoom = Curve(0, 1, p, 1.03f, r, 1.05f, c, 1.05f, s.recovery, 1.03f, 1, 1);
            score.CameraShake = Curve(0, 0, 1, 0);
            score.AnchorCasterSpritesAboveMonster = shield;
            score.CasterTopGap = 12f;
            score.Sprites = new[]
            {
                Row(s, root, f, 0, 4, SkillAuthoredSequence.Anchor.Caster, p, r, gatherSize, offset, false, Curve(0, .65f, 1, 1), Curve(0, 0, .1f, 1, .9f, 1, 1, 0)),
                Row(s, root, f, 1, 4, SkillAuthoredSequence.Anchor.Caster, r, c, openingSize, offset, false, Curve(0, .8f, 1, 1), Curve(0, .8f, .1f, 1, .9f, 1, 1, .6f)),
                Row(s, root, f, 2, 4, SkillAuthoredSequence.Anchor.Caster, c, .92f, contactSize, offset, false, Curve(0, 1, 1, 1), Curve(0, 1, .8f, 1, 1, 0))
            };
        }

        private static void AuthorStatus(Spec s, GameObject root, BattleSkill skill, Sprite[] frames)
        {
            bool shield = s.category == "Shield", onTarget = s.category == "Debuff";
            var status = SkillStatusPresentation.Create(root.transform, skill, s.Accent);
            if (status == null) throw new InvalidOperationException("The persistent status template is unavailable.");
            var art = status.gameObject.AddComponent<SkillPersistentArtwork>();
            art.FollowMonsterHead = true;
            art.HeadGap = 12;
            art.TransparentTopMargin = .22f;
            art.EffectScale = .65f;
            var loopFrames = frames.Skip(8).Take(4).ToArray();
            Vector2 size = shield ? new Vector2(175, 225) : new Vector2(250, 250);
            var anchor = onTarget ? SkillAuthoredSequence.Anchor.Target : SkillAuthoredSequence.Anchor.Caster;
            var loop = Track(status.gameObject, s.tracks[2], loopFrames, anchor, 0, 1, size, Vector2.zero, 5, true, false, Curve(0, 1, 1, 1), Curve(0, 1, 1, 1)).Image;
            art.Loops = new[]
            {
                new SkillPersistentArtwork.LoopTrack { Image = loop, Frames = loopFrames, Size = size, MinimumHits = shield ? 0 : 1, FramesPerSecond = 5,
                    Bob = shield ? 1 : 2, Sway = shield ? 0 : 1, Opacity = shield ? .96f : .9f, ScalePulse = shield ? .018f : 0, OpacityPulse = shield ? .07f : 0,
                    CycleSeconds = shield ? .8f : 2 }
            };
            var reactionFrames = frames.Skip(12).Take(4).ToArray();
            art.Reaction = Track(status.gameObject, s.tracks[3], reactionFrames, anchor, 0, 1, size, Vector2.zero, 6, false, false,
                Curve(0, 1, 1, 1), Curve(0, 1, 1, 0)).Image;
            art.ReactionFrames = reactionFrames;
            art.HitFrameCount = 2;
            art.ExitStartFrame = 2;
            art.ReactionOrigin = Vector2.zero;
            art.ReactionDuration = shield ? .36f : .42f;
            art.ReactionTravel = shield ? new Vector2(9, 0) : new Vector2(20, 18);
            art.ExitTravel = shield ? new Vector2(0, -20) : new Vector2(0, 25);
            art.HideLoopDuringReaction = !shield;
            art.Voice = status.gameObject.AddComponent<AudioSource>();
            art.Voice.playOnAwake = false;
            art.Voice.spatialBlend = 0;
            art.Voice.loop = false;
            art.HitCue = Cue(s, "status-hit");
            art.ExitCue = Cue(s, "status-exit");
            status.ConfigureArtwork(art);
            art.Stop();
            status.gameObject.SetActive(false);
        }
    }
}

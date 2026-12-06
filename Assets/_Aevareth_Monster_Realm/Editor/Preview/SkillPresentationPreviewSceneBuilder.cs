using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Aevareth.Adventure;
using Aevareth.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using static Aevareth.Editor.StartupSceneBuilder;

namespace Aevareth.Editor
{
    /// <summary>Captures actual authored skill prefab instances without starting combat or saving scenes.</summary>
    public static class SkillPresentationPreviewSceneBuilder
    {
        private const string Root = "Assets/_Aevareth_Monster_Realm";
        private const string BattlePath = Root + "/Scenes/Battle/Battle.unity";
        private const int Width = 360;
        private const int Height = 640;
        private static readonly float[] Phases = { 0.17f, 0.40f, 0.56f, 0.78f };
        private static readonly string[] PhaseNames = { "charge", "release", "impact", "recovery" };

        [MenuItem("Tools/Aevareth/Render Actual Skill Prefab Previews")]
        public static void RenderPreviews()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Capture skill prefab previews outside Play Mode.");
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).isDirty)
                    throw new InvalidOperationException("Skill preview capture requires clean saved Editor scenes.");
            string output = OutputDirectory();
            SceneSetup[] previous = EditorSceneManager.GetSceneManagerSetup();
            var manifest = new CaptureManifest();
            string requestedSize = Environment.GetEnvironmentVariable("AEVARETH_PREVIEW_SIZE");
            if (!string.IsNullOrWhiteSpace(requestedSize))
            {
                string[] dimensions = requestedSize.Split('x');
                if (dimensions.Length != 2 || !int.TryParse(dimensions[0], out manifest.Width) ||
                    !int.TryParse(dimensions[1], out manifest.Height) || manifest.Width < 1 || manifest.Width > 1080 ||
                    manifest.Height <= manifest.Width || manifest.Height > 1920)
                    throw new ArgumentException("Set AEVARETH_PREVIEW_SIZE to a portrait size, for example 540x1200.");
            }
            try
            {
                Scene scene = EditorSceneManager.OpenScene(BattlePath, OpenSceneMode.Single);
                Canvas canvas = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<Canvas>(true))
                    .Single(candidate => candidate.GetComponent<BattleScreen>() != null);
                BattleScreen screen = canvas.GetComponent<BattleScreen>();
                BattleStageLayout layout = canvas.GetComponent<BattleStageLayout>();
                BattleCinematicPlayer player = canvas.GetComponent<BattleCinematicPlayer>();
                if (layout == null || player == null || canvas.worldCamera == null)
                    throw new InvalidOperationException("Rebuild Battle with its native arena and cinematic player before capturing skill prefabs.");
                var cinematic = new SerializedObject(player);
                var catalog = cinematic.FindProperty("_catalog").objectReferenceValue as BattleSkillPresentationCatalog;
                var effectRoot = cinematic.FindProperty("_effectRoot").objectReferenceValue as RectTransform;
                var arena = cinematic.FindProperty("_arena").objectReferenceValue as RectTransform;
                if (catalog == null || catalog.Count != BattleSkills.All.Count || effectRoot == null || arena == null || !effectRoot.IsChildOf(arena))
                    throw new InvalidOperationException("The authored Battle scene must reference all skill prefabs inside its arena.");
                var view = new SerializedObject(screen);
                Image casterArt = view.FindProperty("_playerArt").objectReferenceValue as Image;
                Image targetArt = view.FindProperty("_enemyArt").objectReferenceValue as Image;
                Text message = view.FindProperty("_message").objectReferenceValue as Text;
                if (casterArt == null || targetArt == null)
                    throw new InvalidOperationException("The authored battle needs both grounded monster images.");
                MapDefinition[] maps = AssetDatabase.FindAssets("t:MapDefinition", new[] { Root + "/Data/Adventure/Maps" })
                    .Select(guid => AssetDatabase.LoadAssetAtPath<MapDefinition>(AssetDatabase.GUIDToAssetPath(guid))).ToArray();
                string[] requested = (Environment.GetEnvironmentVariable("AEVARETH_PREVIEW_SKILL_IDS") ?? "")
                    .Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Select(id => id.Trim()).Distinct().ToArray();
                var selected = requested.Length == 0 ? BattleSkills.All : requested.Select(id => BattleSkills.Find(id) ??
                    BattleSkillPipeline.Find(id) ?? throw new ArgumentException("Unknown skill " + id)).ToArray();
                bool enemyCast = Environment.GetEnvironmentVariable("AEVARETH_PREVIEW_ENEMY_CAST") == "1";
                if (enemyCast) (casterArt, targetArt) = (targetArt, casterArt);
                foreach (var group in selected.GroupBy(skill => skill.Element))
                {
                    var element = group.Key;
                    MapDefinition map = maps.FirstOrDefault(candidate => candidate != null && candidate.Element == element &&
                        candidate.BattleArt != null && candidate.EncounterPool != null && candidate.EncounterPool.Length >= 2);
                    if (map == null) throw new InvalidOperationException("Missing painted battle arena and preview opponents for " + element);
                    MonsterDefinition caster = map.EncounterPool[0];
                    MonsterDefinition target = map.EncounterPool[1];
                    screen.PreviewBattle(map, target, caster, false, MonsterGrowth.ExperienceForLevel(40), 40);
                    canvas.GetComponent<BattleEnvironmentMotion>()?.PreviewAt(1.4f);
                    string elementName = Elements.DisplayName(element).ToLowerInvariant();
                    string elementOutput = Path.Combine(output, elementName);
                    Directory.CreateDirectory(elementOutput);
                    var impacts = new List<string>();
                    var phases = new List<string>();
                    IReadOnlyList<BattleSkill> native = group.ToArray();
                    for (int index = 0; index < native.Count; index++)
                    {
                        BattleSkill skill = native[index];
                        var spec = PipelineSkillProduction.FindSpec(skill.Id);
                        BattleSkillPresentation prefab = catalog.Find(skill.Id) ?? (spec == null ? null :
                            AssetDatabase.LoadAssetAtPath<BattleSkillPresentation>(spec.prefab));
                        if (prefab == null || prefab.Artwork == null || prefab.AuthoredSequence == null)
                            throw new InvalidOperationException("Missing authored skill presentation: " + skill.Id);
                        GameObject created = PrefabUtility.InstantiatePrefab(prefab.gameObject, effectRoot) as GameObject;
                        if (created == null) throw new InvalidOperationException("Cannot instantiate authored skill prefab: " + skill.Id);
                        try
                        {
                            BattleSkillPresentation instance = created.GetComponent<BattleSkillPresentation>();
                            RectTransform rect = created.GetComponent<RectTransform>();
                            Stretch(rect);
                            rect.localScale = Vector3.one;
                            rect.localRotation = Quaternion.identity;
                            instance.BeginCast(1, false);
                            instance.BeginCinematicCaster(casterArt, enemyCast);
                            var samples = PhaseNames.Select((name, index) => (Name: name, Time: instance.LocalTime(Phases[index]))).ToList();
                            if (requested.Length > 0) samples.Add(("arrival", instance.ContactTime - .017f));
                            if (requested.Length > 0 && skill.HitCount > 1)
                                for (int hit = 0; hit < skill.HitCount; hit++)
                                    samples.Add(("strike-" + (hit + 1), instance.StrikeTime(hit, skill.HitCount) - .012f));
                            foreach (var sample in samples.OrderBy(sample => sample.Time))
                            {
                                string phaseName = sample.Name;
                                string path = Path.Combine(elementOutput, skill.Id + "-" + phaseName + ".png");
                                if (message != null) message.text = skill.DisplayName + "  ·  " +
                                    skill.Kind + "  ·  " + phaseName.ToUpperInvariant();
                                Vector2 from = Vector2.zero;
                                Vector2 to = Vector2.zero;
                                RenderPreview(canvas, canvas.worldCamera, manifest.Width, manifest.Height, path, () =>
                                {
                                    bool self = skill.Kind == SkillKind.Buff || skill.Kind == SkillKind.Shield;
                                    from = self ? layout.HitPoint(casterArt) : layout.CastPoint(casterArt);
                                    to = self ? from : layout.HitPoint(targetArt);
                                    var stride = skill.Kind == SkillKind.Direct ? layout.DirectStrikeDisplacement(casterArt, targetArt) : Vector2.zero;
                                    instance.AuthoredSequence.ConfigureCasterMotion(stride, from - casterArt.rectTransform.anchoredPosition,
                                        enemyCast, layout.VisualTop(casterArt).y - from.y);
                                    // Sample after PortraitFrame and CanvasScaler changes, so no layout reset erases the effect.
                                    instance.Sample(from, to, sample.Time, false, false, layout.GroundPoint(self ? casterArt : targetArt));
                                });
                                manifest.Frames.Add(new CaptureFrame
                                {
                                    SkillId = skill.Id, Element = Elements.DisplayName(element), Kind = skill.Kind.ToString(),
                                    Phase = phaseName, NormalizedTime = sample.Time, Seconds = sample.Time * instance.Duration,
                                    DurationSeconds = instance.Duration, ReleaseSeconds = instance.Duration * instance.ReleaseTime,
                                    ImpactSeconds = instance.Duration * instance.ContactTime, Prefab = AssetDatabase.GetAssetPath(prefab),
                                    Artwork = AssetDatabase.GetAssetPath(prefab.Artwork), Image = path,
                                    From = from, To = to, ContactParticles = instance.AuthoredSequence.ImpactParticles.Sum(track => track.System.particleCount)
                                });
                                if (phaseName == "impact") impacts.Add(path);
                                if (index == 0 && PhaseNames.Contains(phaseName)) phases.Add(path);
                            }
                        }
                        finally { UnityEngine.Object.DestroyImmediate(created); }
                    }
                    WriteContactSheet(impacts, 3, Path.Combine(output, elementName + "-skill-impacts.png"), manifest.Width, manifest.Height);
                    WriteContactSheet(phases, 2, Path.Combine(output, elementName + "-four-cast-phases.png"), manifest.Width, manifest.Height);
                }
                File.WriteAllText(Path.Combine(output, "actual-prefab-capture-manifest.json"), JsonUtility.ToJson(manifest, true));
                if (requested.Length == 0) WriteProvenance(output, catalog);
                Debug.Log("Rendered " + manifest.Frames.Count + " actual skill prefab frames to " + output);
            }
            finally { RestoreScenes(previous); }
        }

        private static string OutputDirectory()
        {
            string configured = Environment.GetEnvironmentVariable("AEVARETH_PREVIEW_DIR");
            string parent = Path.GetFullPath(string.IsNullOrWhiteSpace(configured) ?
                Path.Combine(Application.dataPath, "../Logs/ElementalSkillPreviews") : configured);
            string output = Path.Combine(parent, Environment.GetEnvironmentVariable("AEVARETH_PREVIEW_ENEMY_CAST") == "1" ?
                "skill-prefabs-enemy" : "skill-prefabs");
            string assets = Path.GetFullPath(Application.dataPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                + Path.DirectorySeparatorChar;
            if ((output.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar).StartsWith(assets, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Skill preview evidence must be outside Assets.");
            Directory.CreateDirectory(output);
            return output;
        }

        private static void WriteContactSheet(IReadOnlyList<string> paths, int columns, string output, int frameWidth, int frameHeight)
        {
            int rows = (paths.Count + columns - 1) / columns;
            int width = frameWidth * columns;
            var sheet = new Texture2D(width, frameHeight * rows, TextureFormat.RGBA32, false);
            try
            {
                var pixels = new Color32[width * frameHeight * rows];
                for (int i = 0; i < paths.Count; i++)
                {
                    var frame = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                    try
                    {
                        if (!frame.LoadImage(File.ReadAllBytes(paths[i]), false) || frame.width != frameWidth || frame.height != frameHeight)
                            throw new InvalidOperationException("Invalid native skill capture: " + paths[i]);
                        Color32[] source = frame.GetPixels32();
                        int x = i % columns * frameWidth;
                        int y = (rows - 1 - i / columns) * frameHeight;
                        for (int row = 0; row < frameHeight; row++)
                            Array.Copy(source, row * frameWidth, pixels, (y + row) * width + x, frameWidth);
                    }
                    finally { UnityEngine.Object.DestroyImmediate(frame); }
                }
                sheet.SetPixels32(pixels);
                sheet.Apply();
                File.WriteAllBytes(output, sheet.EncodeToPNG());
            }
            finally { UnityEngine.Object.DestroyImmediate(sheet); }
        }

        private static void WriteProvenance(string output, BattleSkillPresentationCatalog catalog)
        {
            var cues = new HashSet<string>(StringComparer.Ordinal);
            var audition = new StringBuilder("element,phase,seconds,asset\n");
            foreach (BattleSkill skill in BattleSkills.All)
            {
                BattleSkillPresentation prefab = catalog.Find(skill.Id);
                for (int phase = 0; phase < 5; phase++)
                {
                    AudioClip clip = phase == 4 ? prefab.RecoveryCue : prefab.Cue(phase);
                    if (clip == null) throw new InvalidOperationException("Missing authored audio cue " + phase + " for " + skill.Id);
                    string path = AssetDatabase.GetAssetPath(clip);
                    if (!cues.Add(path)) continue;
                    audition.Append(Elements.DisplayName(skill.Element)).Append(',')
                        .Append(phase == 0 ? "charge" : phase == 1 ? "release" : phase == 2 ? "impact" : phase == 3 ? "block" : "recovery").Append(',')
                        .Append(clip.length.ToString("F4", System.Globalization.CultureInfo.InvariantCulture)).Append(',').Append(path).Append('\n');
                }
            }
            File.WriteAllText(Path.Combine(output, "original-audio-audition.csv"), audition.ToString());
            File.WriteAllText(Path.Combine(output, "capture-provenance.txt"),
                $"Production Battle scene and its serialized skill prefabs. Four camera samples per skill for {catalog.Count} skills.\n" +
                "Charge, release, contact and recovery use the normalized times recorded in the manifest. " +
                "The monsters are posed for a still preview. Live combat movement and audio require PlayMode verification.\n");
        }

        [Serializable]
        private sealed class CaptureManifest
        {
            public string Source = "Production Battle scene and actual serialized skill prefabs";
            public int Width = SkillPresentationPreviewSceneBuilder.Width;
            public int Height = SkillPresentationPreviewSceneBuilder.Height;
            public List<CaptureFrame> Frames = new List<CaptureFrame>();
        }

        [Serializable]
        private sealed class CaptureFrame
        {
            public string SkillId;
            public string Element;
            public string Kind;
            public string Phase;
            public float NormalizedTime;
            public float Seconds;
            public float DurationSeconds;
            public float ReleaseSeconds;
            public float ImpactSeconds;
            public string Prefab;
            public string Artwork;
            public string Image;
            public Vector2 From;
            public Vector2 To;
            public int ContactParticles;
        }
    }
}

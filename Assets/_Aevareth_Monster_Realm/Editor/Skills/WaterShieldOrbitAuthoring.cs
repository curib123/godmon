using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Aevareth.Adventure;
using Aevareth.Core;
using Aevareth.UI;
using UnityEditor;
using UnityEngine;
using static Aevareth.Editor.CinematicAssetAuthoring;

namespace Aevareth.Editor
{
    /// <summary>Authors the elemental Shield faces, indicators and orbit bindings.</summary>
    public static class WaterShieldOrbitAuthoring
    {
        private const string Root = "Assets/_Aevareth_Monster_Realm/";
        private const string StylesParent = Root + "Data/Adventure/Skills";
        private const string StyleFolder = StylesParent + "/ElementalShields";
        private const string WaterArtwork = Root + "Art/VFX/MirrorpoolShield/glowing-swirling-water-shield.png";

        [MenuItem("Tools/Aevareth/Skills/Author Water Shield Orbit")]
        public static void Author() => AuthorElement(MapElement.Water);

        internal static void AuthorElement(MapElement element) => AuthorElements(new[] { element });

        internal static string MasterArtworkPath(MapElement element) => element == MapElement.Water ? WaterArtwork :
            Root + "Art/VFX/ElementalShields/" + element.ToString().ToLowerInvariant() + ".png";

        private static string MasterArtworkPath(BattleSkill skill)
        {
            string individual = Root + "Art/VFX/ElementalShields/" + skill.Id + ".png";
            return File.Exists(individual) ? individual : MasterArtworkPath(skill.Element);
        }

        [MenuItem("Tools/Aevareth/Skills/Author Elemental Shield Orbits")]
        public static void AuthorConfigured() => AuthorElements(ConfiguredElements());

        [MenuItem("Tools/Aevareth/Skills/Purge Superseded Shield Artwork")]
        public static void PurgeSupersededShieldArtwork()
        {
            RequireScopedEditor();
            const string formerRootAegisArt = Root + "Art/VFX/RootAegis";
            var candidates = new HashSet<string>(StringComparer.Ordinal)
            {
                Root + "Art/VFX/MirrorpoolShield/mirrorpool-shield-current.png",
                formerRootAegisArt + "/root-aegis-atlas.png",
                formerRootAegisArt + "/amber-wood.mat"
            };
            candidates.RemoveWhere(path => !File.Exists(path) && !File.Exists(path + ".meta"));
            if (candidates.Any(path => AssetDatabase.LoadMainAssetAtPath(path) == null))
                throw new InvalidOperationException("Unity must resolve all superseded Shield assets before cleanup.");

            // Check incoming serialized references from the whole project before changing any file.
            if (candidates.Count > 0)
            {
                var owners = AssetDatabase.GetAllAssetPaths().Where(path =>
                    (path.StartsWith("Assets/", StringComparison.Ordinal) || path.StartsWith("Packages/", StringComparison.Ordinal)) &&
                    !candidates.Contains(path) && !AssetDatabase.IsValidFolder(path)).ToArray();
                var stillInUse = AssetDatabase.GetDependencies(owners, recursive: false).Where(candidates.Contains).Distinct().ToArray();
                if (stillInUse.Length > 0)
                    throw new InvalidOperationException("Superseded Shield artwork has incoming asset dependencies: " + string.Join(", ", stillInUse));
                var failed = new List<string>();
                if (!AssetDatabase.DeleteAssets(candidates.OrderBy(path => path, StringComparer.Ordinal).ToArray(), failed))
                    throw new InvalidOperationException("Unity could not remove verified Shield artwork: " + string.Join(", ", failed));
                Debug.Log("AEVARETH_SHIELD_LEGACY_PURGED: " + string.Join(", ", candidates.OrderBy(path => path, StringComparer.Ordinal)));
            }
            if (AssetDatabase.IsValidFolder(formerRootAegisArt) && !Directory.EnumerateFileSystemEntries(formerRootAegisArt).Any() &&
                !AssetDatabase.DeleteAsset(formerRootAegisArt))
                throw new InvalidOperationException("Unity could not remove the empty Root Aegis artwork folder.");
            AssetDatabase.SaveAssets();
        }

        private static MapElement[] ConfiguredElements()
        {
            string requested = Environment.GetEnvironmentVariable("AEVARETH_SHIELD_ELEMENTS");
            var published = BattleSkills.All.Where(skill => skill.Kind == SkillKind.Shield).Select(skill => skill.Element).Distinct().ToArray();
            return string.IsNullOrWhiteSpace(requested) ? published : requested.Split(',').Select(name =>
            {
                if (!Enum.TryParse(name.Trim(), true, out MapElement element) || !published.Contains(element))
                    throw new InvalidOperationException("No active Shield for element " + name);
                return element;
            }).Distinct().ToArray();
        }

        private static void RequireScopedEditor()
        {
            if (!Application.isBatchMode || !JourneySavePaths.IsTestSession)
                throw new InvalidOperationException("Author Shields in a closed batch Editor with scoped test storage.");
            PlatformerWorldSceneAuthoring.RequireIdleCleanScenes();
        }

        private static void AuthorElements(MapElement[] elements)
        {
            RequireScopedEditor();
            if (!AssetDatabase.IsValidFolder(StyleFolder)) AssetDatabase.CreateFolder(StylesParent, "ElementalShields");

            foreach (var element in elements)
            {
                var (texture, sprite) = ImportArtwork(MasterArtworkPath(element));
                var preset = AssetDatabase.LoadAssetAtPath<ElementalVfxPreset>(CinematicVfxFoundationAuthoring.Root + "Presets/" + element + ".asset");
                if (preset == null) throw new InvalidOperationException("Missing elemental preset for " + element);
                var style = AuthorStyle(element, texture, sprite);
                foreach (var skill in BattleSkills.All.Where(skill => skill.Kind == SkillKind.Shield && skill.UltimateOf == null && skill.Element == element))
                {
                    string path = MasterArtworkPath(skill);
                    if (path != MasterArtworkPath(element))
                    {
                        var (variantTexture, variantSprite) = ImportArtwork(path);
                        AuthorPrefab(skill, AuthorVariantStyle(skill, style, variantTexture, variantSprite), variantSprite, preset);
                        continue;
                    }
                    AuthorPrefab(skill, style, sprite, preset);
                }
            }
            AssetDatabase.SaveAssets();
        }

        [MenuItem("Tools/Aevareth/Skills/Bind Shield Face Artwork")]
        public static void BindShieldFaces()
        {
            RequireScopedEditor();
            foreach (var skill in BattleSkills.All.Where(skill => skill.Kind == SkillKind.Shield))
            {
                string prefabPath = SkillPresentationPolishAuthoring.PrefabPath(skill.Id);
                var asset = AssetDatabase.LoadAssetAtPath<BattleSkillPresentation>(prefabPath);
                var orbit = asset?.GetComponentInChildren<SkillStatusPresentation>(true)?.Aura;
                if (orbit == null || !orbit.HasShieldOrbit || orbit.FrontRibbon.Style != orbit.RearRibbon.Style)
                    throw new InvalidOperationException("Missing authored Shield orbit for " + skill.Id);
                var style = orbit.FrontRibbon.Style;
                string previous = AssetDatabase.GetAssetPath(style.Master);
                string artwork = skill.UltimateOf != null ? previous : MasterArtworkPath(skill);
                var (texture, sprite) = ImportArtwork(artwork);
                if (previous == artwork)
                {
                    style.IndicatorSprite = sprite;
                    EditorUtility.SetDirty(style);
                }
                else
                {
                    var variant = AuthorVariantStyle(skill, style, texture, sprite);
                    var root = PrefabUtility.LoadPrefabContents(prefabPath);
                    try
                    {
                        var savedOrbit = root.GetComponentInChildren<SkillStatusPresentation>(true).Aura;
                        savedOrbit.FrontRibbon.Style = savedOrbit.RearRibbon.Style = variant;
                        foreach (var track in root.GetComponent<SkillAuthoredSequence>().Sprites)
                        {
                            for (int frame = 0; frame < track.Frames.Length; frame++)
                                if (AssetDatabase.GetAssetPath(track.Frames[frame]) == previous) track.Frames[frame] = sprite;
                            if (AssetDatabase.GetAssetPath(track.Image.sprite) == previous) track.Image.sprite = sprite;
                        }
                        if (PrefabUtility.SaveAsPrefabAsset(root, prefabPath) == null)
                            throw new InvalidOperationException("Could not save Shield art for " + skill.Id);
                    }
                    finally { PrefabUtility.UnloadPrefabContents(root); }
                }
                Debug.Log("AEVARETH_SHIELD_FACE: " + skill.Id + " " + artwork);
            }
            AssetDatabase.SaveAssets();
        }

        private static ElementalShieldStyle AuthorVariantStyle(BattleSkill skill, ElementalShieldStyle original, Texture2D texture, Sprite sprite)
        {
            string path = StyleFolder + "/" + skill.Id + ".asset";
            var variant = AssetDatabase.LoadAssetAtPath<ElementalShieldStyle>(path);
            if (variant == null)
            {
                variant = UnityEngine.Object.Instantiate(original);
                AssetDatabase.CreateAsset(variant, path);
            }
            variant.Master = texture;
            variant.IndicatorSprite = sprite;
            EditorUtility.SetDirty(variant);
            return variant;
        }

        internal static void BindIndividualOrbit(GameObject root, BattleSkill skill, string masterPath)
        {
            var (texture, sprite) = ImportArtwork(masterPath);
            string stylePath = StyleFolder + "/" + skill.Id + ".asset";
            var style = AssetDatabase.LoadAssetAtPath<ElementalShieldStyle>(stylePath);
            if (style == null)
            {
                style = ScriptableObject.CreateInstance<ElementalShieldStyle>();
                style.Element = skill.Element;
                style.Master = texture;
                style.Period = 4.35f;
                style.GatherSeconds = .43f;
                style.ExpireSeconds = .45f;
                style.Recoil = .68f;
                style.OrbitFaces = 4;
                if (skill.Element == MapElement.Fire)
                    (style.Period, style.GatherSeconds, style.ExpireSeconds, style.Recoil) = (4.75f, .49f, .42f, .74f);
                else if (skill.Element == MapElement.Ice)
                    (style.Period, style.GatherSeconds, style.ExpireSeconds, style.Recoil, style.SpinDirection) = (5.10f, .45f, .54f, .44f, -1);
                else if (skill.Element == MapElement.Metal)
                    (style.Period, style.GatherSeconds, style.ExpireSeconds, style.Recoil) = (4.80f, .42f, .47f, .72f);
                AssetDatabase.CreateAsset(style, stylePath);
            }
            style.Master = texture;
            style.IndicatorSprite = sprite;
            EditorUtility.SetDirty(style);
            var status = root.GetComponentInChildren<SkillStatusPresentation>(true);
            var previous = status.Artwork;
            var orbit = CreateOrbit(status.transform);
            orbit.Voice = previous.Voice;
            orbit.HitCue = previous.HitCue;
            orbit.ExitCue = previous.ExitCue;
            orbit.ShieldCueVolume = previous.Volume;
            orbit.Preset = AssetDatabase.LoadAssetAtPath<ElementalVfxPreset>(
                CinematicVfxFoundationAuthoring.Root + "Presets/" + skill.Element + ".asset");
            BindOrbitLayers(status, orbit, style);
            foreach (var loop in previous.Loops)
                UnityEngine.Object.DestroyImmediate(loop.Image.gameObject);
            UnityEngine.Object.DestroyImmediate(previous.Reaction.gameObject);
            UnityEngine.Object.DestroyImmediate(previous);
        }

        private static void BindOrbitLayers(SkillStatusPresentation status, SkillAuraPresentation orbit, ElementalShieldStyle style)
        {
            orbit.gameObject.name = style.Element + " Shield Orbit";
            orbit.RearRibbon = AuthorLayer(orbit.transform, orbit.RearRibbon, style, true, 9);
            orbit.FrontRibbon = AuthorLayer(orbit.transform, orbit.FrontRibbon, style, false, 12);
            orbit.FollowMonsterHead = false;
            orbit.ShieldCenterHeight = .53f;
            orbit.ShieldRadiusHeight = .38f;
            orbit.ShieldEdgePadding = 74f;
            status.ConfigureArtwork(null);
            if (status.Energy != null) status.Energy.gameObject.SetActive(false);
            status.ConfigureEnergy(null);
            status.ConfigureAura(orbit);
            orbit.Stop();
        }

        private static void AuthorPrefab(BattleSkill skill, ElementalShieldStyle style, Sprite sprite, ElementalVfxPreset preset)
        {
            string path = SkillPresentationPolishAuthoring.PrefabPath(skill.Id);
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var owner = root.GetComponent<BattleSkillPresentation>();
                var status = root.GetComponentInChildren<SkillStatusPresentation>(true);
                if (owner == null || owner.SkillId != skill.Id || owner.AuthoredSequence == null || status == null || !status.IsShield)
                    throw new InvalidOperationException("The authored Shield cast is required for " + skill.Id);
                var oldArtwork = status.GetComponent<SkillPersistentArtwork>();
                var orbit = status.Aura ?? CreateOrbit(status.transform);
                if (orbit.Voice == null || orbit.HitCue == null || orbit.ExitCue == null)
                {
                    if (oldArtwork == null || oldArtwork.Voice == null || oldArtwork.HitCue == null || oldArtwork.ExitCue == null)
                        throw new InvalidOperationException("The original Shield cues are required for " + skill.Id);
                    orbit.Voice = oldArtwork.Voice;
                    orbit.HitCue = oldArtwork.HitCue;
                    orbit.ExitCue = oldArtwork.ExitCue;
                    orbit.ShieldCueVolume = oldArtwork.Volume;
                }
                orbit.Preset = preset;
                if (oldArtwork != null)
                {
                    oldArtwork.Stop();
                    oldArtwork.enabled = false;
                }
                BindOrbitLayers(status, orbit, style);

                var score = owner.AuthoredSequence;
                score.AnchorCasterSpritesAboveMonster = false;
                for (int i = 0; i < score.Sprites.Length; i++)
                {
                    var track = score.Sprites[i];
                    if (track?.Image == null) continue;
                    AuthorCastTrack(track, sprite, i == 0);
                }
                BindGlowDefaults(score);
                foreach (var spray in score.ImpactParticles)
                {
                    spray.AboveCaster = false;
                    spray.Offset = new Vector2(spray.Offset.x, -35f);
                }
                if (PrefabUtility.SaveAsPrefabAsset(root, path) == null)
                    throw new InvalidOperationException("The Shield prefab could not be saved for " + skill.Id);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        private static void BindGlowDefaults(SkillAuthoredSequence score)
        {
            foreach (var glow in score.Glows)
            {
                if (glow.Image == null || glow.Source < 0 || glow.Source >= score.Sprites.Length) continue;
                glow.Image.sprite = score.Sprites[glow.Source].Image?.sprite;
            }
        }

        private static (Texture2D, Sprite) ImportArtwork(string path)
        {
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null) throw new InvalidOperationException("The master Shield artwork is required at " + path);
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.alphaSource = TextureImporterAlphaSource.FromInput;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = true;
            importer.npotScale = TextureImporterNPOTScale.ToNearest;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Trilinear;
            importer.maxTextureSize = 1024;
            importer.SetPlatformTextureSettings(new TextureImporterPlatformSettings { name = "Android", overridden = true,
                maxTextureSize = 512, format = TextureImporterFormat.ASTC_6x6, compressionQuality = 70 });
            if (AssetDatabase.WriteImportSettingsIfDirty(path)) AssetDatabase.ImportAsset(path);
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            if (texture == null || sprite == null) throw new InvalidOperationException("Could not import master Shield artwork at " + path);
            return (texture, sprite);
        }

        private static ElementalShieldStyle AuthorStyle(MapElement element, Texture2D texture, Sprite sprite)
        {
            string path = StyleFolder + "/" + element + ".asset";
            var style = AssetDatabase.LoadAssetAtPath<ElementalShieldStyle>(path);
            if (style == null)
            {
                style = ScriptableObject.CreateInstance<ElementalShieldStyle>();
                style.Element = element;
                (style.Period, style.SpinDirection, style.GatherSeconds, style.ExpireSeconds, style.Recoil) = element switch
                {
                    MapElement.Grass => (3.3f, 1, .40f, .43f, .46f),
                    MapElement.Water => (3.6f, 1, .36f, .39f, .58f),
                    MapElement.Fire => (2.7f, 1, .33f, .42f, .64f),
                    MapElement.Air => (2.5f, -1, .31f, .39f, .47f),
                    MapElement.Electric => (2.7f, 1, .30f, .33f, .66f),
                    MapElement.Ice => (4.15f, -1, .38f, .40f, .62f),
                    MapElement.Light => (3.65f, 1, .37f, .43f, .46f),
                    MapElement.Dark => (3.15f, -1, .35f, .38f, .50f),
                    MapElement.Poison => (3.35f, 1, .38f, .41f, .50f),
                    MapElement.Psychic => (3.35f, -1, .34f, .40f, .54f),
                    MapElement.Land => (4.70f, 1, .43f, .45f, .64f),
                    MapElement.Dragonic => (3.50f, 1, .38f, .43f, .65f),
                    MapElement.Mythic => (4.00f, -1, .40f, .44f, .44f),
                    MapElement.Metal => (4.20f, -1, .39f, .40f, .64f),
                    MapElement.Crystal => (3.80f, 1, .38f, .43f, .57f),
                    MapElement.Wood => (4.40f, -1, .42f, .45f, .48f),
                    MapElement.Glass => (3.65f, 1, .34f, .36f, .61f),
                    MapElement.Tech => (3.20f, 1, .32f, .35f, .48f),
                    _ => throw new InvalidOperationException("Missing Shield orbit tuning for " + element)
                };
                AssetDatabase.CreateAsset(style, path);
            }
            style.Master = texture;
            style.IndicatorSprite = sprite;
            EditorUtility.SetDirty(style);
            return style;
        }

        private static void AuthorCastTrack(SkillAuthoredSequence.SpriteTrack track, Sprite sprite, bool gather)
        {
            track.Frames = new[] { sprite };
            track.Image.sprite = sprite;
            track.Anchor = SkillAuthoredSequence.Anchor.Caster;
            track.Image.rectTransform.sizeDelta = track.Size = Vector2.one * (gather ? 170f : 230f);
            track.Offset = new Vector2(0f, gather ? -70f : -38f);
            track.Travel = new Vector2(0f, gather ? 29f : 13f);
            track.TravelProgress = Curve(0f, 0f, 1f, 1f);
            track.Scale = Curve(0f, .7f, 1f, 1.06f);
            track.Opacity = Curve(0f, 0f, .4f, gather ? .32f : .44f, .75f, .24f, 1f, 0f);
        }

        private static SkillAuraPresentation CreateOrbit(Transform parent)
        {
            var root = new GameObject("Shield Orbit", typeof(RectTransform), typeof(SkillAuraPresentation));
            root.layer = parent.gameObject.layer;
            root.transform.SetParent(parent, false);
            return root.GetComponent<SkillAuraPresentation>();
        }

        private static SkillShieldRibbon AuthorLayer(Transform parent, SkillShieldRibbon ribbon, ElementalShieldStyle style, bool rear, int order)
        {
            string name = (rear ? "Rear " : "Front ") + style.Element + " Shields";
            if (ribbon == null)
            {
                var child = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasRenderer), typeof(SkillShieldRibbon));
                child.transform.SetParent(parent, false);
                ribbon = child.GetComponent<SkillShieldRibbon>();
            }
            if (ribbon.GetComponent<CanvasRenderer>() == null) ribbon.gameObject.AddComponent<CanvasRenderer>();
            ribbon.Rear = rear;
            ribbon.Style = style;
            ribbon.raycastTarget = ribbon.maskable = false;
            // Sorted canvases must be on the UI layer rendered by the battle camera.
            ribbon.gameObject.layer = LayerMask.NameToLayer("UI");
            ribbon.gameObject.name = name;
            var canvas = new SerializedObject(ribbon.GetComponent<Canvas>());
            // The native setter needs an active canvas hierarchy.
            canvas.FindProperty("m_OverrideSorting").boolValue = true;
            canvas.FindProperty("m_SortingOrder").intValue = order;
            canvas.ApplyModifiedPropertiesWithoutUndo();
            return ribbon;
        }
    }
}

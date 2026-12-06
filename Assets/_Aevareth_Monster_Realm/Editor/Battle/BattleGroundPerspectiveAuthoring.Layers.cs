using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Aevareth.Adventure;
using Aevareth.Core;
using Aevareth.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Aevareth.Editor
{
    public static partial class BattleGroundPerspectiveAuthoring
    {
        private const string BattleArtDirectory = "Assets/_Aevareth_Monster_Realm/Art/Battle/V3/";
        private static readonly string[] DistinctBattleWorlds =
            { "verdant-reach", "eclipse-eternum", "psionic-crystal-nexus", "aevareth-origin-realm" };

        [MenuItem("Tools/Aevareth/Battle/Author Battle World Layers")]
        public static void AuthorDepthPlanes()
        {
            if (!JourneySavePaths.IsTestSession)
                throw new InvalidOperationException("Author Battle World layers in a scoped batch Editor.");
            PlatformerWorldSceneAuthoring.RequireIdleCleanScenes();
            MapDefinition[] maps = RealmAdventureCatalog.Load().Worlds.Where(map => map != null).ToArray();
            foreach (string id in DistinctBattleWorlds) BindDistinctPainting(maps.Single(map => map.Id == id));
            if (maps.GroupBy(map => map.BattleArt).Any(group => group.Key == null || group.Count() > 1))
                throw new InvalidOperationException("Every battle world requires its own authored arena painting.");
            Sprite defaultPainting = maps.Single(map => map.Id == "verdant-reach").BattleArt;

            string original = File.ReadAllText(ScenePath);
            Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
            try
            {
                var motion = scene.GetRootGameObjects().SelectMany(root =>
                    root.GetComponentsInChildren<BattleEnvironmentMotion>(true)).Single();
                var data = new SerializedObject(motion);
                var ground = (BattleBackdropMesh)data.FindProperty("_backdrop").objectReferenceValue;
                if (ground == null || ground.transform.parent == null)
                    throw new InvalidOperationException("The saved Battle Environment painting is missing.");

                var updated = new HashSet<string>
                {
                    LocalId(motion), LocalId(ground.transform.parent), LocalId(ground)
                };
                var added = new List<UnityEngine.Object>();
                var groundData = new SerializedObject(ground);
                groundData.FindProperty("_plane").enumValueIndex = (int)BattleBackdropMesh.Plane.Battlefield;
                groundData.ApplyModifiedPropertiesWithoutUndo();
                PlacePainting(ground);
                BindLayer("_midground", "Battle Midground Painting", BattleBackdropMesh.Plane.Midground, new Vector2(.010f, .003f), 1);
                BindLayer("_background", "Battle Distant Painting", BattleBackdropMesh.Plane.Background, new Vector2(.0045f, .0017f), 2);
                BindLayer("_foreground", "Battle Foreground Painting", BattleBackdropMesh.Plane.Foreground, new Vector2(-.019f, .005f), 3);
                PopulateLooks(data.FindProperty("_worldLooks"), maps);
                data.FindProperty("_paintingZoom").floatValue = 1f;
                data.FindProperty("_viewportHorizon").floatValue = .66f;
                data.ApplyModifiedPropertiesWithoutUndo();
                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene))
                    throw new InvalidOperationException("Could not save the authored Battle World layers.");
                MergeLayerBlocks(original, updated, added.Select(LocalId).ToHashSet());
                AssetDatabase.SaveAssets();
                Debug.Log($"BATTLE_WORLD_LAYERS: {maps.Length} arena paintings and landscape profiles.");

                void BindLayer(string field, string name, BattleBackdropMesh.Plane plane, Vector2 travel, int index)
                {
                    var property = data.FindProperty(field);
                    if (property.objectReferenceValue is BattleBackdropMesh existing)
                    {
                        PlacePainting(existing);
                        return;
                    }
                    var parent = ground.transform.parent;
                    if (parent.Find(name) != null)
                        throw new InvalidOperationException($"Bind or remove the duplicate {name} before authoring.");
                    var layer = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(BattleBackdropMesh))
                    {
                        layer = ground.gameObject.layer
                    };
                    var rect = (RectTransform)layer.transform;
                    rect.SetParent(parent, false);
                    rect.SetSiblingIndex(ground.transform.GetSiblingIndex() + index);
                    var mesh = layer.GetComponent<BattleBackdropMesh>();
                    var author = new SerializedObject(mesh);
                    author.FindProperty("_plane").enumValueIndex = (int)plane;
                    author.FindProperty("_travel").vector2Value = travel;
                    author.ApplyModifiedPropertiesWithoutUndo();
                    property.objectReferenceValue = mesh;
                    added.AddRange(layer.GetComponents<Component>());
                    added.Add(layer);
                    PlacePainting(mesh, true);
                }

                void PlacePainting(BattleBackdropMesh mesh, bool isNew = false)
                {
                    var rect = (RectTransform)mesh.transform;
                    rect.anchorMin = new Vector2(0f, .25f);
                    rect.anchorMax = Vector2.one;
                    rect.offsetMin = rect.offsetMax = Vector2.zero;
                    var image = mesh.GetComponent<Image>();
                    image.sprite = defaultPainting;
                    image.raycastTarget = false;
                    if (isNew) return;
                    updated.Add(LocalId(rect));
                    updated.Add(LocalId(image));
                }
            }
            finally { EditorSceneManager.CloseScene(scene, true); }
        }

        private static void PopulateLooks(SerializedProperty looks, IEnumerable<MapDefinition> maps)
        {
            var existing = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < looks.arraySize; i++)
                if (!existing.TryAdd(looks.GetArrayElementAtIndex(i).FindPropertyRelative("MapId").stringValue, i))
                    throw new InvalidOperationException("Battle World look IDs must be unique.");
            foreach (MapDefinition map in maps)
            {
                bool found = existing.TryGetValue(map.Id, out int index);
                var look = looks.GetArrayElementAtIndex(found ? index : looks.arraySize++);
                look.FindPropertyRelative("MapId").stringValue = map.Id;
                // The 3:4 reference paintings share low foreground and raised right landing surfaces.
                // Favor the foreground when short viewports must crop their top and bottom.
                look.FindPropertyRelative("Horizon").floatValue = .56f;
                if (found) continue;
                Color ambient = map.Id switch
                {
                    "aevareth-origin-realm" => new Color(.97f, .88f, .72f),
                    "eclipse-eternum" => new Color(.87f, .76f, .91f),
                    "psionic-crystal-nexus" => new Color(.82f, .79f, .99f),
                    "emberfrost-rift" => new Color(.94f, .89f, .9f),
                    "stormroot-wilds" => new Color(.89f, .8f, .67f),
                    "prismtide-lagoon" => new Color(.74f, .93f, .99f),
                    "twinfold-confluence" => new Color(.96f, .87f, .81f),
                    _ => Color.Lerp(Color.white, MapElementGraphic.ElementColor(map.Element), .42f)
                };
                look.FindPropertyRelative("Air").colorValue = ambient;
            }
        }

        private static void BindDistinctPainting(MapDefinition map)
        {
            string suffix = map.Id is "verdant-reach" or "eclipse-eternum" or "aevareth-origin-realm" ? "-arena.png" : "-battle.png";
            string path = BattleArtDirectory + map.Id + suffix;
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null) throw new FileNotFoundException("Missing reviewed Battle World painting.", path);
            if (importer.textureType != TextureImporterType.Sprite || importer.spriteImportMode != SpriteImportMode.Single)
            {
                var settings = new TextureImporterSettings();
                importer.ReadTextureSettings(settings);
                settings.textureType = TextureImporterType.Sprite;
                settings.spriteMode = (int)SpriteImportMode.Single;
                settings.spriteMeshType = SpriteMeshType.FullRect;
                settings.spriteGenerateFallbackPhysicsShape = false;
                importer.SetTextureSettings(settings);
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.npotScale = TextureImporterNPOTScale.None;
                importer.isReadable = false;
                importer.mipmapEnabled = false;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.maxTextureSize = 2048;
                importer.textureCompression = TextureImporterCompression.Compressed;
                importer.SaveAndReimport();
            }
            Sprite painting = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            if (painting == null) throw new InvalidOperationException("Battle painting has no Sprite at " + path);
            if (map.BattleArt == painting) return;
            string mapPath = AssetDatabase.GetAssetPath(map);
            string original = File.ReadAllText(mapPath);
            const string reference = @"(?m)^  BattleArt: [^\r\n]*";
            if (Regex.Matches(original, reference).Count != 1)
                throw new InvalidOperationException("Expected one authored BattleArt field in " + mapPath);
            map.BattleArt = painting;
            EditorUtility.SetDirty(map);
            AssetDatabase.SaveAssetIfDirty(map);
            string authored = Regex.Matches(File.ReadAllText(mapPath), reference).Cast<Match>().Single().Value;
            File.WriteAllText(mapPath, Regex.Replace(original, reference, _ => authored), new UTF8Encoding(false));
            AssetDatabase.ImportAsset(mapPath, ImportAssetOptions.ForceSynchronousImport);
        }

        private static string LocalId(UnityEngine.Object item) =>
            GlobalObjectId.GetGlobalObjectIdSlow(item).targetObjectId.ToString();

        internal static void MergeLayerBlocks(string original, HashSet<string> updated, HashSet<string> newIds)
        {
            // Keep unrelated hierarchy, combat bindings and artist-authored scene blocks byte-stable.
            const string block = @"(?ms)^--- !u!\d+ &(-?\d+)[^\r\n]*\r?\n.*?(?=^--- !u!|\z)";
            string saved = File.ReadAllText(ScenePath);
            var blocks = Regex.Matches(saved, block).Cast<Match>().ToArray();
            const string trailingSpace = @"(?m)[ \t]+(?=\r?$)";
            var authored = blocks.Where(match => updated.Contains(match.Groups[1].Value))
                .ToDictionary(match => match.Groups[1].Value, match => Regex.Replace(match.Value, trailingSpace, ""));
            var added = blocks.Where(match => newIds.Contains(match.Groups[1].Value)).Select(match => match.Value).ToArray();
            if (authored.Count != updated.Count || added.Length != newIds.Count)
                throw new InvalidOperationException("Could not locate all Unity-authored Battle World scene blocks.");
            string merged = Regex.Replace(original, block, match =>
                authored.TryGetValue(match.Groups[1].Value, out string replacement) ? replacement : match.Value);
            string newBlocks = Regex.Replace(string.Concat(added), trailingSpace, "");
            File.WriteAllText(ScenePath, merged + newBlocks, new UTF8Encoding(false));
            AssetDatabase.ImportAsset(ScenePath, ImportAssetOptions.ForceSynchronousImport);
        }
    }
}

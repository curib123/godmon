using System;
using System.Collections.Generic;
using System.Linq;
using Aevareth.Adventure;
using Aevareth.Core;
using Aevareth.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Aevareth.Editor
{
    /// <summary>
    /// Projects the adventure catalog's order onto saved Atlas, course and map bindings.
    /// </summary>
    public static partial class AtlasStorySequenceAuthoring
    {
        private const string Root = "Assets/_Aevareth_Monster_Realm/";
        private const string AtlasScene = Root + "Scenes/World Map/World Map.unity";
        private const string HomeScene = Root + "Scenes/Home/Home.unity";
        public const string BadgeName = "Chapter Badge";
        private const int Columns = 5;
        private static readonly Vector2 TrailOffset = new Vector2(96f, -88f);
        private static readonly Color TrailColor = new Color(1f, .82f, .43f);

        public static string[] StoryOrder => RealmAdventureCatalog.Load().Worlds.Select(map => map.Id).ToArray();

        /// <summary>The shipped placement preset takes precedence over the original marker grid.</summary>
        public static Vector2 Position(int index)
        {
            var layout = AtlasPresentationAuthoring.Load();
            if (layout != null)
            {
                var id = StoryOrder[index];
                return layout.Islands.Single(island => island.WorldId == id).Center;
            }
            int row = index / Columns, column = index % Columns;
            if (row % 2 == 1) column = Columns - 1 - column;
            return new Vector2(420f + column * 700f, 500f + row * 700f);
        }

        private static MapDefinition Map(string id) => AssetDatabase.LoadAssetAtPath<MapDefinition>(Root + "Data/Adventure/Maps/" + id + ".asset");

        [MenuItem("Tools/Aevareth/Atlas/Apply Story Sequence")]
        public static void Apply()
        {
            if (!Application.isBatchMode || !JourneySavePaths.IsTestSession)
                throw new InvalidOperationException("Use a closed batch Editor with an explicit AEVARETH_TEST_SESSION.");
            PlatformerWorldSceneAuthoring.RequireIdleCleanScenes();
            var catalog = RealmAdventureCatalog.Load();
            if (catalog == null) throw new InvalidOperationException("Missing adventure catalog.");
            var maps = catalog.Worlds;
            ValidateCatalog(maps);
            string[] order = maps.Select(map => map.Id).ToArray();
            int changed = 0;
            for (int i = 0; i < maps.Length; i++) changed += ChainMap(maps, i);
            AssetDatabase.SaveAssets();
            changed += EditScene(AtlasScene, scene =>
            {
                var view = Components(scene).OfType<WorldSelectionView>().Single();
                int edits = AppendFoundationMarkers(view, maps);
                edits += OrderMapLists(scene, maps);
                edits += SequenceAtlas(view, order);
                if (AtlasPresentationAuthoring.Load() == null) edits += AtlasMarkerAuthoring.StyleFoundationGuide(view);
                return edits;
            });
            changed += EditScene(HomeScene, scene => OrderMapLists(scene, maps));
            changed += SyncCourseLabels();
            AssetDatabase.SaveAssets();
            Validate();
            Debug.Log("ATLAS_STORY_SEQUENCE: " + order.Length + " worlds; " + (changed == 0 ? "no writes" : changed + " saved changes") + ".");
        }

        // Later chapters unlock after their predecessor; passages lead back to it and on to the next chapter.
        private static int ChainMap(MapDefinition[] maps, int index)
        {
            var map = maps[index];
            var previous = index > 0 ? maps[index - 1] : null;
            var next = index + 1 < maps.Length ? maps[index + 1] : null;
            string requiredWorld = previous != null ? previous.Id : string.Empty;
            string requiredNode = previous != null ? previous.CampaignCompletionNodeId : string.Empty;
            int changed = 0;
            if (map.RequiredWorldId != requiredWorld || map.RequiredWorldNodeId != requiredNode)
            {
                map.RequiredWorldId = requiredWorld;
                map.RequiredWorldNodeId = requiredNode;
                changed++;
            }
            var forward = map.Nodes.SingleOrDefault(node => node.Trigger == NodeTrigger.Portal &&
                (node.Id == map.CampaignCompletionNodeId || map.CampaignCompletionNodeId == "campaign-completion" && node.Id == "world-passage"));
            var back = map.Nodes.SingleOrDefault(node => node.Trigger == NodeTrigger.Portal && node != forward);
            if (back != null && previous != null)
            {
                string landing = previous.Nodes.Any(node => node.Id == "passage-next-landing") ? "passage-next-landing" :
                    back.Id == "passage-back" && previous.CampaignCompletionNodeId != "campaign-completion" ? previous.CampaignCompletionNodeId : "arrival";
                changed += Link(back, previous, landing);
            }
            if (forward != null && next != null) changed += Link(forward, next, "arrival");
            if (changed > 0) EditorUtility.SetDirty(map);
            return changed;
        }

        private static int Link(MapNodeDefinition node, MapDefinition target, string targetNode)
        {
            if (node.Trigger != NodeTrigger.Portal || !target.Nodes.Any(location => location.Id == targetNode))
                throw new InvalidOperationException("Expected a passage to an existing landing: " + node.Id + " -> " + target.Id + "/" + targetNode);
            if (node.TargetWorldId == target.Id && node.TargetNodeId == targetNode && node.Title == target.DisplayName) return 0;
            node.TargetWorldId = target.Id; node.TargetNodeId = targetNode; node.Title = target.DisplayName;
            return 1;
        }

        // Runtime refreshes passage labels from the map; keep the saved defaults truthful for the Inspector.
        private static int SyncCourseLabels()
        {
            var scene = EditorSceneManager.OpenPreviewScene(AtlasScene);
            var courses = new List<(MapDefinition map, string prefabPath)>();
            try
            {
                var owner = Components(scene).OfType<WorldMapScreen>().Single();
                var registry = new SerializedObject(owner).FindProperty("_courseScenes");
                for (int i = 0; i < registry.arraySize; i++)
                {
                    var entry = registry.GetArrayElementAtIndex(i);
                    var map = (MapDefinition)entry.FindPropertyRelative("Map").objectReferenceValue;
                    string path = PlatformerWorldSceneAuthoring.CourseTemplatePath(entry);
                    if (map == null || string.IsNullOrEmpty(path)) throw new InvalidOperationException("Incomplete saved course binding.");
                    courses.Add((map, path));
                }
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
            return courses.Sum(entry => SyncPassageLabels(entry.map, entry.prefabPath));
        }

        private static int SyncPassageLabels(MapDefinition map, string path)
        {
            int changed = 0;
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                foreach (var point in root.GetComponentsInChildren<PlatformerStoryPoint>(true))
                {
                    var fields = new SerializedObject(point);
                    if (!fields.FindProperty("_passage").boolValue) continue;
                    var node = map.Nodes.SingleOrDefault(item => item.Trigger == NodeTrigger.Portal && point.Matches(map.Id, item.Id));
                    if (node == null) throw new InvalidOperationException("Unknown course passage: " + map.Id + "/" + point.name);
                    foreach (string name in new[] { "_passageLabel", "_passageLabelShadow" })
                        if (fields.FindProperty(name).objectReferenceValue is TextMesh label && label.text != node.Title)
                        { label.text = node.Title; changed++; }
                }
                if (changed > 0 && PrefabUtility.SaveAsPrefabAsset(root, path) == null)
                    throw new InvalidOperationException("Could not save passage labels in " + path);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
            return changed;
        }

        private static int EditScene(string path, Func<UnityEngine.SceneManagement.Scene, int> edit)
        {
            var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            try
            {
                int changed = edit(scene);
                if (changed > 0)
                {
                    EditorSceneManager.MarkSceneDirty(scene);
                    if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Could not save " + path);
                }
                return changed;
            }
            finally { EditorSceneManager.CloseScene(scene, true); }
        }

        private static IEnumerable<MonoBehaviour> Components(UnityEngine.SceneManagement.Scene scene) =>
            scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<MonoBehaviour>(true)).Where(component => component != null);

        // Every saved list of worlds follows the story order, so "next world" logic and the Atlas agree.
        private static int OrderMapLists(UnityEngine.SceneManagement.Scene scene, MapDefinition[] maps)
        {
            int changed = 0;
            var order = maps.Select(map => map.Id).ToArray();
            foreach (var component in Components(scene))
            {
                var data = new SerializedObject(component);
                var mapList = data.FindProperty("_maps");
                if (mapList != null && mapList.isArray && mapList.arraySize > 0 && mapList.GetArrayElementAtIndex(0).propertyType == SerializedPropertyType.ObjectReference)
                    changed += BindMapList(mapList, maps, order);
                var courseList = data.FindProperty("_courseScenes");
                if (courseList != null && courseList.isArray)
                {
                    string Id(SerializedProperty item) => (item.FindPropertyRelative("Map").objectReferenceValue as MapDefinition)?.Id;
                    var registered = SavedIds(courseList, Id);
                    changed += Reorder(courseList, order.Where(registered.Contains).ToArray(), Id);
                }
                var nodes = component is WorldSelectionView ? data.FindProperty("_nodes") : null;
                if (nodes != null)
                    changed += Reorder(nodes, order, item => (item.objectReferenceValue as WorldSelectionNodeView)?.Map?.Id);
                data.ApplyModifiedPropertiesWithoutUndo();
            }
            return changed;
        }

        private static int Reorder(SerializedProperty array, string[] order, Func<SerializedProperty, string> id)
        {
            var current = SavedIds(array, id).ToList();
            if (!current.OrderBy(item => item, StringComparer.Ordinal).SequenceEqual(order.OrderBy(item => item, StringComparer.Ordinal)))
                throw new InvalidOperationException("Preserve an unexpected world list: " + array.serializedObject.targetObject.name + "/" + array.propertyPath);
            int moves = 0;
            for (int target = 0; target < order.Length; target++)
            {
                int from = current.IndexOf(order[target]);
                if (from == target) continue;
                array.MoveArrayElement(from, target);
                current.RemoveAt(from); current.Insert(target, order[target]);
                moves++;
            }
            return moves;
        }

        private static string[] SavedIds(SerializedProperty array, Func<SerializedProperty, string> id) =>
            Enumerable.Range(0, array.arraySize).Select(i => id(array.GetArrayElementAtIndex(i))).ToArray();

        private static int SequenceAtlas(WorldSelectionView view, string[] order)
        {
            var layout = AtlasPresentationAuthoring.Load();
            if (layout != null)
            {
                AtlasPresentationAuthoring.ApplyTo(view, layout, order);
                return 1;
            }
            var content = view.Scroll.content;
            var nodes = order.Select(id => content.GetComponentsInChildren<WorldSelectionNodeView>(true).Single(node => node.Map.Id == id)).ToArray();
            var continents = content.GetComponentsInChildren<AtlasContinent>(true);
            int changed = 0;
            for (int i = 0; i < nodes.Length; i++)
            {
                var rect = (RectTransform)nodes[i].transform;
                Vector2 target = Position(i);
                if (rect.anchoredPosition != target)
                {
                    // Each continent keeps its authored offset from its marker.
                    var continent = (RectTransform)continents.Single(item => item.Map.Id == order[i]).transform;
                    continent.anchoredPosition += target - rect.anchoredPosition;
                    rect.anchoredPosition = target;
                    changed++;
                }
                changed += AuthorBadge(nodes[i], i + 1);
            }
            for (int k = 1; k < nodes.Length; k++)
            {
                var trail = content.GetComponentsInChildren<MapRouteGraphic>(true).Single(item => item.name == "Golden World Trail " + k);
                var data = new SerializedObject(trail);
                Vector2 from = nodes[k - 1].Position + TrailOffset, to = nodes[k].Position + TrailOffset;
                if (data.FindProperty("_from").vector2Value == from && data.FindProperty("_to").vector2Value == to) continue;
                trail.Configure(from, to, TrailColor);
                EditorUtility.SetDirty(trail);
                changed++;
            }
            return changed;
        }

        // A numbered plate cloned from the element plate, so it shares its art, font and colors.
        private static int AuthorBadge(WorldSelectionNodeView node, int chapter)
        {
            var plate = node.transform.Find("World Island Visual/World Element Plate") as RectTransform;
            var name = plate != null ? plate.Find("World Element Name")?.GetComponent<Text>() : null;
            if (plate == null || name == null) throw new InvalidOperationException("Preserve the authored element plate on " + node.name);
            var badge = plate.parent.Find(BadgeName) as RectTransform;
            int changed = 0;
            if (badge == null)
            {
                badge = (RectTransform)new GameObject(BadgeName, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image)).transform;
                badge.SetParent(plate.parent, false);
                badge.SetSiblingIndex(plate.GetSiblingIndex() + 1);
                var source = plate.GetComponent<Image>();
                var image = badge.GetComponent<Image>();
                image.sprite = source.sprite; image.type = source.type; image.color = source.color; image.raycastTarget = false;
                badge.anchorMin = badge.anchorMax = plate.anchorMin; badge.pivot = new Vector2(.5f, .5f);
                badge.sizeDelta = new Vector2(plate.sizeDelta.y + 12f, plate.sizeDelta.y);
                badge.anchoredPosition = plate.anchoredPosition - new Vector2(plate.sizeDelta.x * .5f + badge.sizeDelta.x * .5f + 6f, 0f);
                var number = new GameObject("Chapter Number", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text)).GetComponent<Text>();
                number.transform.SetParent(badge, false);
                var numberRect = number.rectTransform;
                numberRect.anchorMin = Vector2.zero; numberRect.anchorMax = Vector2.one; numberRect.offsetMin = numberRect.offsetMax = Vector2.zero;
                number.font = name.font; number.fontStyle = FontStyle.Bold; number.color = name.color;
                number.alignment = TextAnchor.MiddleCenter; number.raycastTarget = false;
                changed++;
            }
            var text = badge.GetComponentInChildren<Text>(true);
            // Gilded markers hide the element plate, so the number sits on the medallion's upper-left rim at a readable size.
            bool endless = node.Map.IsEndless;
            Vector2 size = new Vector2(endless ? 136f : 72f, 56f), position = new Vector2(-82f, 72f);
            int fontSize = endless ? 28 : 40;
            if (badge.sizeDelta != size || badge.anchoredPosition != position || badge.anchorMin != new Vector2(.5f, .5f) || text.fontSize != fontSize)
            {
                badge.anchorMin = badge.anchorMax = new Vector2(.5f, .5f);
                badge.sizeDelta = size; badge.anchoredPosition = position; text.fontSize = fontSize;
                EditorUtility.SetDirty(badge); EditorUtility.SetDirty(text); changed++;
            }
            string caption = endless ? "Endless" : chapter.ToString();
            if (text.text != caption) { text.text = caption; EditorUtility.SetDirty(text); changed++; }
            return changed;
        }

        public static void Validate()
        {
            var maps = RealmAdventureCatalog.Load().Worlds;
            ValidateCatalog(maps);
            for (int i = 0; i < maps.Length; i++)
                if (maps[i].RequiredWorldId != (i == 0 ? string.Empty : maps[i - 1].Id) ||
                    maps[i].RequiredWorldNodeId != (i == 0 ? string.Empty : maps[i - 1].CampaignCompletionNodeId))
                    throw new InvalidOperationException("Unchained story world: " + maps[i].Id);
            var scene = EditorSceneManager.OpenPreviewScene(AtlasScene);
            try
            {
                var view = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<WorldSelectionView>(true)).Single();
                var nodes = new SerializedObject(view).FindProperty("_nodes");
                if (nodes.arraySize != maps.Length) throw new InvalidOperationException("Unexpected Atlas marker count.");
                for (int i = 0; i < maps.Length; i++)
                {
                    var node = (WorldSelectionNodeView)nodes.GetArrayElementAtIndex(i).objectReferenceValue;
                    if (node == null || node.Map != maps[i] || node.Position != Position(i)) throw new InvalidOperationException("Atlas world out of order: " + maps[i].Id);
                    var badge = node.transform.Find("World Island Visual/" + BadgeName);
                    if (badge == null || badge.GetComponentInChildren<Text>(true).text != (maps[i].IsEndless ? "Endless" : (i + 1).ToString()))
                        throw new InvalidOperationException("Missing world badge: " + maps[i].Id);
                }
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }
    }
}

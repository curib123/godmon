using System.IO;
using System.Linq;
using Aevareth.Adventure;
using Aevareth.Editor;
using Aevareth.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace Aevareth.Tests.EditMode
{
    public sealed class MonsterStageSizingTests
    {
        private const string Root = "Assets/_Aevareth_Monster_Realm/";

        [TestCase("Home/Home")]
        [TestCase("World Map/World Map")]
        public void SharedMonsterDetailsBindOnlyActiveStageControls(string name)
        {
            var scene = EditorSceneManager.OpenPreviewScene(Root + "Scenes/" + name + ".unity");
            try
            {
                var view = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<MonsterCodexView>(true)).Single();
                var fields = new SerializedObject(view);
                var buttons = fields.FindProperty("_forms");
                var artwork = fields.FindProperty("_monsterFormArt");
                Assert.That(buttons.arraySize, Is.EqualTo(MonsterGrowth.MaxEvolutionStage));
                Assert.That(artwork.arraySize, Is.EqualTo(buttons.arraySize));
                for (int i = 0; i < buttons.arraySize; i++)
                {
                    var button = buttons.GetArrayElementAtIndex(i).objectReferenceValue as Button;
                    var image = artwork.GetArrayElementAtIndex(i).objectReferenceValue as Image;
                    Assert.That(button.name, Is.EqualTo("CodexForm_" + (i + 1)));
                    Assert.That(image.transform.IsChildOf(button.transform), Is.True);
                }
                var retained = view.GetComponentsInChildren<Button>(true).Where(button => button.name.StartsWith("CodexForm_") &&
                    int.TryParse(button.name.Substring("CodexForm_".Length), out int stage) && stage > MonsterGrowth.MaxEvolutionStage);
                Assert.That(retained.All(button => !button.gameObject.activeSelf), Is.True);
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        [Test] public void EveryEvolvingFamilyFitsItsBattleStageSizeWithoutMovingTheCamera()
        {
            var scene = EditorSceneManager.OpenPreviewScene(Root + "Scenes/Battle/Battle.unity");
            try
            {
                var layout = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<BattleStageLayout>(true)).Single();
                var canvas = layout.GetComponent<Canvas>(); canvas.renderMode = RenderMode.WorldSpace;
                var canvasRect = (RectTransform)canvas.transform;
                canvasRect.localScale = Vector3.one; canvasRect.localPosition = Vector3.zero;
                canvasRect.sizeDelta = new Vector2(1080, 1920);
                layout.GetComponent<PortraitFrame>().ApplyLayout();
                var settings = new SerializedObject(layout);
                var policy = settings.FindProperty("_monsterSizing").objectReferenceValue as MonsterStageSizing;
                Assert.That(policy, Is.SameAs(MonsterStageSizing.Load()));
                float stageTwoScale = settings.FindProperty("_referenceStageTwoScale").floatValue;
                float finalExtentRatio = settings.FindProperty("_referenceStageThreeScale").floatValue *
                    settings.FindProperty("_finalFormDisplayScale").floatValue;
                var map = AssetDatabase.LoadAssetAtPath<MapDefinition>(Root + "Data/Adventure/Maps/verdant-reach.asset");
                var images = layout.GetComponentsInChildren<Image>(true);
                var near = images.Single(image => image.name == "Player Back Art");
                var far = images.Single(image => image.name == "Enemy Front Art");
                var theme = CommerceUiTheme.Load();
                int families = 0;
                foreach (string guid in AssetDatabase.FindAssets("t:MonsterDefinition", new[] { Root + "Data/Adventure/Monsters" }))
                {
                    var monster = AssetDatabase.LoadAssetAtPath<MonsterDefinition>(AssetDatabase.GUIDToAssetPath(guid));
                    if (monster.IsRemovedFromRoster || monster.LockedEvolutionStage > 0) continue;
                    float firstNear = 0, firstFar = 0;
                    Vector3 cameraScale = Vector3.zero;
                    for (int stage = 1; stage <= Mathf.Min(monster.EvolutionFront.Length, MonsterGrowth.MaxEvolutionStage); stage++)
                    {
                        int level = Enumerable.Range(1, 100).First(value => monster.GetEvolutionStage(value) == stage);
                        layout.Configure(map, monster, monster, level, level);
                        Vector2 nearSize = PaintedSize(near, theme), farSize = PaintedSize(far, theme);
                        if (stage == 1)
                        {
                            firstNear = Mathf.Max(nearSize.x, nearSize.y);
                            firstFar = Mathf.Max(farSize.x, farSize.y);
                            Assert.That(firstNear, Is.Positive, monster.Id);
                            Assert.That(firstFar, Is.Positive, monster.Id);
                        }
                        else if (stage == 2)
                        {
                            Assert.That(Mathf.Max(nearSize.x, nearSize.y), Is.EqualTo(firstNear * stageTwoScale).Within(.03f), monster.Id);
                            Assert.That(Mathf.Max(farSize.x, farSize.y), Is.EqualTo(firstFar * stageTwoScale).Within(.03f), monster.Id);
                        }
                        else
                        {
                            Assert.That(Mathf.Max(nearSize.x, nearSize.y), Is.InRange(firstNear,
                                firstNear * finalExtentRatio + .03f), monster.Id + " near final form");
                            Assert.That(Mathf.Max(farSize.x, farSize.y), Is.InRange(firstFar,
                                firstFar * finalExtentRatio + .03f), monster.Id + " far final form");
                        }
                        Assert.That(Vector2.Distance(near.rectTransform.anchoredPosition, layout.PlayerGround), Is.LessThan(.001f));
                        Assert.That(Vector2.Distance(far.rectTransform.anchoredPosition, layout.EnemyGround), Is.LessThan(.001f));
                        if (stage > 1) Assert.That(near.transform.parent.localScale, Is.EqualTo(cameraScale));
                        cameraScale = near.transform.parent.localScale;
                    }
                    families++;
                }
                Assert.That(families, Is.GreaterThanOrEqualTo(70));
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        private static Vector2 PaintedSize(Image image, CommerceUiTheme theme)
        {
            Vector2 visible = Vector2.Scale(image.rectTransform.sizeDelta, theme.VisibleBounds(image.sprite).size);
            return Vector2.Scale(visible, image.rectTransform.lossyScale);
        }

        [Test] public void SavedCourseScenesUseStageSizedMonsterSilhouettes()
        {
            var stages = MonsterStageSizingAuthoring.SpriteStages();
            var policy = MonsterStageSizing.Load();
            var theme = CommerceUiTheme.Load();
            int worlds = 0, monsters = 0;
            foreach (string path in Directory.GetFiles(Root + "Scenes/Platformer", "*.unity"))
            {
                var scene = EditorSceneManager.OpenPreviewScene(path);
                try
                {
                    foreach (var presenter in scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<PlatformerStoryPresentation>(true)))
                    {
                        worlds++;
                        foreach (var renderer in presenter.GetComponentsInChildren<SpriteRenderer>(true))
                        {
                            if (renderer.sprite == null || !stages.TryGetValue(renderer.sprite, out int stage)) continue;
                            Rect visible = theme.VisibleBounds(renderer.sprite);
                            Vector2 size = Vector2.Scale(renderer.sprite.bounds.size, visible.size);
                            size = Vector2.Scale(size, new Vector2(Mathf.Abs(renderer.transform.lossyScale.x), Mathf.Abs(renderer.transform.lossyScale.y)));
                            Vector2 maximum = policy.WorldSize(stage);
                            Assert.That(Mathf.Max(size.x / maximum.x, size.y / maximum.y), Is.EqualTo(1f).Within(.002f), path + "/" + renderer.name);
                            monsters++;
                        }
                    }
                }
                finally { EditorSceneManager.ClosePreviewScene(scene); }
            }
            Assert.That(worlds, Is.EqualTo(RealmAdventureCatalog.Load().Worlds.Length));
            Assert.That(monsters, Is.GreaterThan(20));
        }

        [Test] public void WorldSizingPreservesFeetUnderScaledParentsAndDoesNotAccumulate()
        {
            var monster = AssetDatabase.LoadAssetAtPath<MonsterDefinition>(Root + "Data/Adventure/Monsters/leafkit.asset");
            var parent = new GameObject("Scaled course socket");
            var child = new GameObject("Monster", typeof(SpriteRenderer));
            child.transform.SetParent(parent.transform, false);
            parent.transform.localScale = Vector3.one * 1.7f;
            child.transform.localPosition = new Vector3(2, 4, 0);
            var renderer = child.GetComponent<SpriteRenderer>(); renderer.sprite = monster.GetFrontForLevel(100);
            try
            {
                Rect rect = CommerceUiTheme.Load().VisibleBounds(renderer.sprite); Bounds bounds = renderer.sprite.bounds;
                Vector3 foot = new Vector3(bounds.min.x + bounds.size.x * rect.center.x, bounds.min.y + bounds.size.y * rect.yMin, 0);
                Vector3 original = child.transform.TransformPoint(foot);
                Assert.That(MonsterStageSizingAuthoring.FitWorld(renderer, new Vector2(2.5f, 2.5f)), Is.True);
                Assert.That(Vector3.Distance(original, child.transform.TransformPoint(foot)), Is.LessThan(.0001f));
                Assert.That(MonsterStageSizingAuthoring.FitWorld(renderer, new Vector2(2.5f, 2.5f)), Is.False);
            }
            finally { Object.DestroyImmediate(parent); }
        }
    }
}

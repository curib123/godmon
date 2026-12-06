using System;
using System.Reflection;
using Aevareth.Adventure;
using Aevareth.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Aevareth.Tests.EditMode
{
    public sealed class MonsterStageUiSizingTests
    {
        private const string MonsterPath = "Assets/_Aevareth_Monster_Realm/Data/Adventure/Monsters/leafkit.asset";

        [Test]
        public void UnregisteredArtworkInheritsBattleWorldFillWithScreenOverrides()
        {
            var sizing = ScriptableObject.CreateInstance<MonsterStageSizing>();
            var texture = new Texture2D(16, 16);
            Sprite sprite = null;
            try
            {
                sprite = Sprite.Create(texture, new Rect(0, 0, 16, 16), new Vector2(.5f, .5f));
                sizing.Contexts = new[]
                {
                    new MonsterStageSizing.ContextSetting { Context = MonsterSizeContext.Battle, Fill = .7f },
                    new MonsterStageSizing.ContextSetting { Context = MonsterSizeContext.World, Fill = .8f }
                };
                Vector2 slot = new Vector2(200f, 120f);
                Vector2 battle = sizing.FitSpriteSize(sprite, new Rect(0, 0, 1, 1), slot, MonsterSizeContext.Battle);
                foreach (MonsterSizeContext context in new[] { MonsterSizeContext.Home, MonsterSizeContext.Detail,
                    MonsterSizeContext.Card, MonsterSizeContext.Shop, MonsterSizeContext.Sanctuary,
                    MonsterSizeContext.Progression, MonsterSizeContext.SkillCutIn })
                {
                    Vector2 actual = sizing.FitSpriteSize(sprite, new Rect(0, 0, 1, 1), slot, context);
                    Assert.That(Vector2.Distance(actual, battle), Is.LessThan(.001f), context.ToString());
                }
                sizing.Contexts = new[]
                {
                    new MonsterStageSizing.ContextSetting { Context = MonsterSizeContext.Battle, Fill = .7f },
                    new MonsterStageSizing.ContextSetting { Context = MonsterSizeContext.Home, Fill = .6f },
                    new MonsterStageSizing.ContextSetting { Context = MonsterSizeContext.World, Fill = .8f }
                };
                Assert.That(sizing.FitSpriteSize(sprite, new Rect(0, 0, 1, 1), slot, MonsterSizeContext.Home).y,
                    Is.LessThan(battle.y), "Explicit screen tuning must be preserved.");
            }
            finally
            {
                if (sprite != null) Object.DestroyImmediate(sprite);
                Object.DestroyImmediate(texture);
                Object.DestroyImmediate(sizing);
            }
        }

        [Test]
        public void BattleSelectionAndResultPortraitsUseTheSameEvolutionRatios()
        {
            var sizing=MonsterStageSizing.Load();
            var monster=AssetDatabase.LoadAssetAtPath<MonsterDefinition>(MonsterPath);
            Assert.That(sizing,Is.Not.Null);
            Assert.That(monster,Is.Not.Null);
            var card=new GameObject("Selection card well",typeof(RectTransform));
            var child=new GameObject("Monster Art",typeof(RectTransform),typeof(CanvasRenderer),typeof(Image));
            try
            {
                card.GetComponent<RectTransform>().sizeDelta=new Vector2(420,350);
                child.transform.SetParent(card.transform,false);
                var art=child.GetComponent<Image>();
                Rect slot=new Rect(-175,-110,350,250);
                Vector2 modal=new Vector2(630,310);
                float cardBasis=0f,resultBasis=0f;
                for(int stage=1;stage<=MonsterGrowth.MaxEvolutionStage;stage++)
                {
                    Sprite sprite=monster.GetFrontForStage(stage);
                    Rect bounds=sizing.VisibleBounds(sprite,new Rect(0f,0f,1f,1f));
                    MonsterSilhouetteLayout.FitInRect(art,sprite,bounds,slot,MonsterSizeContext.Card);
                    Vector2 cardBody=Vector2.Scale(art.rectTransform.sizeDelta,bounds.size);
                    Vector2 resultBody=Vector2.Scale(sizing.FitSpriteSize(sprite,bounds,modal,MonsterSizeContext.Result),bounds.size);
                    float cardExtent=Mathf.Max(cardBody.x,cardBody.y),resultExtent=Mathf.Max(resultBody.x,resultBody.y);
                    if(stage==1){cardBasis=cardExtent;resultBasis=resultExtent;}
                    Assert.That(cardExtent,Is.EqualTo(cardBasis*sizing.ForStage(stage)).Within(.01f));
                    Assert.That(resultExtent,Is.EqualTo(resultBasis*sizing.ForStage(stage)).Within(.01f));
                    Assert.That(cardExtent,Is.LessThanOrEqualTo(Mathf.Min(slot.width,slot.height)+.01f));
                    Assert.That(resultExtent,Is.LessThanOrEqualTo(Mathf.Min(modal.x,modal.y)+.01f));
                }
            }
            finally { Object.DestroyImmediate(child); Object.DestroyImmediate(card); }
        }

        [TestCase(1080f, 1920f)]
        [TestCase(941f, 1672f)]
        public void HomeAndMonsterViewFitTheSameLargeBattleInspiredSilhouette(float width, float height)
        {
            var screen = new Vector2(width, height);
            float monsterViewHeroHeight = Mathf.Min(height * .53f, 1000f);
            Vector2 home = MonsterStageSizing.BattleReferencePortraitMaximum(
                screen, new Vector2(width * .90f, height * .42f));
            Vector2 detail = MonsterStageSizing.BattleReferencePortraitMaximum(
                screen, new Vector2(width * .90f, monsterViewHeroHeight * .86f));
            Assert.That(Vector2.Distance(home, detail), Is.LessThan(.01f),
                "Home and Monster View should reserve identical full portrait silhouette space.");
            Assert.That(home.x, Is.EqualTo(width * .86f).Within(.01f));
            Assert.That(home.y, Is.EqualTo(height * .40f).Within(.01f));

            var sizing = MonsterStageSizing.Load();
            var monster = AssetDatabase.LoadAssetAtPath<MonsterDefinition>(MonsterPath);
            Assert.That(sizing, Is.Not.Null);
            Assert.That(monster, Is.Not.Null);
            var portrait = new GameObject("Full-screen portrait", typeof(RectTransform), typeof(Image));
            try
            {
                var art = portrait.GetComponent<Image>();
                var clearance = new Rect(0f, 0f, 4000f, 4000f);
                var ground = new Vector2(2000f, 1000f);
                for (int stage = 1; stage <= MonsterGrowth.MaxEvolutionStage; stage++)
                {
                    Sprite sprite = monster.GetFrontForStage(stage);
                    Rect visible = sizing.VisibleBounds(sprite, new Rect(0f, 0f, 1f, 1f));
                    foreach (var context in new[] { MonsterSizeContext.Home, MonsterSizeContext.Detail })
                    {
                        Vector2 reference = context == MonsterSizeContext.Home ? home : detail;
                        Vector2 prior = sizing.FitSpriteSize(sprite, visible, reference, context);
                        MonsterSilhouetteLayout.FitHero(art, sprite, visible, ground, reference, clearance, context);
                        Vector2 body = Vector2.Scale(art.rectTransform.rect.size, visible.size);
                        Vector2 expected = Vector2.Scale(prior, visible.size);
                        Assert.That(Vector2.Distance(body, expected), Is.LessThan(.01f),
                            $"{context} Stage {stage} uses the standard portrait size when there is room.");

                        var compactClearance = new Rect(ground.x - 50f, ground.y - 10f, 100f, 160f);
                        MonsterSilhouetteLayout.FitHero(art, sprite, visible, ground, reference, compactClearance, context);
                        body = Vector2.Scale(art.rectTransform.rect.size, visible.size);
                        Assert.That(body.x, Is.InRange(.01f, compactClearance.width + .01f));
                        Assert.That(body.y, Is.InRange(.01f, compactClearance.height + .01f));
                        Assert.That(art.rectTransform.anchoredPosition, Is.EqualTo(ground));
                    }
                }
            }
            finally { Object.DestroyImmediate(portrait); }

            Vector2 compact = MonsterStageSizing.BattleReferencePortraitMaximum(
                screen, new Vector2(300f, 220f));
            Assert.That(compact.x, Is.LessThanOrEqualTo(300f));
            Assert.That(compact.y, Is.LessThanOrEqualTo(220f));
        }

        [TestCase(150f, 128f)]
        [TestCase(175f, 170f)]
        [TestCase(400f, 380f)]
        public void CodexAndWorldSelectionCardsShareTheSameStandardAcrossFamilies(float width, float height)
        {
            var sizing = MonsterStageSizing.Load();
            var monster = AssetDatabase.LoadAssetAtPath<MonsterDefinition>(MonsterPath);
            Assert.That(sizing, Is.Not.Null);
            Assert.That(monster, Is.Not.Null);
            Assert.That(sizing.IsValid(out string error), Is.True, error);
            var bounds = new Rect(0f, 0f, 1f, 1f);
            var maximum = new Vector2(width * .94f, height * .88f);
            float expectedBasis = Mathf.Min(maximum.x, maximum.y) * .9f / sizing.MaximumScale;
            foreach (var family in new[]
            {
                monster, AssetDatabase.LoadAssetAtPath<MonsterDefinition>(
                    "Assets/_Aevareth_Monster_Realm/Data/Adventure/Monsters/barkskip.asset")
            })
            {
                Assert.That(family, Is.Not.Null);
                for (int stage = 1; stage <= MonsterGrowth.MaxEvolutionStage; stage++)
                {
                    var sprite = family.GetFrontForStage(stage);
                    Vector2 body = Vector2.Scale(sizing.FitSpriteSize(sprite, bounds, maximum, MonsterSizeContext.Card),
                        sizing.VisibleBounds(sprite, bounds).size);
                    Assert.That(Mathf.Max(body.x,body.y), Is.EqualTo(expectedBasis * sizing.ForStage(stage)).Within(.01f), family.Id);
                }
            }
        }

        [Test]
        public void WorldSelectionSilhouettePreservesUndiscoveredTintAndPivot()
        {
            var monster = AssetDatabase.LoadAssetAtPath<MonsterDefinition>(MonsterPath);
            var sizing = MonsterStageSizing.Load();
            var root = new GameObject("Guide portrait well", typeof(RectTransform));
            var art = new GameObject("Monster silhouette", typeof(RectTransform),
                typeof(CanvasRenderer), typeof(Image));
            try
            {
                art.transform.SetParent(root.transform, false);
                var image = art.GetComponent<Image>();
                Sprite sprite = monster.GetFrontForLevel(1);
                var visible = sizing.VisibleBounds(sprite, new Rect(0f, 0f, 1f, 1f));
                Vector2 maximum = new Vector2(150f, 128f);
                Vector2 ground = new Vector2(80f, 12f);
                MonsterSilhouetteLayout.FitTinted(image, sprite, visible, ground,
                    maximum, Color.black, MonsterSizeContext.Card);
                Assert.That(image.enabled, Is.True);
                Assert.That(image.color, Is.EqualTo(Color.black),
                    "Undiscovered monsters must remain black silhouettes.");
                Assert.That(image.rectTransform.pivot,
                    Is.EqualTo(sizing.GroundContact(sprite, visible)));
                Assert.That(image.rectTransform.sizeDelta,
                    Is.EqualTo(sizing.FitSpriteSize(sprite, visible, maximum, MonsterSizeContext.Card)));
                Assert.That(image.rectTransform.localScale, Is.EqualTo(Vector3.one));
            }
            finally { Object.DestroyImmediate(root); }
        }

        [TestCase(true, false)]
        [TestCase(false, true)]
        public void ResponsiveCardFittingDoesNotToggleBoundGraphics(bool compact, bool grid)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Aevareth_Monster_Realm/Prefabs/UI/Components/AevarethGildedMonsterCard.prefab");
            var root = Object.Instantiate(prefab);
            try
            {
                var panel = root.GetComponent<MonsterCardPanel>();
                var fields = new SerializedObject(panel);
                fields.FindProperty("_compactGilded").boolValue = compact;
                fields.FindProperty("_commerceCodexGrid").boolValue = grid;
                fields.ApplyModifiedPropertiesWithoutUndo();
                panel.Show(AssetDatabase.LoadAssetAtPath<MonsterDefinition>(MonsterPath), 80, true, false, "Ready");
                var glyph = (Image)fields.FindProperty("_elementGlyph").objectReferenceValue;
                var label = (Text)fields.FindProperty("_elementLabel").objectReferenceValue;
                var glyphEvents = glyph.gameObject.AddComponent<PresentationRefreshTests.HealthLifecycleCounter>();
                var labelEvents = label.gameObject.AddComponent<PresentationRefreshTests.HealthLifecycleCounter>();
                glyphEvents.EnableCount = glyphEvents.DisableCount = labelEvents.EnableCount = labelEvents.DisableCount = 0;
                for (int i = 0; i < 4; i++) panel.FitPortrait();
                Assert.That(glyphEvents.EnableCount + glyphEvents.DisableCount + labelEvents.EnableCount + labelEvents.DisableCount, Is.Zero,
                    "Size-only layout must not disable and re-enable graphics inside Unity's rebuild loop.");
                Assert.That(glyph.gameObject.activeSelf, Is.True);
                Assert.That(label.gameObject.activeSelf, Is.False);
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void StarterMonsterSelectionUsesOneElementCircleAndLargePortrait()
        {
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/_Aevareth_Monster_Realm/Prefabs/UI/Components/AevarethGildedMonsterCard.prefab");
            var root=Object.Instantiate(prefab);
            try
            {
                var panel=root.GetComponent<MonsterCardPanel>();
                var fields=new SerializedObject(panel);
                fields.FindProperty("_starterCarouselCard").boolValue=true;
                fields.FindProperty("_compactGilded").boolValue=false;
                fields.FindProperty("_commerceCodexGrid").boolValue=false;
                fields.ApplyModifiedPropertiesWithoutUndo();
                root.GetComponent<RectTransform>().sizeDelta=new Vector2(620f,730f);
                var monster=AssetDatabase.LoadAssetAtPath<MonsterDefinition>(MonsterPath);
                panel.Show(monster,1,true,false);
                panel.FitPortrait();
                var ornamental=(CelestialPanelGraphic)fields.FindProperty("_sigil").objectReferenceValue;
                var icon=(Image)fields.FindProperty("_sigilGlyph").objectReferenceValue;
                Assert.That(ornamental.gameObject.activeSelf,Is.False,
                    "The element sprite already includes a circle; never stack an extra badge panel.");
                Assert.That(icon.gameObject.activeSelf,Is.True);
                Assert.That(icon.enabled,Is.True);
                var portrait=panel.Portrait;
                var sizing=MonsterStageSizing.Load();
                Rect visible=sizing.VisibleBounds(portrait.sprite,new Rect(0,0,1,1));
                Vector2 maximum=new Vector2(620f*.90f,730f*.62f);
                Assert.That(fields.FindProperty("_starterPortraitMagnification").floatValue,Is.EqualTo(1.5f));
                Vector2 expected=sizing.FitSpriteSize(portrait.sprite,visible,maximum,MonsterSizeContext.Card)*1.5f;
                Assert.That(Vector2.Distance(portrait.rectTransform.sizeDelta,expected),Is.LessThan(.1f));
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void RestCardRefreshAndRebindingKeepTheAuthoredMotionBase()
        {
            var root = new GameObject("Rest sizing", typeof(RectTransform), typeof(Canvas));
            try
            {
                var monster = AssetDatabase.LoadAssetAtPath<MonsterDefinition>(MonsterPath);
                var builder = Type.GetType("Aevareth.Editor.MonsterRestSceneBuilder, Aevareth.Editor");
                var factory = builder.GetMethod("BuildCard", BindingFlags.Static | BindingFlags.NonPublic);
                var card = (MonsterRestCard)factory.Invoke(null, new object[] { root.transform, new[] { monster } });
                var portrait = card.GetComponent<MonsterCardPanel>().Portrait.rectTransform;
                var scale = new Vector3(1.08f, 1.08f, 1f);
                var rotation = Quaternion.Euler(0f, 0f, 3f);
                portrait.localScale = scale; portrait.localRotation = rotation;
                var session = new WorldSession();
                card.Bind(session, monster);
                for (int i = 0; i < 8; i++)
                {
                    portrait.localScale = Vector3.Scale(scale, new Vector3(.99f, 1.025f, 1f));
                    card.Refresh();
                    Assert.That(portrait.localScale, Is.EqualTo(scale));
                }
                portrait.localRotation = rotation * Quaternion.Euler(0f, 0f, -9f);
                card.Bind(session, monster);
                Assert.That(portrait.localScale, Is.EqualTo(scale));
                Assert.That(Quaternion.Angle(portrait.localRotation, rotation), Is.LessThan(.001f));
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void EvolutionPreviewsKeepStageSizeThroughMotionResizeAndReplay()
        {
            var monster = AssetDatabase.LoadAssetAtPath<MonsterDefinition>(MonsterPath);
            Assert.That(monster, Is.Not.Null);
            Assert.That(MonsterStageSizing.Load(), Is.Not.Null);
            var root = new GameObject("Progression sizing", typeof(RectTransform));
            try
            {
                var parent = (RectTransform)root.transform;
                parent.sizeDelta = new Vector2(800, 600);
                var controller = root.AddComponent<ProgressionSequenceController>();
                Image before = Portrait(root.transform, "Before"), after = Portrait(root.transform, "After");
                var fields = new SerializedObject(controller);
                fields.FindProperty("_portrait").objectReferenceValue = before;
                fields.FindProperty("_afterPortrait").objectReferenceValue = after;
                fields.ApplyModifiedPropertiesWithoutUndo();
                int evolutionLevel = GameBalance.Current.EvolutionTwo;
                var receipt = MonsterProgressionRecord.Preview(monster, MonsterGrowth.ExperienceForLevel(evolutionLevel - 1),
                    MonsterGrowth.ExperienceForLevel(evolutionLevel));
                Assert.That(receipt.InitialStage, Is.EqualTo(1));
                Assert.That(receipt.FinalStage, Is.EqualTo(2));
                controller.Preview(receipt, ProgressionPhase.Evolution, .55f);
                Vector2 oldSize = before.rectTransform.sizeDelta, newSize = after.rectTransform.sizeDelta;
                Assert.That(after.sprite, Is.SameAs(receipt.AfterPortrait));
                Assert.That(before.sprite, Is.SameAs(receipt.BeforePortrait));
                Assert.That(VisibleBodyAxis(after), Is.GreaterThan(VisibleBodyAxis(before)),
                    "The new form must retain its larger visible body during the reveal.");
                Vector3 oldMotion = before.rectTransform.localScale, newMotion = after.rectTransform.localScale;
                Color oldTint = before.color, newTint = after.color;

                parent.sizeDelta *= 2f;
                parent.ForceUpdateRectTransforms();
                // This runtime controller is not ExecuteAlways; exercise its resize boundary explicitly in EditMode.
                var resize = typeof(ProgressionSequenceController).GetMethod("OnRectTransformDimensionsChange", BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.That(resize, Is.Not.Null);
                resize.Invoke(controller, null);
                Assert.That(before.rectTransform.localScale, Is.EqualTo(oldMotion));
                Assert.That(after.rectTransform.localScale, Is.EqualTo(newMotion));
                Assert.That(before.color, Is.EqualTo(oldTint));
                Assert.That(after.color, Is.EqualTo(newTint));
                Assert.That(Vector2.Distance(before.rectTransform.sizeDelta, oldSize * 2), Is.LessThan(.01f));
                Assert.That(Vector2.Distance(after.rectTransform.sizeDelta, newSize * 2), Is.LessThan(.01f));

                controller.SkipAnimation();
                Assert.That(before.rectTransform.localScale, Is.EqualTo(Vector3.one));
                controller.Hide();
                controller.Preview(receipt, ProgressionPhase.Evolution, .55f);
                Assert.That(Vector2.Distance(before.rectTransform.sizeDelta, oldSize * 2), Is.LessThan(.01f), "Reopening must not capture the previous fitted sprite as its socket.");
                Assert.That(Vector2.Distance(after.rectTransform.sizeDelta, newSize * 2), Is.LessThan(.01f));
                Assert.That(receipt.AfterExperience, Is.EqualTo(MonsterGrowth.ExperienceForLevel(evolutionLevel)));
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void SkillCutInKeepsStageGrowthAcrossRepeatedSamplesAndCasterChanges()
        {
            var monster = AssetDatabase.LoadAssetAtPath<MonsterDefinition>(MonsterPath);
            var root = new GameObject("Cut-in sizing", typeof(RectTransform), typeof(CanvasRenderer));
            try
            {
                ((RectTransform)root.transform).sizeDelta = new Vector2(1080, 1920);
                var cutIn = root.AddComponent<SkillCinematicCutIn>();
                Image portrait = Portrait(root.transform, "Cut-in portrait"), source = Portrait(root.transform, "Caster");
                cutIn.Configure(null, portrait, null, null, null);
                source.sprite = monster.GetFrontForLevel(1);
                cutIn.BeginCast(source, false); cutIn.Sample(0f, true, true);
                Vector2 firstSize = portrait.rectTransform.sizeDelta;
                float firstHeight = VisibleHeight(portrait);
                cutIn.Sample(1f, true, true);
                Assert.That(portrait.rectTransform.sizeDelta, Is.EqualTo(firstSize));
                source.sprite = monster.GetFrontForLevel(80);
                cutIn.BeginCast(source, true); cutIn.Sample(0f, true, true);
                Assert.That(VisibleHeight(portrait), Is.GreaterThan(firstHeight));
                source.sprite = monster.GetFrontForLevel(1);
                cutIn.BeginCast(source, false); cutIn.Sample(0f, true, true);
                Assert.That(portrait.rectTransform.sizeDelta, Is.EqualTo(firstSize));
            }
            finally { Object.DestroyImmediate(root); }
        }

        private static Image Portrait(Transform parent, string name)
        {
            var image = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            image.transform.SetParent(parent, false);
            image.rectTransform.anchorMin = Vector2.one * .1f;
            image.rectTransform.anchorMax = Vector2.one * .9f;
            image.rectTransform.offsetMin = image.rectTransform.offsetMax = Vector2.zero;
            return image;
        }

        private static float VisibleHeight(Image image) => image.rectTransform.rect.height *
            MonsterStageSizing.Load().VisibleBounds(image.sprite, new Rect(0, 0, 1, 1)).height;

        private static float VisibleBodyAxis(Image image)
        {
            var bounds = MonsterStageSizing.Load().VisibleBounds(image.sprite, new Rect(0, 0, 1, 1));
            var body = Vector2.Scale(image.rectTransform.rect.size, bounds.size);
            return Mathf.Max(body.x, body.y);
        }
    }
}

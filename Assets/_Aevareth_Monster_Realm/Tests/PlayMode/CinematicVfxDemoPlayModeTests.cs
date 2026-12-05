#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using Aevareth.Adventure;
using Aevareth.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Aevareth.Tests.PlayMode
{
    public sealed class CinematicVfxDemoPlayModeTests
    {
        private const string Root="Assets/_Aevareth_Monster_Realm/";

        [UnityTest]
        public IEnumerator FiveAuthoredScoresSeekHoldRewindAndResetWithoutLeakingParticlesOrTrails()
        {
            var host=new GameObject("Cinematic visual contract",typeof(RectTransform),typeof(Canvas));
            ((RectTransform)host.transform).sizeDelta=new Vector2(1080,1920);
            try
            {
                foreach(string id in new[]{"electric-lightning-dash","water-pressure-needle","fire-kiln-heart","poison-venomglass-dart","psychic-prism-mind-ward"})
                {
                    var source=AssetDatabase.LoadAssetAtPath<BattleSkillPresentation>(Root+"Prefabs/Skills/"+id+".prefab");
                    Assert.That(source, Is.Not.Null, id);
                    var view=Object.Instantiate(source,host.transform,false);view.gameObject.SetActive(true);
                    var rect=(RectTransform)view.transform;rect.sizeDelta=new Vector2(1080,1920);
                    var score=view.AuthoredSequence;
                    foreach(bool mirrored in new[]{false,true})
                    {
                        Vector2 from=mirrored?new Vector2(780,1260):new Vector2(300,960),to=mirrored?new Vector2(300,960):new Vector2(780,1260);
                        score.ConfigureCasterMotion((to-from)*.4f,Vector2.zero,mirrored);
                        foreach(float time in new[]{0,.2f,view.ReleaseTime,view.ContactTime,.9f,view.ContactTime,.2f,view.ContactTime})
                            view.Sample(from,to,time,false,false);
                        int count=score.ImpactParticles.Sum(t=>t.System.particleCount);
                        Assert.That(count,Is.GreaterThan(0),id+" must show the essential CPU contact burst.");
                        view.Sample(from,to,view.ContactTime,false,false);
                        Assert.That(score.ImpactParticles.Sum(t=>t.System.particleCount),Is.EqualTo(count),"A hit freeze cannot launch another burst.");
                        view.ResetEffect();
                        Assert.That(score.Particles.Concat(score.ImpactParticles).Sum(t=>t.System.particleCount),Is.Zero);
                        Assert.That(score.Trails.All(t=>!t.Line.enabled&&t.Line.positionCount==0),Is.True);
                        Assert.That(score.Meshes.All(t=>!t.Renderer.enabled),Is.True);
                        view.Sample(from,to,view.ContactTime,true,false);
                        Assert.That(score.Trails.All(t=>!t.Line.enabled),Is.True,"Reduced motion removes moving wakes.");
                        view.ResetEffect();
                    }
                    Object.DestroyImmediate(view.gameObject);
                    yield return null;
                }
            }
            finally {Object.DestroyImmediate(host);}
        }

        [Test]
        public void PassiveIndicatorChangesPaletteForAllElementsAndHidesWhenNoPassive()
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(Root+"Prefabs/Skills/ElectricPassiveIndicator.prefab");
            var host = new GameObject("Passive palette host",typeof(RectTransform),typeof(Canvas));
            var actorObject = new GameObject("Actor art",typeof(RectTransform),typeof(CanvasRenderer),typeof(Image));
            actorObject.transform.SetParent(host.transform,false);
            var art = actorObject.GetComponent<Image>();
            var presenter = Object.Instantiate(source.GetComponent<SkillPassivePresentation>(),host.transform,false);
            var originalSigil = presenter.Sigil.sprite;
            var originalSpark = presenter.Spark.sprite;
            var monster = ScriptableObject.CreateInstance<MonsterDefinition>();
            try
            {
                monster.Passive = PassiveKind.Precision;
                foreach (MapElement element in Elements.All)
                {
                    monster.Element = element;
                    presenter.Bind(monster,100,100,art,null);
                    presenter.Sample(.2f,false,false);
                    Assert.That(presenter.SelectedPreset,Is.Not.Null,element+" passive palette must exist.");
                    Assert.That(presenter.SelectedPreset.Element,Is.EqualTo(element));
                    Assert.That(presenter.Sigil.enabled,Is.True,element+" passive indicator must be visible.");
                    Assert.That(presenter.Spark.enabled,Is.True);
                    var palette = presenter.FindPreset(element);
                    Assert.That(presenter.Sigil.sprite,Is.SameAs(element == MapElement.Electric ?
                        originalSigil : palette.ImpactMask),element+" must not show Electric artwork.");
                    Assert.That(presenter.Spark.sprite,Is.SameAs(element == MapElement.Electric ?
                        originalSpark : palette.DeliveryMask),element+" must use its authored element artwork.");
                }
                // Loop order finishes on Psychic; switching back to Electric restores its original design.
                monster.Element = MapElement.Electric;
                presenter.Bind(monster,100,100,art,null);
                presenter.Sample(.2f,false,false);
                Assert.That(presenter.Sigil.sprite,Is.SameAs(originalSigil));
                Assert.That(presenter.Spark.sprite,Is.SameAs(originalSpark));
                monster.Passive = PassiveKind.None;
                presenter.Bind(monster,100,100,art,null);
                presenter.Sample(.2f,false,false);
                Assert.That(presenter.Sigil.enabled,Is.False);
                Assert.That(presenter.Spark.enabled,Is.False);
                presenter.Clear();
                Assert.That(presenter.Sigil.sprite,Is.SameAs(originalSigil));
                Assert.That(presenter.Spark.sprite,Is.SameAs(originalSpark));
            }
            finally { Object.DestroyImmediate(monster); Object.DestroyImmediate(host); }
        }

        [Test]
        public void PassiveIndicatorRecognizesAReplacementMonsterWithTheSameElementAndPassive()
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(Root+"Prefabs/Skills/ElectricPassiveIndicator.prefab");
            var host = new GameObject("Shared battle art",typeof(RectTransform),typeof(Canvas));
            var actor = new GameObject("Reused art",typeof(RectTransform),typeof(CanvasRenderer),typeof(Image));
            actor.transform.SetParent(host.transform,false);
            var image = actor.GetComponent<Image>();
            var presenter = Object.Instantiate(source.GetComponent<SkillPassivePresentation>(),host.transform,false);
            var first = ScriptableObject.CreateInstance<MonsterDefinition>();
            var second = ScriptableObject.CreateInstance<MonsterDefinition>();
            try
            {
                first.Element = second.Element = MapElement.Electric;
                first.Passive = second.Passive = PassiveKind.Precision;
                presenter.Bind(first,100,100,image,null);
                var activated = typeof(SkillPassivePresentation).GetField("_activatedAt",
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                Assert.That(activated,Is.Not.Null);
                activated.SetValue(presenter,float.NegativeInfinity);
                presenter.Bind(second,100,100,image,null);
                Assert.That((float)activated.GetValue(presenter),Is.GreaterThan(float.NegativeInfinity),
                    "The newly deployed monster must get its own passive activation.");
                activated.SetValue(presenter,float.NegativeInfinity);
                presenter.Bind(second,100,100,image,null);
                Assert.That((float)activated.GetValue(presenter),Is.EqualTo(float.NegativeInfinity),
                    "Rebinding the same monster every frame must not replay the activation.");
            }
            finally
            {
                Object.DestroyImmediate(first);
                Object.DestroyImmediate(second);
                Object.DestroyImmediate(host);
            }
        }

        [Test]
        public void PassiveIndicatorReactivatesWhenPartySlotsShareOneMonsterDefinition()
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(
                Root+"Prefabs/Skills/ElectricPassiveIndicator.prefab");
            Assert.That(source, Is.Not.Null);
            var host = new GameObject("Same-family switch host",typeof(RectTransform),typeof(Canvas));
            var actor = new GameObject("Reused art",typeof(RectTransform),typeof(CanvasRenderer),typeof(Image));
            actor.transform.SetParent(host.transform,false);
            var view = Object.Instantiate(source.GetComponent<SkillPassivePresentation>(),host.transform,false);
            var monster = ScriptableObject.CreateInstance<MonsterDefinition>();
            try
            {
                monster.Element = MapElement.Electric;
                monster.Passive = PassiveKind.Precision;
                var image = actor.GetComponent<Image>();
                var field = typeof(SkillPassivePresentation).GetField("_activatedAt",
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                Assert.That(field, Is.Not.Null);
                view.Bind(monster,100,100,image,null,0);
                field.SetValue(view,float.NegativeInfinity);

                view.Bind(monster,100,100,image,null,1);
                Assert.That((float)field.GetValue(view),Is.GreaterThan(float.NegativeInfinity),
                    "Switching party slots must activate the new fighter even when the definition is shared.");
                field.SetValue(view,float.NegativeInfinity);

                view.Bind(monster,100,100,image,null,1);
                Assert.That((float)field.GetValue(view),Is.EqualTo(float.NegativeInfinity),
                    "Per-frame refresh of the same party slot must stay quiet.");
                view.Bind(monster,100,100,image,null,0);
                Assert.That((float)field.GetValue(view),Is.GreaterThan(float.NegativeInfinity),
                    "Switching back to the original slot must activate again.");
            }
            finally { Object.DestroyImmediate(monster); Object.DestroyImmediate(host); }
        }

        [Test]
        public void AuthoredMeshOffsetsMirrorCorrectlyForBothCasterSides()
        {
            var source = AssetDatabase.LoadAssetAtPath<BattleSkillPresentation>(
                Root+"Prefabs/Skills/electric-lightning-dash.prefab");
            Assert.That(source, Is.Not.Null);
            var host = new GameObject("Mirrored mesh contract",typeof(RectTransform),typeof(Canvas));
            ((RectTransform)host.transform).sizeDelta = new Vector2(1080,1920);
            try
            {
                var view = Object.Instantiate(source,host.transform,false);
                ((RectTransform)view.transform).sizeDelta = new Vector2(1080,1920);
                var score = view.AuthoredSequence;
                var mesh = score.Meshes.Single(t => t.Renderer != null);
                // Existing sample prefabs currently author X=0. Exercise a nonzero
                // offset so a future asymmetrical authored mesh cannot regress.
                mesh.Offset = new Vector2(64,-90);
                foreach (bool mirrored in new[]{false,true})
                {
                    var from = mirrored ? new Vector2(780,960) : new Vector2(300,960);
                    var target = mirrored ? new Vector2(300,1260) : new Vector2(780,1260);
                    score.ConfigureCasterMotion(Vector2.zero,Vector2.zero,mirrored);
                    view.Sample(from,target,(mesh.Start + mesh.End) / 2f,false,false);
                    Assert.That(mesh.Renderer.enabled,Is.True);
                    var rect = (RectTransform)view.transform;
                    var expected = rect.rect.min + Vector2.Scale(
                        (target + new Vector2(mirrored ? -64 : 64,-90)) /
                        new Vector2(1080,1920),rect.rect.size);
                    Assert.That(mesh.Renderer.transform.localPosition.x,
                        Is.EqualTo(expected.x).Within(.01f), "Mirror the authored horizontal offset.");
                    Assert.That(mesh.Renderer.transform.localPosition.y,
                        Is.EqualTo(expected.y).Within(.01f), "Preserve the authored vertical offset.");
                    view.ResetEffect();
                }
            }
            finally { Object.DestroyImmediate(host); }
        }

        [UnityTest]
        public IEnumerator PersistentBudgetsOnlyChangeWhenTheGameplayOwnerSuppliesAnotherCount()
        {
            var host=new GameObject("Status budget contract",typeof(RectTransform),typeof(Canvas));
            try
            {
                var actor = new GameObject("Current Battle portrait", typeof(RectTransform), typeof(CanvasRenderer),
                    typeof(Image), typeof(BattleMonsterVisual));
                actor.transform.SetParent(host.transform, false);
                var image = actor.GetComponent<Image>();
                image.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(Root + "Art/VFX/Cinematic/Textures/Circle.png");
                Assert.That(image.sprite, Is.Not.Null);
                image.rectTransform.sizeDelta = new Vector2(200, 300);
                var renderer = new GameObject("Current Battle artwork").AddComponent<SpriteRenderer>();
                renderer.transform.SetParent(actor.transform, false);
                actor.GetComponent<BattleMonsterVisual>().ConfigureRenderer(renderer);
                foreach (string id in new[] { "grass-root-aegis", "glass-clearvault-ward" })
                {
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Root + "Prefabs/Skills/" + id + ".prefab");
                    Assert.That(prefab, Is.Not.Null, id);
                    var source = prefab.GetComponentInChildren<SkillStatusPresentation>(true);
                    Assert.That(source, Is.Not.Null, id);
                    var status = Object.Instantiate(source, host.transform, false);
                    var aura = status.Aura;
                    Assert.That(aura, Is.Not.Null, id);
                    Assert.That(aura.HasShieldOrbit, Is.True, id);
                    aura.FitShieldOrbit(image, image.rectTransform.rect, -300f, 300f);
                    status.SetStatus(3, 100, 0, 1, 120, true);
                    status.Sample(0f, false, false);
                    status.Sample(1f, false, false);
                    Assert.That(aura.FrontRibbon.enabled && aura.RearRibbon.enabled, Is.True, id);
                    status.Sample(500f, false, false);
                    status.Sample(0f, false, false);
                    Assert.That(aura.FrontRibbon.enabled || aura.RearRibbon.enabled, Is.False, id);
                    status.ReactToHit();
                    status.Sample(1000f, false, false);
                    Assert.That(aura.FrontRibbon.enabled && aura.RearRibbon.enabled, Is.True, id);
                    Assert.That(aura.ObservedHits, Is.EqualTo(3));
                    Assert.That(status.RemainingHits, Is.EqualTo(3));
                    Assert.That(status.ShieldHp, Is.EqualTo(100));
                    status.SetStatus(2, 80, 0, 1, 120, true);
                    status.Sample(1001f, false, true);
                    Assert.That(aura.ObservedHits, Is.EqualTo(2));
                    Assert.That(status.RemainingHits, Is.EqualTo(2));
                    Assert.That(status.ShieldHp, Is.EqualTo(80));
                    status.ClearStatus();
                    Assert.That(aura.ObservedHits, Is.Zero);
                    Assert.That(aura.FrontRibbon.enabled || aura.RearRibbon.enabled, Is.False);
                    Object.DestroyImmediate(status.gameObject);
                    yield return null;
                }

                var fallback = Resources.Load<SkillStatusPresentation>(SkillStatusPresentation.FallbackResource);
                Assert.That(fallback, Is.Not.Null);
                var itemStatus = Object.Instantiate(fallback, host.transform, false);
                itemStatus.CopyDesign(fallback, null, StatusKind.None, true);
                itemStatus.SetStatus(3, 100, 0, 1, 120);
                itemStatus.BindEnergy(image, ItemIds.AegisTonic);
                var energy = itemStatus.Energy;
                Assert.That(energy, Is.Not.Null);
                Assert.That(energy.StyleId, Is.EqualTo(ItemIds.AegisTonic));
                var ambient = energy.Particles;
                float start = Time.unscaledTime;
                itemStatus.Sample(start + 1f, false, false);
                Assert.That(ambient.particleCount, Is.GreaterThan(0), "The shield item emits its authored activation particles.");
                float beforeSeek = ambient.time;
                itemStatus.Sample(start + 500f, false, false);
                Assert.That(ambient.time - beforeSeek, Is.InRange(0f, .11f), "A forward seek keeps particle simulation bounded.");
                itemStatus.Sample(start + energy.Buildup * .2f, false, false);
                Assert.That(ambient.particleCount, Is.Zero, "A rewind clears particles from the later pose.");
                Assert.That(ambient.time, Is.LessThan(.02f));
                itemStatus.ReactToHit();
                itemStatus.Sample(start + 1000f, false, false);
                Assert.That(ambient.particleCount, Is.GreaterThan(0));
                Assert.That(itemStatus.RemainingTurns, Is.EqualTo(3));
                Assert.That(itemStatus.ShieldHp, Is.EqualTo(100));
                itemStatus.SetStatus(2, 80, 0, 1, 120);
                itemStatus.Sample(start + 1001f, false, true);
                Assert.That(itemStatus.RemainingTurns, Is.EqualTo(2));
                Assert.That(itemStatus.ShieldHp, Is.EqualTo(80));
                itemStatus.ClearStatus();
                Assert.That(ambient.particleCount, Is.Zero);
                Assert.That(energy.Rim.enabled || energy.Aura.enabled, Is.False);
            }
            finally{Object.DestroyImmediate(host);}
        }

        [TestCase(PassiveKind.Momentum,50,100,false)]
        [TestCase(PassiveKind.Momentum,51,100,true)]
        [TestCase(PassiveKind.LastStand,35,100,false)]
        [TestCase(PassiveKind.LastStand,34,100,true)]
        [TestCase(PassiveKind.Precision,0,100,false)]
        public void PassiveIndicatorMatchesExistingStrictHpThresholds(PassiveKind passive,int hp,int maxHp,bool active)
        {Assert.That(SkillPassivePresentation.IsFunctionallyActive(passive,hp,maxHp),Is.EqualTo(active));}
    }
}
#endif

using System;
using System.Linq;
using System.Reflection;
using Aevareth.Adventure;
using Aevareth.Core;
using Aevareth.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace Aevareth.Tests.EditMode
{
    // Native layout regressions run only under the isolated validation save identity.
    public sealed class UiRefinementLayoutTests
    {
        const string Root="Assets/_Aevareth_Monster_Realm";
        Canvas canvas; RenderTexture target; Camera camera; Rect oldViewport;
        [SetUp] public void IsolatedIdentityOnly()
        {
            ValidationSession.RequireSafeStorage();
        }
        [TearDown] public void DisposeSceneAndTarget()
        {
            if(camera!=null){camera.targetTexture=null;camera.rect=oldViewport;camera.ResetAspect();}
            if(target!=null){target.Release();UnityEngine.Object.DestroyImmediate(target);}
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        }
        void Home(int width,int height)
        {
            var scene=EditorSceneManager.OpenScene(Root+"/Scenes/Home/Home.unity",OpenSceneMode.Single);
            canvas=scene.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<Canvas>(true)).First(c=>c.isRootCanvas);
            camera=canvas.worldCamera;Assert.That(camera,Is.Not.Null);oldViewport=camera.rect;
            target=new RenderTexture(width,height,24);target.Create();camera.targetTexture=target;camera.aspect=width/(float)height;
            var scaler=canvas.GetComponent<CanvasScaler>();scaler.enabled=false;
            canvas.scaleFactor=Mathf.Sqrt(width/scaler.referenceResolution.x*height/scaler.referenceResolution.y);
            Canvas.ForceUpdateCanvases();canvas.GetComponent<HomeLayout>()?.ApplyLayout();canvas.GetComponent<HomeHubScreen>()?.ApplyLayout();
            Canvas.ForceUpdateCanvases();
        }
        static T Read<T>(object value,string name) where T:class=>(T)value.GetType().GetField(name,BindingFlags.NonPublic|BindingFlags.Instance).GetValue(value);
        static Button Named(Transform root,string name)=>root.GetComponentsInChildren<Button>().Single(b=>b.name==name);
        WorldSession Session()
        {
            var result=new WorldSession();
            var monsters=Read<MonsterDefinition[]>(canvas.GetComponent<HomeScreen>(),"_monsterCatalog");
            Assert.That(result.InitializeCompanionSkills("leafkit",monsters),Is.True,result.LastError);
            result.SelectMap(AssetDatabase.LoadAssetAtPath<MapDefinition>(Root+"/Data/Adventure/Maps/verdant-reach.asset"));
            return result;
        }
        [TestCase(360,640)][TestCase(720,1280)][TestCase(1080,2400)]
        public void KnownCodexArchiveReachesItsLastSkillAndReturnsToTop(int width,int height)
        {
            Home(width,height);var codex=Read<MonsterCodexView>(canvas.GetComponent<HomeScreen>(),"_codexView");
            codex.Open(Session(),"leafkit",null);Named(codex.transform,"CodexEntry_leafkit").onClick.Invoke();codex.SetTab(true);codex.ApplyLayout();Canvas.ForceUpdateCanvases();
            Assert.That(codex.IsDetailOpen,Is.True);
            var scroll=Read<ScrollRect>(codex,"_detailScroll");var skills=Read<SkillCardPanel[]>(codex,"_skillPanels");
            Assert.That(skills.Length,Is.GreaterThanOrEqualTo(100),"The long canonical archive must be present.");
            var visibleSkills=skills.Where(skill=>skill!=null&&skill.gameObject.activeSelf).ToArray();
            Assert.That(visibleSkills.Length,Is.GreaterThan(1),"The selected monster's progression must be visible.");
            Assert.That(scroll.content.rect.height,Is.GreaterThan(scroll.viewport.rect.height));
            scroll.StopMovement();scroll.verticalNormalizedPosition=0;Canvas.ForceUpdateCanvases();
            Rect bounds=RelativeRect(scroll.viewport,scroll.content);
            Assert.That(bounds.yMin,Is.EqualTo(scroll.viewport.rect.yMin).Within(4),"Native scroll must reach its bottom.");
            Rect last=RelativeRect(scroll.viewport,(RectTransform)visibleSkills.Last().transform);
            Assert.That(last.Overlaps(scroll.viewport.rect),Is.True,"The final skill must be physically reachable through the viewport.");
            scroll.verticalNormalizedPosition=1;Canvas.ForceUpdateCanvases();
            bounds=RelativeRect(scroll.viewport,scroll.content);
            Assert.That(bounds.yMax,Is.EqualTo(scroll.viewport.rect.yMax).Within(4),"Native scroll must return to its top.");
            var equipped=Read<RectTransform>(codex,"_equippedRoot");
            Rect first=RelativeRect(scroll.viewport,equipped);
            Assert.That(first.yMax,Is.LessThanOrEqualTo(scroll.viewport.rect.yMax+2),"The first archive line must not be clipped when scrolled to the top.");
            Assert.That(first.Overlaps(scroll.viewport.rect),Is.True);
        }
        [TestCase(360,640)][TestCase(720,1280)][TestCase(1080,2400)]
        public void MonsterIdentityFitsItsCenteredHeaderWithoutOverlap(int width,int height)
        {
            Home(width,height);var codex=Read<MonsterCodexView>(canvas.GetComponent<HomeScreen>(),"_codexView");
            codex.OpenDetail(Session(),"leafkit","leafkit",null);codex.ApplyLayout();Canvas.ForceUpdateCanvases();
            var hero=Read<RectTransform>(codex,"_monsterHeroSlot");
            var shade=(RectTransform)hero.Find("Monster Identity Shade");
            var title=RelativeRect(shade,Read<Text>(codex,"_detailTitle").rectTransform);
            var metadata=RelativeRect(shade,Read<Text>(codex,"_detailElement").rectTransform);
            foreach(var bounds in new[]{title,metadata})
            {
                Assert.That(bounds.xMin,Is.GreaterThanOrEqualTo(shade.rect.xMin-2));
                Assert.That(bounds.xMax,Is.LessThanOrEqualTo(shade.rect.xMax+2));
                Assert.That(bounds.yMin,Is.GreaterThanOrEqualTo(shade.rect.yMin-2));
                Assert.That(bounds.yMax,Is.LessThanOrEqualTo(shade.rect.yMax+2));
            }
            Assert.That(title.Overlaps(metadata),Is.False);
            var frame=codex.Frame;
            var titleInFrame=RelativeRect(frame,Read<Text>(codex,"_detailTitle").rectTransform);
            var metadataInFrame=RelativeRect(frame,Read<Text>(codex,"_detailElement").rectTransform);
            var elementInFrame=RelativeRect(frame,Read<Image>(codex,"_monsterElementIcon").rectTransform);
            var closeInFrame=RelativeRect(frame,(RectTransform)Read<Button>(codex,"_detailBack").transform);
            Assert.That(titleInFrame.center.x,Is.EqualTo(frame.rect.center.x).Within(2),"The monster name is centered.");
            Assert.That(metadataInFrame.center.x,Is.EqualTo(frame.rect.center.x).Within(2),"The monster level is centered.");
            Assert.That(titleInFrame.Overlaps(elementInFrame)||metadataInFrame.Overlaps(elementInFrame),Is.False,"The element icon must not cover the identity.");
            Assert.That(titleInFrame.Overlaps(closeInFrame)||metadataInFrame.Overlaps(closeInFrame),Is.False,"The close control must not cover the identity.");
            var overview=RelativeRect(frame,(RectTransform)Read<ScrollRect>(codex,"_detailScroll").transform);
            Assert.That(overview.width,Is.GreaterThanOrEqualTo(frame.rect.width-66),"Overview uses the available portrait width.");
        }
        [TestCase(540,960)]
        [TestCase(540,1200)]
        [TestCase(660,880)]
        public void CodexMonsterFeetMeetThePaintedCircle(int width, int height)
        {
            Home(width, height);
            var codex = Read<MonsterCodexView>(canvas.GetComponent<HomeScreen>(), "_codexView");
            var session = Session();
            var sizing = MonsterStageSizing.Load();
            var art = Read<Image>(codex, "_monsterArt");
            var background = Read<Image>(codex, "_monsterHeroBackground");
            Assert.That(codex.OpenDetail(session, "leafkit", "leafkit", null), Is.True);
            for (int stage = 1; stage <= MonsterGrowth.MaxEvolutionStage; stage++)
            {
                codex.SelectForm(stage - 1);
                CheckContact(stage, .22f);
                AssertStandardPortraitSize(art, CodexReference(codex.Frame.rect.size), MonsterSizeContext.Detail, stage);
            }

            var unknown = Read<MonsterCodexIndex>(codex, "_index").Entries.First(entry => !entry.CanInspect);
            Assert.That(codex.OpenDetail(session, "leafkit", unknown.Id, null), Is.True);
            Assert.That(background.sprite, Is.SameAs(Read<Sprite>(codex, "_unknownHeroBackground")));
            CheckContact(1, .57f);

            void CheckContact(int stage, float circleY)
            {
                codex.ApplyLayout();
                Canvas.ForceUpdateCanvases();
                Assert.That(sizing.TryGetForm(art.sprite, out _, out int displayedStage), Is.True);
                Assert.That(displayedStage, Is.EqualTo(stage));
                Rect body = sizing.VisibleBounds(art.sprite, new Rect(0f, 0f, 1f, 1f));
                AssertPaintedContact(art, background, body, circleY);
                var header = Read<Text>(codex, "_detailElement").rectTransform;
                Vector2 bodyTop = Rect.NormalizedToPoint(art.rectTransform.rect, body.max);
                float headY = header.InverseTransformPoint(art.rectTransform.TransformPoint(bodyTop)).y;
                Assert.That(headY, Is.LessThan(header.rect.yMin), "The monster must clear its level and element.");
            }
        }

        [TestCase("frosthind")]
        [TestCase("divine-amethyst-colossus")]
        public void CodexFinalFormsFitTheFrameAndKeepTheirSizeAcrossTabs(string familyId)
        {
            Home(540, 960);
            var codex = Read<MonsterCodexView>(canvas.GetComponent<HomeScreen>(), "_codexView");
            var session = Session();
            typeof(WorldProgress).GetMethod("InitializeMonsterExperience", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(session.Progress, new object[] { familyId, MonsterGrowth.MaxLevel });
            Assert.That(codex.OpenDetail(session, familyId, familyId, null), Is.True);
            codex.SelectForm(2);
            codex.ApplyLayout();
            Canvas.ForceUpdateCanvases();
            var background = Read<Image>(codex, "_monsterHeroBackground");
            var art = Read<Image>(codex, "_monsterArt");
            var sizing = MonsterStageSizing.Load();
            Assert.That(sizing.TryGetForm(art.sprite, out var family, out int stage), Is.True);
            Assert.That(family.Id, Is.EqualTo(familyId));
            Assert.That(stage, Is.EqualTo(3));

            Rect visible = sizing.VisibleBounds(art.sprite, new Rect(0f, 0f, 1f, 1f));
            AssertStandardPortraitSize(art, CodexReference(codex.Frame.rect.size), MonsterSizeContext.Detail, stage);
            AssertPaintedContact(art, background, visible, .22f);
            var nameplate = Read<Text>(codex, "_detailElement").rectTransform;
            Vector3 top = art.rectTransform.TransformPoint(Rect.NormalizedToPoint(art.rectTransform.rect, visible.max));
            Assert.That(nameplate.InverseTransformPoint(top).y, Is.LessThan(nameplate.rect.yMin));
            Rect frame = codex.Frame.rect;
            Vector3 bottom = art.rectTransform.TransformPoint(Rect.NormalizedToPoint(art.rectTransform.rect, visible.min));
            Assert.That(codex.Frame.InverseTransformPoint(bottom).x, Is.GreaterThanOrEqualTo(frame.xMin));
            Assert.That(codex.Frame.InverseTransformPoint(top).x, Is.LessThanOrEqualTo(frame.xMax));
            Vector2 overviewSize = art.rectTransform.rect.size;
            var overviewSprite = art.sprite;
            codex.SetTab(true);
            codex.ApplyLayout();
            Assert.That(art.sprite, Is.SameAs(overviewSprite));
            Assert.That(Vector2.Distance(art.rectTransform.rect.size, overviewSize), Is.LessThan(.01f));
        }

        static Vector2 CodexReference(Vector2 size)
        {
            float heroHeight = Mathf.Min(size.y * .53f, 1000f);
            return MonsterStageSizing.BattleReferencePortraitMaximum(size, new Vector2(size.x * .90f, heroHeight * .86f));
        }

        [TestCase(540,960)]
        [TestCase(540,1200)]
        [TestCase(660,880)]
        public void HomePortraitGrowsOnThePaintedTerrace(int width, int height)
        {
            Home(width, height);
            var hub = canvas.GetComponent<HomeHubScreen>();
            var monster = AssetDatabase.LoadAssetAtPath<MonsterDefinition>(Root + "/Data/Adventure/Monsters/leafkit.asset");
            hub.RefreshParty(Session(), monster);
            hub.ShowHome();
            var art = Read<Image>(hub, "_hero");
            var background = Read<RectTransform>(hub, "_background").GetComponent<Image>();
            Vector2 size = Read<RectTransform>(hub, "_safeRoot").rect.size;
            Vector2 reference = MonsterStageSizing.BattleReferencePortraitMaximum(size, new Vector2(size.x * .90f, size.y * .42f));
            for (int stage = 1; stage <= MonsterGrowth.MaxEvolutionStage; stage++)
            {
                art.sprite = monster.GetFrontForStage(stage);
                hub.ApplyLayout();
                Canvas.ForceUpdateCanvases();
                Rect body = MonsterStageSizing.Load().VisibleBounds(art.sprite, new Rect(0f, 0f, 1f, 1f));
                AssertPaintedContact(art, background, body, .57f);
                AssertStandardPortraitSize(art, reference, MonsterSizeContext.Home, stage);
            }
        }

        static void AssertPaintedContact(Image art, Image background, Rect body, float circleY)
        {
            Vector2 contact = MonsterStageSizing.Load().GroundContact(art.sprite, body);
            Vector2 foot = Rect.NormalizedToPoint(art.rectTransform.rect, contact);
            Vector2 localFoot = background.rectTransform.InverseTransformPoint(art.rectTransform.TransformPoint(foot));
            var mesh = background.canvasRenderer.GetMesh();
            Assert.That(mesh, Is.Not.Null);
            Assert.That(mesh.vertexCount, Is.EqualTo(4), "The displayed painting must produce a visible quad.");
            Rect painting = Rect.MinMaxRect(mesh.bounds.min.x, mesh.bounds.min.y, mesh.bounds.max.x, mesh.bounds.max.y);
            Vector2 contactUv = Rect.PointToNormalized(painting, localFoot);
            Assert.That(contactUv.x, Is.EqualTo(.5f).Within(.01f), background.sprite.name);
            Assert.That(contactUv.y, Is.EqualTo(circleY).Within(.01f), background.sprite.name);
        }

        static void AssertStandardPortraitSize(Image art, Vector2 reference, MonsterSizeContext context, int stage)
        {
            var sizing = MonsterStageSizing.Load();
            Rect body = sizing.VisibleBounds(art.sprite, new Rect(0f, 0f, 1f, 1f));
            Vector2 prior = sizing.FitSpriteSize(art.sprite, body, reference, context);
            float ratio = art.rectTransform.rect.width / prior.x;
            Assert.That(ratio, Is.InRange(.01f, 1.001f), $"{context} Stage {stage}");
        }

        [TestCase(360,640)][TestCase(1080,2400)]
        public void MonsterGrowthControlsRemainInsideThePortraitFrame(int width,int height)
        {
            Home(width,height);var codex=Read<MonsterCodexView>(canvas.GetComponent<HomeScreen>(),"_codexView");
            codex.OpenDetail(Session(),"leafkit","leafkit",null);
            typeof(MonsterCodexView).GetMethod("ShowMonsterTab",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(codex,new object[]{2});
            codex.ApplyLayout();Canvas.ForceUpdateCanvases();
            var frame=codex.Frame;
            foreach(var button in Read<Button[]>(codex,"_monsterGrowthButtons"))
            {
                var bounds=RelativeRect(frame,(RectTransform)button.transform);
                Assert.That(frame.rect.Contains(bounds.min)&&frame.rect.Contains(bounds.max),Is.True,button.name);
                Assert.That(bounds.width,Is.GreaterThan(0));Assert.That(bounds.height,Is.GreaterThan(0));
            }
        }
        [TestCase(360,640)][TestCase(720,1280)][TestCase(1080,2400)]
        public void UnifiedShopQuantityControlsChangeStateWithoutPurchasing(int width,int height)
        {
            Home(width,height);var world=Session();int coins=world.Progress.Coins;
            var host=canvas.GetComponent<CommerceHost>();host.Preview(world,new JourneyProfile("wanderer","leafkit","Aelia",21,JourneyOnboardingStage.Complete),1);host.ApplyLayout();Canvas.ForceUpdateCanvases();
            var shop = host.InventoryView;
            var item = CommerceCatalog.Load().Items.First();
            int crystals = world.Progress.Crystals, owned = world.Progress.GetItemCount(item.Id);
            var products = shop.ListScroll.content.GetComponentsInChildren<Button>();
            Assert.That(products.Any(button => button.name.StartsWith("ShopMonster_", StringComparison.Ordinal)), Is.True);
            Assert.That(shop.GetComponentsInChildren<Button>().Any(button => button.name == "Shop Items Tab" || button.name == "Shop Monsters Tab"), Is.False);
            Named(shop.ListScroll.content, "CommerceItem_" + item.Id).onClick.Invoke();
            Canvas.ForceUpdateCanvases();
            Assert.That(shop.ActiveShopModal, Is.Not.Null);
            var increase=Named(shop.ActiveShopModal,"Increase Quantity");var decrease=Named(shop.ActiveShopModal,"Decrease Quantity");
            Assert.That(host.InventoryView.Quantity,Is.EqualTo(1));Assert.That(decrease.interactable,Is.False);
            increase.onClick.Invoke();Assert.That(host.InventoryView.Quantity,Is.EqualTo(2));
            decrease=Named(shop.ActiveShopModal,"Decrease Quantity");Assert.That(decrease.interactable,Is.True);
            decrease.onClick.Invoke();Assert.That(host.InventoryView.Quantity,Is.EqualTo(1));
            Assert.That(world.Progress.Coins,Is.EqualTo(coins),"Browsing/quantity controls cannot spend coins.");
            Assert.That(world.Progress.Crystals, Is.EqualTo(crystals));
            Assert.That(world.Progress.GetItemCount(item.Id), Is.EqualTo(owned));
            AssertPeersDoNotOverlap(shop.transform);
            host.Close();
        }
        [TestCase(360,640)][TestCase(720,1280)][TestCase(1080,2400)]
        public void EmptyInventoryShowsExplanatoryStateAndNoItemActions(int width,int height)
        {
            Home(width,height);var host=canvas.GetComponent<CommerceHost>();
            host.Preview(Session(),new JourneyProfile("wanderer","leafkit","Aelia",21,JourneyOnboardingStage.Complete),0);host.ApplyLayout();Canvas.ForceUpdateCanvases();
            Assert.That(host.InventoryView.GetComponentsInChildren<Text>().Any(t=>t.name=="Empty Inventory"&&!string.IsNullOrWhiteSpace(t.text)),Is.True);
            Assert.That(host.InventoryView.GetComponentsInChildren<Button>().Any(b=>b.name.StartsWith("CommerceItem_")),Is.False);
            Assert.That(host.InventoryView.ListScroll.viewport.rect.height,Is.GreaterThan(0));
            AssertPeersDoNotOverlap(host.InventoryView.transform);host.Close();
        }
        [TestCase(360,640)][TestCase(720,1280)][TestCase(1080,2400)]
        public void ProfileKeepsSavedCharacterFirstBondAndTextInSeparateRegions(int width,int height)
        {
            Home(width,height);var host=canvas.GetComponent<CommerceHost>();
            host.Preview(Session(),new JourneyProfile("wanderer","leafkit","Alexandria Moonwhisper",21,JourneyOnboardingStage.Complete),3);
            host.ApplyLayout();Canvas.ForceUpdateCanvases();
            var face=host.GetComponentsInChildren<RectTransform>().Single(r=>r.name=="Saved Identity");
            var character=host.GetComponentsInChildren<RectTransform>().Single(r=>r.name=="Saved Character");
            var first=host.GetComponentsInChildren<RectTransform>().Single(r=>r.name=="Permanent First Bond");
            Rect characterRect=RelativeRect(face,character),firstRect=RelativeRect(face,first);
            Assert.That(characterRect.Overlaps(firstRect),Is.False,"Character and starter must occupy independent rows.");
            var slot=host.GetComponentsInChildren<RectTransform>().Single(r=>r.name=="Adventurer Portrait Slot");
            var avatar=host.GetComponentsInChildren<RectTransform>().Single(r=>r.name=="Circular Adventurer Frame");
            Rect avatarRect=RelativeRect(slot,avatar);
            Assert.That(avatarRect.xMin,Is.GreaterThanOrEqualTo(slot.rect.xMin-1));
            Assert.That(avatarRect.xMax,Is.LessThanOrEqualTo(slot.rect.xMax+1));
            Assert.That(avatarRect.yMin,Is.GreaterThanOrEqualTo(slot.rect.yMin-1));
            Assert.That(avatarRect.yMax,Is.LessThanOrEqualTo(slot.rect.yMax+1));
            var name=host.GetComponentsInChildren<Text>().Single(t=>t.name=="Saved Name");
            Assert.That(name.text,Is.EqualTo("Alexandria Moonwhisper"));
            Assert.That(RelativeRect(character,name.rectTransform).Overlaps(RelativeRect(character,slot)),Is.False);
            Assert.That(host.GetComponentsInChildren<Button>().Count(b=>b.name=="Close Identity"),Is.EqualTo(1));
            Assert.That(host.GetComponentsInChildren<Button>().Any(b=>b.name=="Close Commerce"),Is.False);
            host.Close();
        }
        [TestCase(360,640)][TestCase(720,1280)][TestCase(1080,2400)]
        public void JournalTabsRemainDistinctAndLockedPostgameExplainsItsGate(int width,int height)
        {
            Home(width,height);var host=new GameObject("Validation Journal",typeof(RectTransform));host.transform.SetParent(canvas.transform,false);
            PortraitResponsiveLayout.Stretch((RectTransform)host.transform);
            var journal=host.AddComponent<AdventureJournalView>();
            journal.Open(Session(),RealmAdventureCatalog.Load(),CommerceCatalog.Load(),"leafkit",Read<MonsterDefinition[]>(canvas.GetComponent<HomeScreen>(),"_monsterCatalog"),null,null,null,true,null,null);
            host.GetComponent<RealmPanel>().ApplyLayout();
            Canvas.ForceUpdateCanvases();
            var story=Named(host.transform,"Journal Quest Tab");var side=Named(host.transform,"Journal Side Quest Tab");var post=Named(host.transform,"Journal Challenge Tab");
            Assert.That(story.gameObject.activeInHierarchy&&side.gameObject.activeInHierarchy&&post.gameObject.activeInHierarchy,Is.True);
            AssertPeersDoNotOverlap(host.transform);post.onClick.Invoke();Canvas.ForceUpdateCanvases();
            Assert.That(host.GetComponentsInChildren<Text>().Any(t=>t.name=="Postgame Gate Detail"&&t.text.Length>40),Is.True);
            Assert.That(host.GetComponentsInChildren<Button>().Any(b=>b.name.StartsWith("BeginChallenge_")),Is.False);
            journal.Close();
        }
        static void AssertPeersDoNotOverlap(Transform root)
        {
            foreach(var group in root.GetComponentsInChildren<Button>().Where(b=>b.gameObject.activeInHierarchy).GroupBy(b=>b.transform.parent))
            {
                var peers=group.ToArray();for(int a=0;a<peers.Length;a++)for(int b=a+1;b<peers.Length;b++)
                {
                    Rect left=RelativeRect((RectTransform)group.Key,(RectTransform)peers[a].transform),right=RelativeRect((RectTransform)group.Key,(RectTransform)peers[b].transform);
                    float overlapX=Mathf.Min(left.xMax,right.xMax)-Mathf.Max(left.xMin,right.xMin),overlapY=Mathf.Min(left.yMax,right.yMax)-Mathf.Max(left.yMin,right.yMin);
                    Assert.That(overlapX<=2||overlapY<=2,Is.True,"Distinct peer actions overlap: "+peers[a].name+" / "+peers[b].name);
                }
            }
        }
        static Rect RelativeRect(RectTransform parent,RectTransform child)
        {
            var corners=new Vector3[4];child.GetWorldCorners(corners);var points=corners.Select(p=>(Vector2)parent.InverseTransformPoint(p)).ToArray();
            return Rect.MinMaxRect(points.Min(p=>p.x),points.Min(p=>p.y),points.Max(p=>p.x),points.Max(p=>p.y));
        }
    }
}

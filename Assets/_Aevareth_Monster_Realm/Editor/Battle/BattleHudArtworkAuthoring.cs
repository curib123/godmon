using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using Aevareth.Core;
using Aevareth.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Aevareth.Editor
{
    /// <summary>Applies the dedicated battle artwork to the existing saved controls.</summary>
    public static class BattleHudArtworkAuthoring
    {
        private const string ScenePath = "Assets/_Aevareth_Monster_Realm/Scenes/Battle/Battle.unity";
        private const string ArtPath = "Assets/_Aevareth_Monster_Realm/Art/UI/Battle/";
        private static readonly Vector4 SkillTitleRegion = new Vector4(.30f, .53f, .94f, .85f);
        private static readonly Vector4 SkillRoleRegion = new Vector4(.30f, .29f, .76f, .53f);
        private static readonly Vector4 SkillUsesRegion = new Vector4(.77f, .29f, .965f, .53f);
        private static readonly Vector4 SkillStateRegion = new Vector4(.30f, .065f, .96f, .29f);

        [MenuItem("Tools/Aevareth/Project/Author Battle Skill Text")]
        public static void AuthorBattleSkillTitleSpace()
        {
            if (!Application.isBatchMode || !JourneySavePaths.IsTestSession)
                throw new InvalidOperationException("Use a closed batch Editor with AEVARETH_TEST_SESSION.");
            PlatformerWorldSceneAuthoring.RequireIdleCleanScenes();
            string original = File.ReadAllText(ScenePath);
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var cards = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<BattleSkillCardView>(true)).ToArray();
            if (cards.Length != 4) throw new InvalidOperationException("Expected four saved battle skill cards.");
            var savedLabels = new HashSet<string>();
            foreach (var card in cards)
            {
                var panel = new SerializedObject(card.GetComponent<SkillCardPanel>());
                AuthorLabel("_title", SkillTitleRegion, 22, 34);
                AuthorLabel("_role", SkillRoleRegion, 24, 30);
                AuthorLabel("_uses", SkillUsesRegion, 27, 32);
                AuthorLabel("_state", SkillStateRegion, 23, 28);

                void AuthorLabel(string field, Vector4 region, int minSize, int size)
                {
                    var label = (Text)panel.FindProperty(field).objectReferenceValue;
                    ApplySkillLabel(label, region, minSize, size);
                    savedLabels.Add(GlobalObjectId.GetGlobalObjectIdSlow(label).targetObjectId.ToString());
                    savedLabels.Add(GlobalObjectId.GetGlobalObjectIdSlow(label.rectTransform).targetObjectId.ToString());
                }
            }
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Could not save the battle skill text.");
            BattleGroundPerspectiveAuthoring.MergeLayerBlocks(original, savedLabels, new HashSet<string>());
        }

        private static void ApplySkillLabel(Text label, Vector4 region, int minSize, int size)
        {
            CommerceUi.Region(label.rectTransform, region.x, region.y, region.z, region.w);
            label.fontSize = label.resizeTextMaxSize = size;
            label.resizeTextMinSize = minSize;
        }

        internal static void ConfigureCommandDeck(BattleStageLayout stage, HashSet<string> savedObjects)
        {
            var deckArt = LoadArt("battle_command_deck");
            var plate = LoadArt("battle_command_plate");
            var utilityPlate = LoadArt("battle_utility_plate");
            var content = stage.transform.Find("Portrait Content");
            var deck = content.Find("Battle Control Shade").GetComponent<Image>();
            var cream = new Color(.97f, .91f, .78f);
            var muted = new Color(.74f, .80f, .76f);

            deck.gameObject.SetActive(true);
            Surface(deck, deckArt, Image.Type.Simple);
            deck.raycastTarget = false;
            CommerceUi.Region(deck.rectTransform, 0f, 0f, 1f, .25f);
            Save(deck.gameObject);
            Save(deck.rectTransform);
            stage.AuthorCommandLayout();
            Save(content.Find("Battle Skill Panel"));

            foreach (string action in new[] { "BattleItemsButton", "BattleSwitchButton", "BattleRetreatButton" })
            {
                var button = content.Find(action).GetComponent<Button>();
                ButtonFace(button, utilityPlate, Image.Type.Simple);
                Save(button.transform);
                var art = button.transform.Find("Action Artwork").GetComponent<Image>();
                CommerceUi.Region(art.rectTransform, .17f, .17f, .83f, .83f);
                Save(art.rectTransform);
            }

            var cards = content.GetComponentsInChildren<BattleSkillCardView>(true);
            if (cards.Length != 4) throw new InvalidOperationException("Expected four saved battle skill cards.");
            foreach (var card in cards)
            {
                var button = card.GetComponent<Button>();
                var face = ButtonFace(button, plate, Image.Type.Sliced);
                Save(button.transform);
                var panel = card.GetComponent<SkillCardPanel>();
                var data = new SerializedObject(panel);
                data.FindProperty("_referenceFace").objectReferenceValue = face;
                data.FindProperty("_referenceFaceBaseColor").colorValue = Color.white;
                data.FindProperty("_neutralFace").objectReferenceValue = plate;
                var faces = data.FindProperty("_elementFaces");
                for (int i = 0; i < faces.arraySize; i++) faces.GetArrayElementAtIndex(i).objectReferenceValue = plate;
                data.FindProperty("_availableStateColor").colorValue = cream;
                data.FindProperty("_lockedStateColor").colorValue = muted;
                data.FindProperty("_depletedStateColor").colorValue = new Color(.99f, .72f, .59f);
                data.ApplyModifiedPropertiesWithoutUndo();
                Save(panel);

                CardLabel("_title", Color.white, SkillTitleRegion, 22, 34);
                CardLabel("_role", muted, SkillRoleRegion, 24, 30);
                CardLabel("_uses", Color.white, SkillUsesRegion, 27, 32);
                CardLabel("_state", cream, SkillStateRegion, 23, 28);

                var accent = card.transform.Find("Element Accent").GetComponent<Image>();
                accent.gameObject.SetActive(true);
                accent.enabled = false;
                accent.raycastTarget = false;
                CommerceUi.Region(accent.rectTransform, .026f, .28f, .034f, .72f);
                Save(accent.gameObject);
                Save(accent);
                Save(accent.rectTransform);

                void CardLabel(string field, Color color, Vector4 region, int minSize, int size)
                {
                    var label = (Text)data.FindProperty(field).objectReferenceValue;
                    ApplySkillLabel(label, region, minSize, size);
                    label.color = color;
                    Save(label);
                    Save(label.rectTransform);
                    foreach (var shadow in label.GetComponents<Shadow>())
                    {
                        shadow.enabled = false;
                        Save(shadow);
                    }
                }
            }

            var healthPanels = content.GetComponentsInChildren<MonsterHealthPanel>(true)
                .Where(panel => panel.transform.parent == content).ToArray();
            if (healthPanels.Length != 2) throw new InvalidOperationException("Expected two saved monster health plates.");
            foreach (var health in healthPanels)
            {
                var plaque = health.transform.Find("Home HP Plaque").GetComponent<Image>();
                Surface(plaque, plate, Image.Type.Sliced, save: false);
                HealthRegion(plaque.rectTransform, 0f, 0f, 1f, 1f);
                PrefabUtility.RecordPrefabInstancePropertyModifications(plaque);
                PrefabUtility.RecordPrefabInstancePropertyModifications(health.transform);

                var layout = new SerializedObject(health);
                layout.FindProperty("_useAuthoredElementIcon").boolValue = true;
                layout.ApplyModifiedPropertiesWithoutUndo();
                HealthRegion(health.NameLabel.rectTransform, .18f, .50f, .955f, .94f);
                HealthRegion(health.LevelLabel.rectTransform, .18f, .13f, .32f, .44f);
                HealthRegion((RectTransform)health.HealthFill.transform.parent, .335f, .175f, .744f, .395f);
                HealthRegion(health.HealthLabel.rectTransform, .766f, .13f, .955f, .44f);
                health.NameLabel.alignment = TextAnchor.MiddleLeft;
                health.LevelLabel.alignment = TextAnchor.MiddleLeft;
                health.HealthLabel.alignment = TextAnchor.MiddleRight;

                var panelSize = ((RectTransform)health.transform).rect.size;
                var badge = health.ElementIcon.rectTransform;
                badge.anchorMin = badge.anchorMax = new Vector2(0f, .5f);
                badge.pivot = new Vector2(.5f, .5f);
                badge.anchoredPosition = new Vector2(-.09f * panelSize.x, -.22f * panelSize.y);
                badge.sizeDelta = Vector2.one * (.63f * panelSize.y);
                PrefabUtility.RecordPrefabInstancePropertyModifications(badge);
                foreach (var label in new[] { health.NameLabel, health.LevelLabel, health.HealthLabel })
                {
                    label.color = cream;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(label);
                }
                string instance = GlobalObjectId.GetGlobalObjectIdSlow(health).targetPrefabId.ToString();
                if (instance == "0") throw new InvalidOperationException("The battle health plate must be an instance of the shared prefab.");
                savedObjects.Add(instance);
            }

            void HealthRegion(RectTransform rect, float left, float bottom, float right, float top)
            {
                CommerceUi.Region(rect, left, bottom, right, top);
                PrefabUtility.RecordPrefabInstancePropertyModifications(rect);
            }

            Image ButtonFace(Button button, Sprite sprite, Image.Type type)
            {
                var face = button.GetComponent<Image>();
                Surface(face, sprite, type);
                button.targetGraphic = face;
                button.transition = Selectable.Transition.ColorTint;
                var colors = button.colors;
                colors.normalColor = Color.white;
                colors.highlightedColor = colors.selectedColor = new Color(1f, .92f, .78f);
                colors.pressedColor = new Color(.74f, .70f, .64f);
                colors.disabledColor = new Color(.52f, .56f, .56f);
                colors.colorMultiplier = 1.25f;
                button.colors = colors;
                Save(button);
                return face;
            }

            void Surface(Image image, Sprite sprite, Image.Type type, bool save = true)
            {
                image.sprite = sprite;
                image.overrideSprite = null;
                image.type = type;
                image.preserveAspect = false;
                image.pixelsPerUnitMultiplier = 1f;
                image.color = Color.white;
                image.enabled = true;
                if (save) Save(image);
            }

            void Save(UnityEngine.Object item)
            {
                EditorUtility.SetDirty(item);
                savedObjects.Add(GlobalObjectId.GetGlobalObjectIdSlow(item).targetObjectId.ToString());
            }
        }

        private static Sprite LoadArt(string name)
        {
            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(ArtPath + name + ".png");
            if (sprite == null) throw new FileNotFoundException("Missing Battle World artwork: " + name);
            return sprite;
        }

        [MenuItem("Tools/Aevareth/Project/Author Battle Retreat Confirmation")]
        public static void AuthorRetreatConfirmation()
        {
            PlatformerWorldSceneAuthoring.RequireIdleCleanScenes();
            var scene = SceneManager.GetSceneByPath(ScenePath);
            bool opened = !scene.IsValid() || !scene.isLoaded;
            if (opened) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
            try
            {
                var screen = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<BattleScreen>(true)).Single();
                var canvas = screen.GetComponent<Canvas>();
                var content = canvas.transform.Find("Portrait Content");
                var theme = CommerceUiTheme.Load();
                if (canvas == null || content == null || theme == null || content.Find("Player Health Panel") == null)
                    throw new InvalidOperationException("Battle canvas, health panel, or theme is missing.");
                if (canvas.transform.Find("Battle Retreat Confirmation") != null)
                    throw new InvalidOperationException("Retreat confirmation already exists; edit the saved controls in the Inspector.");
                var overlay = CommerceUi.Rect("Battle Retreat Confirmation", canvas.transform).gameObject.AddComponent<Image>();
                overlay.color = new Color(.01f, .025f, .035f, .72f);
                overlay.raycastTarget = true;
                var card = CommerceUi.Surface("Retreat Confirmation Card", overlay.transform, theme, .08f, .5f, .92f, .5f);
                card.rectTransform.sizeDelta = new Vector2(0f, 340f);
                CommerceUi.Text("Retreat Question", card.transform, "Are you sure you want to retreat?", theme, .08f, .48f, .92f, .9f, 42, true);
                var yes = CommerceUi.Button("Battle Retreat Yes", card.transform, "Yes", theme, .08f, .10f, .47f, .40f, null);
                var no = CommerceUi.Button("Battle Retreat No", card.transform, "No", theme, .53f, .10f, .92f, .40f, null);
                overlay.transform.SetAsLastSibling();
                overlay.gameObject.SetActive(false);
                var data = new SerializedObject(screen);
                data.FindProperty("_retreatConfirmation").objectReferenceValue = overlay.gameObject;
                data.FindProperty("_retreatYes").objectReferenceValue = yes;
                data.FindProperty("_retreatNo").objectReferenceValue = no;
                data.ApplyModifiedPropertiesWithoutUndo();
                var layout = new SerializedObject(screen.GetComponent<BattleStageLayout>());
                layout.FindProperty("_playerHealthY").floatValue = 505f;
                layout.FindProperty("_playerHealthCenterOffset").floatValue = -80f;
                layout.FindProperty("_playerHealthWidth").floatValue = 560f;
                layout.FindProperty("_itemOffset").floatValue = -450f;
                layout.FindProperty("_retreatOffset").floatValue = 310f;
                layout.FindProperty("_switchOffset").floatValue = 450f;
                layout.ApplyModifiedPropertiesWithoutUndo();
                screen.GetComponent<BattleStageLayout>().RefreshItemDrawerLayout();
                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Could not save the battle scene.");
            }
            finally { if (opened && scene.IsValid() && scene.isLoaded) EditorSceneManager.CloseScene(scene, true); }
        }

        [MenuItem("Tools/Aevareth/Project/Author Battle Result Modal")]
        public static void AuthorResultModal()
        {
            PlatformerWorldSceneAuthoring.RequireIdleCleanScenes();
            var scene = SceneManager.GetSceneByPath(ScenePath);
            bool opened = !scene.IsValid() || !scene.isLoaded;
            if (opened) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
            try
            {
                var screen = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<BattleScreen>(true)).Single();
                ConfigureResultModal(screen);
                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Could not save the battle scene.");
            }
            finally { if (opened && scene.IsValid() && scene.isLoaded) EditorSceneManager.CloseScene(scene, true); }
        }

        internal static void ConfigureResultModal(BattleScreen screen)
        {
            var data = new SerializedObject(screen);
            var root = data.FindProperty("_resultPanel").objectReferenceValue as GameObject;
            var back = data.FindProperty("_returnButton").objectReferenceValue as Button;
            var description = data.FindProperty("_resultDescription").objectReferenceValue as Text;
            var theme = CommerceUiTheme.Load();
            string iconRoot = "Assets/_Aevareth_Monster_Realm/Art/UI/Generated/Icons/";
            var plus = AssetDatabase.LoadAssetAtPath<Sprite>(iconRoot + "Stats/stat_plus.png");
            var icons = new[] { "Stats/stat_attack.png", "Stats/stat_defense.png", "Stats/stat_hp.png", "States/state_target.png" }
                .Select(path => AssetDatabase.LoadAssetAtPath<Sprite>(iconRoot + path)).ToArray();
            if (root == null || back == null || description == null || theme == null || theme.Paper == null ||
                theme.Border == null || theme.Primary == null || theme.Circle == null ||
                plus == null || icons.Any(icon => icon == null))
                throw new InvalidOperationException("The result controls or existing artwork are incomplete.");
            if (root.transform.Find("Battle Result Card") != null)
                throw new InvalidOperationException("The battle result card already exists; edit the authored card in the Inspector.");
            var overlay = root.GetComponent<Image>();
            if (overlay == null) overlay = root.AddComponent<Image>();
            overlay.sprite = null; overlay.color = new Color(.01f, .025f, .035f, .62f); overlay.raycastTarget = true;
            var progressionBackdrop = CommerceUi.Surface("Battle Progression Backdrop", root.transform, theme);
            AdventureUiBuilder.Place(progressionBackdrop.rectTransform, 540f, 960f, 950f, 1650f);
            progressionBackdrop.rectTransform.localScale = Vector3.one * (1016f / 1080f);
            progressionBackdrop.transform.SetAsFirstSibling();
            progressionBackdrop.gameObject.SetActive(false);
            var card = CommerceUi.Surface("Battle Result Card", root.transform, theme);
            AdventureUiBuilder.Place(card.rectTransform, 540f, 960f, 950f, 1650f);
            card.rectTransform.localScale = Vector3.one * (1016f / 1080f);
            card.raycastTarget = true;
            var title = CommerceUi.Art("Result Title Artwork", card.transform, null, .07f, .87f, .93f, .98f);
            var fallback = CommerceUi.Text("Result Fallback Title", card.transform, "A SAFE RETREAT", theme, .07f, .87f, .93f, .98f, 64, true);
            title.gameObject.SetActive(false);
            var viewport = CommerceUi.Rect("Result Portrait Viewport", card.transform, .07f, .60f, .93f, .86f);
            var sceneArt = CommerceUi.Art("Result Portrait Background", viewport, GildedArtBuilder.Sprite("TerraceCard"), 0f, 0f, 1f, 1f);
            sceneArt.preserveAspect = false; sceneArt.color = new Color(1f, 1f, 1f, .12f);
            var monster = CommerceUi.Art("Result Monster Art", viewport, null, 0f, 0f, 1f, 1f);
            monster.preserveAspect = true;
            var name = CommerceUi.Text("Result Monster Name", card.transform, string.Empty, theme, .07f, .55f, .93f, .61f, 48, true);
            var statPanel = CommerceUi.Surface("Result Stat Panel", card.transform, theme, .05f, .15f, .95f, .54f);
            statPanel.raycastTarget = false;
            var pointsHeading = CommerceUi.Text("Result Points Heading", statPanel.transform, "AVAILABLE POINTS", theme, .06f, .81f, .73f, .99f, 40, true);
            pointsHeading.alignment = TextAnchor.MiddleLeft;
            var points = CommerceUi.Text("Result Available Points", statPanel.transform, "0", theme, .75f, .81f, .94f, .99f, 42, true);
            string[] names = { "Offence", "Defence", "HP", "Critical" };
            var values = new Text[4]; var buttons = new Button[4];
            for (int i = 0; i < names.Length; i++)
            {
                float top = .81f - .20f * i, bottom = top - .20f;
                var row = CommerceUi.Rect("Result Stat " + names[i], statPanel.transform, .025f, bottom, .975f, top);
                var disc = CommerceUi.Art("Result Stat Disc", row, theme.Circle, .02f, .08f, .17f, .92f);
                disc.color = CommerceUi.Ink;
                CommerceUi.Art("Result Stat Icon", disc.transform, icons[i], .18f, .18f, .82f, .82f);
                var label = CommerceUi.Text("Result Stat Label", row, names[i].ToUpperInvariant(), theme, .19f, 0f, .59f, 1f, 40, true);
                label.alignment = TextAnchor.MiddleLeft;
                values[i] = CommerceUi.Text("Result Stat Value " + names[i], row, "0", theme, .61f, 0f, .76f, 1f, 42, true);
                var hit = CommerceUi.Rect("Result Add " + names[i], row, .80f, .03f, .98f, .97f).gameObject.AddComponent<Image>();
                hit.color = Color.clear; hit.raycastTarget = true;
                buttons[i] = hit.gameObject.AddComponent<Button>();
                var icon = CommerceUi.Art("Result Plus Icon", hit.transform, plus, .05f, .05f, .95f, .95f);
                buttons[i].targetGraphic = icon; buttons[i].transition = Selectable.Transition.ColorTint;
                var colors = buttons[i].colors; colors.disabledColor = new Color(.6f, .6f, .6f, .35f);
                colors.highlightedColor = colors.selectedColor = new Color(.85f, .76f, .5f); buttons[i].colors = colors;
            }
            description.transform.SetParent(card.transform, false);
            CommerceUi.Region(description.rectTransform, .07f, .525f, .93f, .555f);
            GildedArtBuilder.Format(description, 25, false); description.gameObject.SetActive(false);
            back.transform.SetParent(card.transform, false);
            CommerceUi.Region((RectTransform)back.transform, .05f, .025f, .95f, .135f);
            GildedArtBuilder.Primary(back, "CONTINUE");
            var backLabel = back.GetComponentInChildren<Text>(true);
            if (backLabel != null) GildedArtBuilder.Format(backLabel, 50, true, new Color(.96f, .89f, .68f));
            card.gameObject.SetActive(false);
            data.FindProperty("_resultCard").objectReferenceValue = card.gameObject;
            data.FindProperty("_resultProgressionBackdrop").objectReferenceValue = progressionBackdrop.gameObject;
            data.FindProperty("_resultTitleArtwork").objectReferenceValue = title;
            data.FindProperty("_resultFallbackTitle").objectReferenceValue = fallback;
            data.FindProperty("_resultArtViewport").objectReferenceValue = viewport;
            data.FindProperty("_resultMonsterArt").objectReferenceValue = monster;
            data.FindProperty("_resultArtTheme").objectReferenceValue = theme;
            data.FindProperty("_resultMonsterName").objectReferenceValue = name;
            data.FindProperty("_resultPoints").objectReferenceValue = points;
            var valueData = data.FindProperty("_resultStatValues"); var buttonData = data.FindProperty("_resultStatButtons");
            valueData.arraySize = values.Length; buttonData.arraySize = buttons.Length;
            for (int i = 0; i < values.Length; i++)
            { valueData.GetArrayElementAtIndex(i).objectReferenceValue = values[i]; buttonData.GetArrayElementAtIndex(i).objectReferenceValue = buttons[i]; }
            data.ApplyModifiedPropertiesWithoutUndo();
            ConfigureResultExperience(screen);
            ConfigureCaptureResult(screen);
        }

        [MenuItem("Tools/Aevareth/Project/Author Wild Capture Result")]
        public static void AuthorCaptureResult()
        {
            PlatformerWorldSceneAuthoring.RequireIdleCleanScenes();
            var scene = SceneManager.GetSceneByPath(ScenePath);
            bool opened = !scene.IsValid() || !scene.isLoaded;
            if (opened) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
            try
            {
                var screen = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<BattleScreen>(true)).Single();
                ConfigureCaptureResult(screen);
                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Could not save the battle scene.");
            }
            finally { if (opened && scene.IsValid() && scene.isLoaded) EditorSceneManager.CloseScene(scene, true); }
        }

        [MenuItem("Tools/Aevareth/Project/Clear Wild Capture Heading")]
        public static void ClearCaptureHeading()
        {
            PlatformerWorldSceneAuthoring.RequireIdleCleanScenes();
            var scene = SceneManager.GetSceneByPath(ScenePath);
            bool opened = !scene.IsValid() || !scene.isLoaded;
            if (opened) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
            try
            {
                var screen = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<BattleScreen>(true)).Single();
                var data = new SerializedObject(screen);
                var card = data.FindProperty("_captureResultCard").objectReferenceValue as GameObject;
                var title = card != null ? card.transform.Find("Capture Result Title")?.GetComponent<Text>() : null;
                var background = data.FindProperty("_captureResultBackground").objectReferenceValue as Image;
                if (title == null || background == null || background.transform.parent != card.transform)
                    throw new InvalidOperationException("The authored capture heading or background is missing.");
                title.text = string.Empty;
                var top = background.rectTransform.anchorMax;
                top.y = .955f;
                background.rectTransform.anchorMax = top;
                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Could not save the battle scene.");
            }
            finally { if (opened && scene.IsValid() && scene.isLoaded) EditorSceneManager.CloseScene(scene, true); }
        }

        private static void ConfigureCaptureResult(BattleScreen screen)
        {
            var data = new SerializedObject(screen);
            var root = data.FindProperty("_resultPanel").objectReferenceValue as GameObject;
            var theme = data.FindProperty("_resultArtTheme").objectReferenceValue as CommerceUiTheme;
            string bars = "Assets/_Aevareth_Monster_Realm/Art/UI/Generated/Bars/";
            var trackSprite = AssetDatabase.LoadAssetAtPath<Sprite>(bars + "progress_track.png");
            var fillSprite = AssetDatabase.LoadAssetAtPath<Sprite>(bars + "progress_fill.png");
            if (root == null || theme == null || theme.Paper == null || theme.Border == null ||
                theme.Elements == null || theme.Elements.Length < Aevareth.Adventure.Elements.All.Count || theme.Elements.Take(Aevareth.Adventure.Elements.All.Count).Any(sprite => sprite == null) ||
                trackSprite == null || fillSprite == null)
                throw new InvalidOperationException("The result panel or existing capture artwork is incomplete.");
            if (root.transform.Find("Battle Capture Result Card") != null)
                throw new InvalidOperationException("The capture result card already exists; edit the authored card in the Inspector.");

            var card = CommerceUi.Surface("Battle Capture Result Card", root.transform, theme);
            AdventureUiBuilder.Place(card.rectTransform, 540f, 960f, 930f, 1450f);
            card.rectTransform.localScale = Vector3.one * (1016f / 1080f);
            card.raycastTarget = true;
            var title = CommerceUi.Text("Capture Result Title", card.transform, string.Empty, theme, .05f, .88f, .95f, .985f, 68, true);
            title.color = new Color(.56f, .36f, .12f);
            var background = CommerceUi.Art("Capture Result Background", card.transform, theme.Background(0), .035f, .46f, .965f, .955f);
            background.preserveAspect = false;
            var monster = CommerceUi.Art("Capture Result Monster Art", background.transform, null, 0f, 0f, 1f, 1f);
            var name = CommerceUi.Text("Capture Result Monster Name", card.transform, string.Empty, theme, .05f, .405f, .95f, .46f, 62, true);
            CommerceUi.Text("Capture Result Message", card.transform, "Joined your collection.", theme, .05f, .355f, .95f, .41f, 42);
            var prism = CommerceUi.Art("Capture Result Prism", card.transform, null, .20f, .195f, .36f, .345f);
            var prismName = CommerceUi.Text("Capture Result Prism Name", card.transform, string.Empty, theme, .37f, .205f, .88f, .34f, 40, true);
            prismName.alignment = TextAnchor.MiddleLeft;
            CommerceUi.Text("Capture Return Message", card.transform, "Returning to exploration...", theme, .06f, .10f, .94f, .16f, 37);
            var track = CommerceUi.Art("Capture Return Track", card.transform, trackSprite, .17f, .055f, .83f, .085f);
            track.preserveAspect = false;
            var fill = CommerceUi.Art("Capture Return Fill", track.transform, fillSprite, 0f, 0f, 1f, 1f);
            fill.preserveAspect = false; fill.color = new Color(.27f, .74f, .72f);
            card.gameObject.SetActive(false);
            data.FindProperty("_captureResultCard").objectReferenceValue = card.gameObject;
            data.FindProperty("_captureResultBackground").objectReferenceValue = background;
            data.FindProperty("_captureResultArtViewport").objectReferenceValue = background.rectTransform;
            data.FindProperty("_captureResultMonster").objectReferenceValue = monster;
            data.FindProperty("_captureResultPrism").objectReferenceValue = prism;
            data.FindProperty("_captureResultMonsterName").objectReferenceValue = name;
            data.FindProperty("_captureResultPrismName").objectReferenceValue = prismName;
            data.FindProperty("_captureReturnFill").objectReferenceValue = fill.rectTransform;
            data.ApplyModifiedPropertiesWithoutUndo();
        }

        [MenuItem("Tools/Aevareth/Project/Author Battle Result Experience")]
        public static void AuthorResultExperience()
        {
            PlatformerWorldSceneAuthoring.RequireIdleCleanScenes();
            var scene = SceneManager.GetSceneByPath(ScenePath);
            bool opened = !scene.IsValid() || !scene.isLoaded;
            if (opened) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
            try
            {
                var screen = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<BattleScreen>(true)).Single();
                ConfigureResultExperience(screen);
                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Could not save the battle scene.");
            }
            finally { if (opened && scene.IsValid() && scene.isLoaded) EditorSceneManager.CloseScene(scene, true); }
        }

        private static void ConfigureResultExperience(BattleScreen screen)
        {
            var data = new SerializedObject(screen);
            var card = (data.FindProperty("_resultCard").objectReferenceValue as GameObject)?.transform;
            var viewport = data.FindProperty("_resultArtViewport").objectReferenceValue as RectTransform;
            var name = data.FindProperty("_resultMonsterName").objectReferenceValue as Text;
            var description = data.FindProperty("_resultDescription").objectReferenceValue as Text;
            var progression = data.FindProperty("_progressionController").objectReferenceValue as ProgressionSequenceController;
            var theme = CommerceUiTheme.Load();
            string bars = "Assets/_Aevareth_Monster_Realm/Art/UI/Generated/Bars/";
            var trackSprite = AssetDatabase.LoadAssetAtPath<Sprite>(bars + "progress_track.png");
            var fillSprite = AssetDatabase.LoadAssetAtPath<Sprite>(bars + "progress_fill.png");
            var stats = card != null ? card.Find("Result Stat Panel") as RectTransform : null;
            if (card == null || viewport == null || name == null || description == null || progression == null ||
                theme == null || trackSprite == null || fillSprite == null || stats == null)
                throw new InvalidOperationException("The existing result card or experience artwork is incomplete.");
            if (card.Find("Result Experience") != null || viewport.Find("Result Evolution Art") != null)
                throw new InvalidOperationException("Result experience already exists; edit its authored controls in the Inspector.");

            CommerceUi.Region(viewport, .07f, .64f, .93f, .86f);
            CommerceUi.Region(name.rectTransform, .07f, .59f, .93f, .64f);
            CommerceUi.Region(stats, .05f, .15f, .95f, .52f);
            CommerceUi.Region(description.rectTransform, .07f, .515f, .93f, .54f);
            var evolutionArt = CommerceUi.Art("Result Evolution Art", viewport, null, 0f, 0f, 1f, 1f);
            evolutionArt.preserveAspect = true; evolutionArt.enabled = false; evolutionArt.raycastTarget = false;
            var cue = CommerceUi.Text("Result Progression Cue", viewport, string.Empty, theme, .02f, .78f, .98f, .98f, 42, true);
            cue.color = new Color(.97f, .83f, .43f); cue.raycastTarget = false;
            var experience = CommerceUi.Rect("Result Experience", card, .10f, .535f, .90f, .59f);
            var current = CommerceUi.Text("Result Current Level", experience, "1", theme, 0f, 0f, .14f, 1f, 38, true);
            var next = CommerceUi.Text("Result Next Level", experience, "2", theme, .86f, 0f, 1f, 1f, 38, true);
            var track = CommerceUi.Art("Result Experience Track", experience, trackSprite, .15f, .23f, .85f, .77f);
            track.preserveAspect = false; track.raycastTarget = false;
            var fill = CommerceUi.Art("Result Experience Fill", track.transform, fillSprite, .025f, .15f, .975f, .85f);
            fill.preserveAspect = false; fill.raycastTarget = false;
            fill.color = new Color(.27f, .74f, .72f);
            // The fill's normalized anchor is the progress value; its parent supplies the inset.
            CommerceUi.Region(fill.rectTransform, 0f, 0f, 1f, 1f);
            var group = progression.GetComponent<CanvasGroup>();
            if (group == null) group = progression.gameObject.AddComponent<CanvasGroup>();
            var progressionData = new SerializedObject(progression);
            progressionData.FindProperty("_evolutionTransitionSeconds").floatValue = 4f;
            progressionData.ApplyModifiedPropertiesWithoutUndo();
            data.FindProperty("_resultEvolutionArt").objectReferenceValue = evolutionArt;
            data.FindProperty("_resultProgressionCue").objectReferenceValue = cue;
            data.FindProperty("_resultCurrentLevel").objectReferenceValue = current;
            data.FindProperty("_resultNextLevel").objectReferenceValue = next;
            data.FindProperty("_resultExperienceFill").objectReferenceValue = fill.rectTransform;
            data.FindProperty("_resultProgressionGroup").objectReferenceValue = group;
            data.ApplyModifiedPropertiesWithoutUndo();
            ConfigureResultCelebration(screen);
            ConfigureMinimalResult(screen);
        }

        [MenuItem("Tools/Aevareth/Project/Author Minimal Battle Results")]
        public static void AuthorMinimalResultModal()
        {
            PlatformerWorldSceneAuthoring.RequireIdleCleanScenes();
            if (!Application.isBatchMode || !Aevareth.Core.JourneySavePaths.IsTestSession)
                throw new InvalidOperationException("Use a closed batch Editor with AEVARETH_TEST_SESSION.");
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
            try
            {
                var screen = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<BattleScreen>(true)).Single();
                ConfigureMinimalResult(screen);
                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Could not save the minimal battle result.");
            }
            finally { EditorSceneManager.CloseScene(scene, true); }
            RemoveResultBanners();
        }

        private static void ConfigureMinimalResult(BattleScreen screen)
        {
            var data = new SerializedObject(screen);
            var card = (data.FindProperty("_resultCard").objectReferenceValue as GameObject)?.GetComponent<RectTransform>();
            var title = data.FindProperty("_resultFallbackTitle").objectReferenceValue as Text;
            var viewport = data.FindProperty("_resultArtViewport").objectReferenceValue as RectTransform;
            var action = data.FindProperty("_returnButton").objectReferenceValue as Button;
            var theme = CommerceUiTheme.Load();
            if (card == null || title == null || viewport == null || action == null || theme == null)
                throw new InvalidOperationException("The saved result sheet bindings are incomplete.");
            var root = (GameObject)data.FindProperty("_resultPanel").objectReferenceValue;
            root.GetComponent<Image>().color = Color.clear;
            var backdrop = root.transform.Find("Result Modal Backdrop")?.GetComponent<Image>() ??
                CommerceUi.Rect("Result Modal Backdrop", root.transform).gameObject.AddComponent<Image>();
            CommerceUi.Region(backdrop.rectTransform, 0f, 0f, 1f, 1f);
            backdrop.color = new Color(.01f, .025f, .035f, .62f);backdrop.raycastTarget = true;
            backdrop.transform.SetAsFirstSibling();
            var gold = new Color(.73f, .58f, .33f);
            card.GetComponent<Image>().sprite = theme.Paper;
            card.GetComponent<Image>().type = Image.Type.Simple;
            card.Find("Gilded Frame")?.gameObject.SetActive(false);
            ResultOutline(card, gold);
            foreach (string field in new[] { "_resultTitleArtwork", "_resultElementBackground" })
            {
                var image = data.FindProperty(field).objectReferenceValue as Image;
                if (image != null) { image.sprite = null; image.gameObject.SetActive(false); }
            }
            viewport.Find("Result Portrait Background")?.gameObject.SetActive(false);
            CommerceUi.Region(title.rectTransform, .07f, .90f, .93f, .975f);
            ResultText(title, theme.Heading, 78, TextAnchor.MiddleCenter);title.text = "VICTORY";title.gameObject.SetActive(true);
            data.FindProperty("_resultVictoryColor").colorValue = title.color = new Color(.55f, .36f, .07f);
            data.FindProperty("_resultDefeatColor").colorValue = new Color(.65f, .27f, .17f);
            ResultRule("Result Title Rule Left", card, .20f, .885f, .478f, gold, 2f);
            ResultRule("Result Title Rule Right", card, .522f, .885f, .80f, gold, 2f);
            var diamond = ResultRule("Result Title Diamond", card, .5f, .885f, .5f, gold, 14f);
            diamond.sizeDelta = new Vector2(14f, 14f);diamond.localEulerAngles = new Vector3(0, 0, 45f);
            CommerceUi.Region(viewport, .06f, .64f, .94f, .865f);
            var cue = (Text)data.FindProperty("_resultProgressionCue").objectReferenceValue;
            ResultText(cue, theme.Heading, 36, TextAnchor.MiddleCenter);cue.color = new Color(.55f, .36f, .07f);
            var name = (Text)data.FindProperty("_resultMonsterName").objectReferenceValue;
            CommerceUi.Region(name.rectTransform, .07f, .59f, .93f, .64f);ResultText(name, theme.Heading, 54, TextAnchor.MiddleCenter);
            var experience = (RectTransform)card.Find("Result Experience");
            CommerceUi.Region(experience, .10f, .535f, .90f, .585f);
            foreach (string field in new[] { "_resultCurrentLevel", "_resultNextLevel" })
                ResultText((Text)data.FindProperty(field).objectReferenceValue, theme.Body, 38, TextAnchor.MiddleCenter);
            var track = card.Find("Result Experience/Result Experience Track").GetComponent<Image>();
            track.sprite = null;track.type = Image.Type.Simple;track.color = new Color(.82f, .78f, .65f, .65f);
            var fill = ((RectTransform)data.FindProperty("_resultExperienceFill").objectReferenceValue).GetComponent<Image>();
            fill.sprite = null;fill.type = Image.Type.Simple;fill.color = new Color(.15f, .65f, .62f);
            var stats = (RectTransform)card.Find("Result Stat Panel");
            CommerceUi.Region(stats, .08f, .205f, .92f, .51f);
            stats.GetComponent<Image>().sprite = null;stats.GetComponent<Image>().enabled = false;
            stats.Find("Gilded Frame")?.gameObject.SetActive(false);
            var heading = stats.Find("Result Points Heading").GetComponent<Text>();
            heading.text = "Available points";ResultText(heading, theme.Body, 40, TextAnchor.MiddleLeft);
            ResultText((Text)data.FindProperty("_resultPoints").objectReferenceValue, theme.Body, 42, TextAnchor.MiddleRight);
            var values = data.FindProperty("_resultStatValues");var buttons = data.FindProperty("_resultStatButtons");
            string[] labels = { "Offence", "Defence", "HP", "Critical" };
            for (int i = 0; i < 4; i++)
            {
                var button = (Button)buttons.GetArrayElementAtIndex(i).objectReferenceValue;
                var row = (RectTransform)button.transform.parent;
                row.Find("Result Stat Disc")?.gameObject.SetActive(false);
                var label = row.Find("Result Stat Label").GetComponent<Text>();
                label.text = labels[i];CommerceUi.Region(label.rectTransform, .035f, 0f, .59f, 1f);
                ResultText(label, theme.Body, 40, TextAnchor.MiddleLeft);
                var value = (Text)values.GetArrayElementAtIndex(i).objectReferenceValue;
                CommerceUi.Region(value.rectTransform, .61f, 0f, .78f, 1f);ResultText(value, theme.Body, 42, TextAnchor.MiddleRight);
                button.transform.Find("Result Plus Icon")?.gameObject.SetActive(false);
                var plus = button.transform.Find("Result Plus Label")?.GetComponent<Text>() ??
                    CommerceUi.Text("Result Plus Label", button.transform, "+", theme, 0f, 0f, 1f, 1f, 56);
                ResultText(plus, theme.Body, 56, TextAnchor.MiddleCenter);plus.color = Color.white;
                button.targetGraphic = plus;button.transition = Selectable.Transition.ColorTint;button.spriteState = default;
                var colors = ColorBlock.defaultColorBlock;colors.normalColor = gold;colors.highlightedColor = colors.selectedColor = CommerceUi.Ink;
                colors.pressedColor = new Color(.48f, .32f, .10f);colors.disabledColor = new Color(.6f, .6f, .6f, .35f);button.colors = colors;
                ResultRule("Result Row Divider", row, .025f, 0f, .98f, new Color(gold.r, gold.g, gold.b, .25f), 1f);
            }
            ResultRule("Result Points Divider", stats, .025f, .81f, .98f, new Color(gold.r, gold.g, gold.b, .25f), 1f);
            var notice = (Text)data.FindProperty("_resultDescription").objectReferenceValue;
            CommerceUi.Region(notice.rectTransform, .08f, .135f, .92f, .195f);ResultText(notice, theme.Body, 30, TextAnchor.MiddleCenter);
            CommerceUi.Region((RectTransform)action.transform, .06f, .045f, .94f, .12f);
            action.transform.Find("Gilded Frame")?.gameObject.SetActive(false);
            action.image.sprite = theme.Paper;action.image.type = Image.Type.Simple;action.image.color = Color.white;
            action.targetGraphic = action.image;action.transition = Selectable.Transition.ColorTint;action.spriteState = default;
            var actionColors = ColorBlock.defaultColorBlock;actionColors.highlightedColor = actionColors.selectedColor = new Color(.96f, .92f, .83f);
            action.colors = actionColors;ResultOutline(action.transform, gold);
            ResultText(action.GetComponentInChildren<Text>(true), theme.Heading, 48, TextAnchor.MiddleCenter);
            data.ApplyModifiedPropertiesWithoutUndo();
        }

        internal static void ResultText(Text text, Font font, int size, TextAnchor alignment)
        {
            text.font = font;text.fontSize = size;text.fontStyle = FontStyle.Bold;text.color = CommerceUi.Ink;
            text.alignment = alignment;text.resizeTextForBestFit = true;text.resizeTextMinSize = Mathf.RoundToInt(size * .8f);
            text.resizeTextMaxSize = size;text.raycastTarget = false;
        }

        internal static RectTransform ResultRule(string name, Transform parent, float left, float y, float right, Color color, float thickness)
        {
            var rect = parent.Find(name) as RectTransform ?? CommerceUi.Rect(name, parent);
            CommerceUi.Region(rect, left, y, right, y);rect.sizeDelta = new Vector2(0f, thickness);
            var image = rect.GetComponent<Image>() ?? rect.gameObject.AddComponent<Image>();image.color = color;image.raycastTarget = false;
            return rect;
        }

        internal static void ResultOutline(Transform parent, Color color)
        {
            foreach (var edge in new[] { ("Top", new Vector2(0, 1), Vector2.one), ("Bottom", Vector2.zero, new Vector2(1, 0)),
                ("Left", Vector2.zero, new Vector2(0, 1)), ("Right", new Vector2(1, 0), Vector2.one) })
            {
                var rect = ResultRule("Result " + edge.Item1 + " Edge", parent, 0, 0, 1, color, 2f);
                rect.anchorMin = edge.Item2;rect.anchorMax = edge.Item3;
                bool vertical = edge.Item2.x == edge.Item3.x;
                rect.sizeDelta = vertical ? new Vector2(4f, 0) : new Vector2(0, 4f);
                rect.anchoredPosition = vertical ? new Vector2(edge.Item2.x < .5f ? 2f : -2f, 0) :
                    new Vector2(0, edge.Item2.y < .5f ? 2f : -2f);
            }
        }

        private static void RemoveResultBanners()
        {
            var banners = new[] { ArtPath + "battle_result_victory.png", ArtPath + "battle_result_defeat.png" };
            foreach (string path in AssetDatabase.GetAllAssetPaths().Where(path => path.StartsWith("Assets/", StringComparison.Ordinal) &&
                new[] { ".unity", ".prefab", ".asset", ".mat", ".anim", ".controller" }.Contains(Path.GetExtension(path))))
                if (AssetDatabase.GetDependencies(path, true).Any(dependency => banners.Contains(dependency)))
                    throw new InvalidOperationException("Result banner artwork is still referenced by " + path);
            foreach (string path in banners)
                if (AssetDatabase.LoadMainAssetAtPath(path) != null && !AssetDatabase.DeleteAsset(path))
                    throw new InvalidOperationException("Could not remove " + path);
        }

        [MenuItem("Tools/Aevareth/Project/Tune Battle Result Experience Artwork")]
        public static void TuneResultExperienceArtwork()
        {
            PlatformerWorldSceneAuthoring.RequireIdleCleanScenes();
            var scene = SceneManager.GetSceneByPath(ScenePath);
            bool opened = !scene.IsValid() || !scene.isLoaded;
            if (opened) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
            try
            {
                var screen = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<BattleScreen>(true)).Single();
                var data = new SerializedObject(screen);
                var rect = data.FindProperty("_resultExperienceFill").objectReferenceValue as RectTransform;
                var image = rect != null ? rect.GetComponent<Image>() : null;
                if (image == null) throw new InvalidOperationException("The authored result experience fill is missing.");
                image.color = new Color(.27f, .74f, .72f);
                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Could not save the battle scene.");
            }
            finally { if (opened && scene.IsValid() && scene.isLoaded) EditorSceneManager.CloseScene(scene, true); }
        }

        [MenuItem("Tools/Aevareth/Project/Author Battle Result Celebration")]
        public static void AuthorResultCelebration()
        {
            PlatformerWorldSceneAuthoring.RequireIdleCleanScenes();
            var scene = SceneManager.GetSceneByPath(ScenePath);
            bool opened = !scene.IsValid() || !scene.isLoaded;
            if (opened) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
            try
            {
                var screen = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<BattleScreen>(true)).Single();
                ConfigureResultCelebration(screen);
                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Could not save the battle scene.");
            }
            finally { if (opened && scene.IsValid() && scene.isLoaded) EditorSceneManager.CloseScene(scene, true); }
        }

        private static void ConfigureResultCelebration(BattleScreen screen)
        {
            var data = new SerializedObject(screen);
            var viewport = data.FindProperty("_resultArtViewport").objectReferenceValue as RectTransform;
            if (viewport == null || viewport.Find("Result Progression Effect") != null)
                throw new InvalidOperationException("The result portrait viewport is missing or already has its celebration.");
            var effect = CommerceUi.Rect("Result Progression Effect", viewport, 0f, 0f, 1f, 1f).gameObject.AddComponent<ProgressionCelebrationGraphic>();
            effect.raycastTarget = false;
            effect.gameObject.SetActive(false);
            var cue = viewport.Find("Result Progression Cue");
            if (cue != null) cue.SetAsLastSibling();
            data.FindProperty("_resultCelebration").objectReferenceValue = effect;
            data.ApplyModifiedPropertiesWithoutUndo();
        }

        [MenuItem("Tools/Aevareth/Project/Author Battle Result Transition")]
        public static void AuthorResultTransition()
        {
            PlatformerWorldSceneAuthoring.RequireIdleCleanScenes();
            var scene = SceneManager.GetSceneByPath(ScenePath);
            bool opened = !scene.IsValid() || !scene.isLoaded;
            if (opened) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
            try
            {
                var screen = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<BattleScreen>(true)).Single();
                var data = new SerializedObject(screen);
                var panel = data.FindProperty("_resultPanel").objectReferenceValue as GameObject;
                if (panel == null) throw new InvalidOperationException("The authored result panel is missing.");
                ConfigureResultTransition(panel, data);
                data.ApplyModifiedPropertiesWithoutUndo();
                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Could not save the battle scene.");
            }
            finally { if (opened && scene.IsValid() && scene.isLoaded) EditorSceneManager.CloseScene(scene, true); }
        }

        internal static void ConfigureResultTransition(GameObject panel, SerializedObject data)
        {
            var group = panel.GetComponent<CanvasGroup>();
            if (group == null) group = panel.AddComponent<CanvasGroup>();
            data.FindProperty("_resultCanvasGroup").objectReferenceValue = group;
            var canvas = panel.GetComponent<Canvas>();
            if (canvas == null) canvas = panel.AddComponent<Canvas>();
            if (panel.GetComponent<GraphicRaycaster>() == null) panel.AddComponent<GraphicRaycaster>();
            var sorting = new SerializedObject(canvas);
            sorting.FindProperty("m_OverrideSorting").boolValue = true;
            sorting.FindProperty("m_SortingOrder").intValue = 100;
            sorting.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(canvas);
        }

        [MenuItem("Tools/Aevareth/Project/Verify Shared Battle Health Panels")]
        public static void Author()
        {
            PlatformerWorldSceneAuthoring.RequireIdleCleanScenes();
            var prefab = AssetDatabase.LoadAssetAtPath<MonsterHealthPanel>("Assets/_Aevareth_Monster_Realm/Prefabs/UI/Shared/MonsterHealthPanel.prefab");
            if (prefab == null) throw new InvalidOperationException("The shared monster health panel prefab is missing.");
            var scene = SceneManager.GetSceneByPath(ScenePath);
            bool opened = !scene.IsValid() || !scene.isLoaded;
            if (opened) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
            try
            {
                var screen = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<BattleScreen>(true)).Single();
                var data = new SerializedObject(screen);
                var panels = new[] { "_enemyHealthPanel", "_playerHealthPanel" }
                    .Select(name => data.FindProperty(name).objectReferenceValue as MonsterHealthPanel).ToArray();
                if (panels.Any(panel => panel == null || PrefabUtility.GetCorrespondingObjectFromSource(panel) != prefab))
                    throw new InvalidOperationException("Both battle health panels must use the shared monster health prefab.");
                Debug.Log("Both battle health panels use the shared monster health prefab.");
            }
            finally { if (opened && scene.IsValid() && scene.isLoaded) EditorSceneManager.CloseScene(scene, true); }
        }
    }
}

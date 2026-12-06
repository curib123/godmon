using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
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
        private const float FinalFormDisplayScale = .92f;

        [MenuItem("Tools/Aevareth/Battle/Author Final Form Size")]
        public static void AuthorFinalFormHeight()
        {
            PlatformerWorldSceneAuthoring.RequireIdleCleanScenes();
            if (!Application.isBatchMode || !JourneySavePaths.IsTestSession)
                throw new InvalidOperationException("Author final form sizing in a scoped batch Editor.");
            string before = File.ReadAllText(ScenePath);
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
            try
            {
                var stage = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<BattleStageLayout>(true)).Single();
                var data = new SerializedObject(stage);
                data.FindProperty("_finalFormDisplayScale").floatValue = FinalFormDisplayScale;
                if (!data.ApplyModifiedPropertiesWithoutUndo()) return;
                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Could not save final form sizing.");
                MergeLayerBlocks(before, new HashSet<string> { LocalId(stage) }, new HashSet<string>());
            }
            finally { EditorSceneManager.CloseScene(scene, true); }
        }

        [MenuItem("Tools/Aevareth/Battle/Author Reference Painting Contacts")]
        public static void AuthorReferencePaintingContacts()
        {
            if (!JourneySavePaths.IsTestSession)
                throw new InvalidOperationException("Author painting contacts in a scoped batch Editor.");
            PlatformerWorldSceneAuthoring.RequireIdleCleanScenes();
            string before = File.ReadAllText(ScenePath);
            var maps = RealmAdventureCatalog.Load().Worlds.Where(map => map != null).ToArray();
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
            try
            {
                var stage = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<BattleStageLayout>(true)).Single();
                var data = new SerializedObject(stage);
                var anchors = data.FindProperty("_elementGroundAnchors");
                foreach (var element in maps.Select(map => map.Element).Distinct())
                {
                    int index = Enumerable.Range(0, anchors.arraySize).Where(i =>
                        anchors.GetArrayElementAtIndex(i).FindPropertyRelative("Element").intValue == (int)element).DefaultIfEmpty(-1).First();
                    var anchor = anchors.GetArrayElementAtIndex(index >= 0 ? index : anchors.arraySize++);
                    anchor.FindPropertyRelative("Element").intValue = (int)element;
                    anchor.FindPropertyRelative("Player").vector2Value = new Vector2(307.8f, 364.8f);
                    anchor.FindPropertyRelative("Enemy").vector2Value = new Vector2(786.24f, 940.8f);
                    anchor.FindPropertyRelative("PaintingContacts").boolValue = true;
                }
                data.ApplyModifiedPropertiesWithoutUndo();
                var motion = (BattleEnvironmentMotion)data.FindProperty("_environmentMotion").objectReferenceValue;
                var environment = new SerializedObject(motion);
                PopulateLooks(environment.FindProperty("_worldLooks"), maps);
                environment.ApplyModifiedPropertiesWithoutUndo();
                var savedObjects = new HashSet<string> { LocalId(stage), LocalId(motion) };
                Sprite defaultPainting = maps.Single(map => map.Id == "verdant-reach").BattleArt;
                foreach (var plane in stage.GetComponentsInChildren<BattleBackdropMesh>(true))
                {
                    var image = plane.GetComponent<Image>();
                    image.sprite = defaultPainting;
                    savedObjects.Add(LocalId(image));
                }
                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Could not save reference painting contacts.");
                MergeLayerBlocks(before, savedObjects, new HashSet<string>());
                Debug.Log("BATTLE_PAINTING_CONTACTS_AUTHORED: updated placement and crop profiles; monster sizing retained.");
            }
            finally { EditorSceneManager.CloseScene(scene, true); }
        }

        [MenuItem("Tools/Aevareth/Battle/Author Battle World Composition")]
        public static void AuthorReferenceComposition()
        {
            if (!JourneySavePaths.IsTestSession)
                throw new InvalidOperationException("Author battle composition in a scoped batch Editor.");
            PlatformerWorldSceneAuthoring.RequireIdleCleanScenes();
            string before = File.ReadAllText(ScenePath);
            var scene = SceneManager.GetSceneByPath(ScenePath);
            bool opened = !scene.IsValid() || !scene.isLoaded;
            if (opened) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
            try
            {
                var stage = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<BattleStageLayout>(true)).Single();
                var data = new SerializedObject(stage);
                data.FindProperty("_referenceComposition").boolValue = true;
                data.FindProperty("_referencePlayerContact").vector2Value = new Vector2(.285f, .19f);
                data.FindProperty("_referenceEnemyContact").vector2Value = new Vector2(.80f, .41f);
                data.FindProperty("_referenceGroundClearance").floatValue = 44f;
                data.FindProperty("_referenceMonsterExtent").floatValue = 540f;
                data.FindProperty("_referenceMonsterMagnification").floatValue = 3f;
                data.FindProperty("_referenceStageOneScale").floatValue = .80f;
                data.FindProperty("_referenceStageTwoScale").floatValue = 1.3f;
                data.FindProperty("_referenceStageThreeScale").floatValue = 1.5f;
                data.FindProperty("_finalFormDisplayScale").floatValue = FinalFormDisplayScale;
                data.FindProperty("_finalFormApproachGap").floatValue = 80f;
                data.FindProperty("_directStrikeFarScale").floatValue = .80f;
                data.FindProperty("_referenceShadowScale").vector2Value = new Vector2(1.15f, 1f);
                data.FindProperty("_referenceShadowOpacity").floatValue = 1.35f;
                data.FindProperty("_referencePlayerShadowOffset").vector2Value = new Vector2(-.02f, -.015f);
                data.FindProperty("_referenceEnemyShadowOffset").vector2Value = new Vector2(.01f, -.015f);
                data.FindProperty("_healthPanelWidth").floatValue = 704f;
                data.FindProperty("_healthPanelAspect").floatValue = 5.85f;
                data.FindProperty("_enemyHealthLeadingInset").floatValue = 40f;
                data.FindProperty("_enemyHealthTopInset").floatValue = 58f;
                data.FindProperty("_playerHealthCenterOffset").floatValue = 140f;
                data.FindProperty("_playerHealthWidth").floatValue = 728f;
                data.FindProperty("_playerHealthDeckGap").floatValue = 16f;
                data.FindProperty("_actionY").floatValue = 76f;
                data.FindProperty("_actionDiameter").floatValue = 104f;
                data.FindProperty("_itemOffset").floatValue = -220f;
                data.FindProperty("_switchOffset").floatValue = 0f;
                data.FindProperty("_retreatOffset").floatValue = 220f;
                data.FindProperty("_skillGridY").floatValue = 307f;
                data.FindProperty("_skillCardHeight").floatValue = 144f;
                data.ApplyModifiedPropertiesWithoutUndo();
                var savedObjects = new HashSet<string> { LocalId(stage) };
                var view = new SerializedObject(stage.GetComponent<GildedBattleView>());
                var feedback = (Image)view.FindProperty("_feedbackPlate").objectReferenceValue;
                feedback.gameObject.SetActive(false);
                savedObjects.Add(LocalId(feedback.gameObject));
                BattleHudArtworkAuthoring.ConfigureCommandDeck(stage, savedObjects);
                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Could not save reference battle composition.");
                MergeLayerBlocks(before, savedObjects, new HashSet<string>());
                Debug.Log("BATTLE_WORLD_COMPOSITION_AUTHORED: saved the stage and command deck artwork.");
            }
            finally { if (opened && scene.IsValid() && scene.isLoaded) EditorSceneManager.CloseScene(scene, true); }
        }
    }
}

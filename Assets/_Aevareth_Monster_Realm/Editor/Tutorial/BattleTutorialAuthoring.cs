using System;
using System.Linq;
using Aevareth.Adventure;
using Aevareth.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Aevareth.Editor
{
    /// <summary>
    /// Explicit, additive authoring of the first-battle, first-capture and item lessons: the wording asset and, in the saved
    /// Battle scene, the story dialogue, the shared Wayfarer arrow, a skip confirmation and the lesson owner. Never runs on
    /// import, startup or Play Mode entry; every step is a no-op once its asset already owns the bindings, and Inspector
    /// edits to the wording are never overwritten.
    /// </summary>
    public static class BattleTutorialAuthoring
    {
        public const string ScriptPath = HomeTutorialAuthoring.Root + "/Data/Tutorial/BattleTutorialScript.asset";
        public const string BattleScenePath = HomeTutorialAuthoring.Root + "/Scenes/Battle/Battle.unity";
        private const string CanvasName = "Battle Canvas";

        [MenuItem("Tools/Aevareth/Tutorial/Author Battle Lessons")]
        public static void AuthorAll()
        {
            PlatformerWorldSceneAuthoring.RequireIdleCleanScenes();
            CommerceShellBuilder.Guard(allowScopedSession: true);
            var arrow = HomeTutorialAuthoring.AuthorArrowPrefab();
            HomeTutorialAuthoring.AuthorDialoguePrefab();
            var script = AuthorScript();
            AuthorBattleScene(arrow, script);
            AssetDatabase.SaveAssets();
            Debug.Log("Battle lessons authored.");
        }

        /// <summary>Batch entry: -executeMethod Aevareth.Editor.BattleTutorialAuthoring.AuthorAllBatch</summary>
        public static void AuthorAllBatch() => AuthorAll();

        // ---------------------------------------------------------------- wording

        public static BattleTutorialScript AuthorScript()
        {
            var existing = AssetDatabase.LoadAssetAtPath<BattleTutorialScript>(ScriptPath);
            if (existing != null) return existing;
            var script = ScriptableObject.CreateInstance<BattleTutorialScript>();
            var home = AssetDatabase.LoadAssetAtPath<HomeTutorialSequence>(HomeTutorialAuthoring.SequencePath);
            if (home != null) { script.Speaker = home.Speaker; script.GuidePortrait = home.GuidePortrait; }
            Fill(script);
            AssetDatabase.CreateAsset(script, ScriptPath);
            AssetDatabase.SaveAssets();
            return script;
        }

        internal static void Fill(BattleTutorialScript s)
        {
            s.Introduction = new[]
            {
                "{companion} faces {enemy}. Your HP is below and the opponent's is above. A monster faints at zero HP.",
                "Choose one action per turn. The opponent can answer while it's still standing."
            };
            s.Skills = new[]
            {
                "The cards at the bottom are {companion}'s equipped skills. Each card shows the skill's element, its type and how many uses are left.",
                "Ranged and Direct skills attack. Buffs strengthen {companion}, Debuffs weaken the opponent and Shields absorb damage. A dimmed card has no uses left, and resting at Home refills every skill."
            };
            s.OpenSlots = "Empty slots fill up as {companion} grows: a new skill can be learned every five levels.";
            s.SkillPrompt = new[] { "Let's attack! Tap {skill} to use it. It has {uses} uses left." };
            s.NoReadySkill = new[] { "None of {companion}'s attacks can be used right now. Try an item from your bag, or retreat safely and rest at Home to refill skill uses." };
            s.AttackEffective = "{skill} dealt {damage} damage. Super effective! {element} skills hit {enemyelement} monsters harder.";
            s.AttackNeutral = "{skill} dealt {damage} damage. That was a neutral matchup: no bonus and no penalty.";
            s.AttackResisted = "{skill} dealt {damage} damage. {enemyelement} monsters resist {element} skills, so this hit was weaker than usual.";
            s.AttackBlocked = "A shield absorbed that hit. Shields soak up damage until they break, then attacks land normally again.";
            s.Effectiveness = new[]
            {
                "Every skill card shows its matchup before you choose: an advantage hits harder, a disadvantage hits softer, and neutral is in between. Picking the right element is the quickest way to win."
            };
            s.Stats = new[]
            {
                "{companion} has four stats. HP ({hp}) is how much damage it can take. Offense ({offence}) powers its attacks, and Defense ({defence}) softens the hits it receives.",
                "Critical Chance ({critical}%) is the chance of an extra-strong hit. All four grow as {companion} levels up."
            };
            s.Winning = new[]
            {
                "Now win the battle! Keep choosing attacks until {enemy}'s HP runs out. If {companion} gets badly hurt, a healing item from your bag can turn things around."
            };
            s.RewardsWithCoins = "Victory! {companion} earned {experience} experience, and you collected {coins} coins.";
            s.RewardsWithoutCoins = "Victory! {companion} earned {experience} experience.";
            s.RewardsExplained = new[]
            {
                "Experience grows {companion}'s stats. Earned points can be spent on the Victory card."
            };
            s.LevelUpExplanation = new[]
            {
                "Offence hits harder. HP and Defence help you last.",
                "Critical boosts big hits. Tap + or train later at Home."
            };
            s.NotWon = new[] { "That one got away. It happens to every Wayfarer! Rest at Home to recover HP and skill uses, then let's try again." };

            s.CaptureIntroduction = new[]
            {
                "This Wild {enemy} can join your collection. Lower its HP without defeating it, then try a Prism."
            };
            s.CaptureOpenBag = new[] { "Your Prisms are in the item bag. Tap the bag to open it." };
            s.CaptureNoPrism = new[] { "You have no Prisms right now. Pick some up in the Shop, then capture a wild monster on your next adventure." };
            s.CaptureChoosePrism = new[] { "Each Prism belongs to an element. One that matches the monster's element works best, so choose the {prism}." };
            s.CaptureThrow = new[]
            {
                "{prism} has a {chance}% chance now. You can throw it or weaken {enemy} further."
            };
            s.CaptureFailure = new[] { "{enemy} broke free. You can try another Prism, weaken it further or finish the battle." };
            s.CaptureSuccess = new[]
            {
                "{enemy} joined your team! Every companion you capture waits in your Codex.",
                "To bring {enemy} into battle, open the Codex at Home, choose {enemy} and add it to your party. Up to four companions can travel together."
            };

            s.ItemLessons = new[]
            {
                Lesson(ItemEffect.Heal, 0, "{companion} is hurt! Healing items restore HP. Open your bag and look at the {item}.",
                    "Using an item takes your turn. Healing can't revive a fainted monster or go above full HP, and stronger draughts restore more. Use it now or save it: the choice is yours."),
                Lesson(ItemEffect.Revive, 1, "One of your companions has fainted and can't fight until it's revived. The {item} brings it back with part of its HP.",
                    "Revival only works on a fainted companion, and using it takes your turn. Resting at Home also restores your team for free."),
                Lesson(ItemEffect.RestoreSkills, 2, "One of {companion}'s skills has run out of uses. The {item} refills the uses of every skill it knows.",
                    "Using it takes your turn. Resting at Home refills skill uses for free, so it's best saved for long adventures."),
                Lesson(ItemEffect.Empower, 3, "Trainers fight hard. The {item} raises {companion}'s Offense for a few turns.",
                    "A monster holds one buff at a time, so a new buff replaces the old one. Using it takes your turn."),
                Lesson(ItemEffect.Weaken, 4, "The {item} lowers {enemy}'s Offense for a few turns, so its attacks hurt less.",
                    "A monster holds one debuff at a time, so a new debuff replaces the old one. Using it takes your turn."),
                Lesson(ItemEffect.Cleanse, 5, "{companion} is suffering from a harmful effect. The {item} removes Poison, Weaken and Sunder.",
                    "It only helps while a harmful effect is active, and using it takes your turn."),
                Lesson(ItemEffect.Shield, 6, "{companion} is getting worn down. The {item} wraps it in a shield that absorbs damage for a few turns.",
                    "A monster holds one shield at a time, so a new shield replaces the old one. Using it takes your turn.")
            };
        }

        private static BattleItemLesson Lesson(ItemEffect effect, int bit, string line, string limitation) =>
            new BattleItemLesson { Effect = effect, Bit = bit, Lines = new[] { line }, Limitations = new[] { limitation } };

        // ---------------------------------------------------------------- battle scene

        public static void AuthorBattleScene(GameObject arrowPrefab, BattleTutorialScript script)
        {
            if (arrowPrefab == null || script == null) throw new InvalidOperationException("The arrow prefab and lesson wording are required.");
            var scene = SceneManager.GetSceneByPath(BattleScenePath);
            bool opened = !scene.IsValid() || !scene.isLoaded;
            if (opened) scene = EditorSceneManager.OpenScene(BattleScenePath, OpenSceneMode.Additive);
            try
            {
                var canvasObject = scene.GetRootGameObjects().FirstOrDefault(o => o.name == CanvasName);
                var screen = canvasObject != null ? canvasObject.GetComponent<BattleScreen>() : null;
                if (screen == null) throw new InvalidOperationException("The Battle scene has no Battle Canvas with its BattleScreen.");
                var canvas = canvasObject.transform;
                bool changed = false;
                var controller = canvas.GetComponentInChildren<BattleTutorialController>(true);
                if (controller == null)
                {
                    var dialoguePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(HomeTutorialAuthoring.DialoguePrefabPath);
                    if (dialoguePrefab == null) throw new InvalidOperationException("The story dialogue prefab is missing.");
                    var dialogue = (GameObject)PrefabUtility.InstantiatePrefab(dialoguePrefab, canvas);
                    dialogue.name = "StoryDialogue";
                    dialogue.SetActive(false);
                    var story = dialogue.GetComponentInChildren<StoryDialogueView>(true);
                    if (story == null) throw new InvalidOperationException("The story dialogue prefab has no StoryDialogueView.");

                    var arrow = (GameObject)PrefabUtility.InstantiatePrefab(arrowPrefab, canvas);
                    arrow.name = "Tutorial Wayfarer Arrow";
                    arrow.SetActive(false);

                    var skip = HomeTutorialAuthoring.BuildSkipDialog(canvas);
                    SetLayer(skip.gameObject, canvasObject.layer);

                    var host = new GameObject("Battle Tutorial", typeof(RectTransform), typeof(BattleTutorialController), typeof(TutorialDialogueAdapter));
                    host.layer = canvasObject.layer;
                    host.transform.SetParent(canvas, false);
                    var hostRect = (RectTransform)host.transform;
                    hostRect.anchorMin = Vector2.zero; hostRect.anchorMax = Vector2.one; hostRect.offsetMin = hostRect.offsetMax = Vector2.zero;

                    var adapter = host.GetComponent<TutorialDialogueAdapter>();
                    var adapterFields = new SerializedObject(adapter);
                    adapterFields.FindProperty("_dialogue").objectReferenceValue = story;
                    adapterFields.ApplyModifiedPropertiesWithoutUndo();

                    controller = host.GetComponent<BattleTutorialController>();
                    var fields = new SerializedObject(controller);
                    fields.FindProperty("_battle").objectReferenceValue = screen;
                    fields.FindProperty("_script").objectReferenceValue = script;
                    fields.FindProperty("_dialogue").objectReferenceValue = adapter;
                    fields.FindProperty("_arrow").objectReferenceValue = arrow.GetComponent<TutorialArrowPresenter>();
                    fields.FindProperty("_skipDialog").objectReferenceValue = skip;
                    fields.ApplyModifiedPropertiesWithoutUndo();
                    changed = true;
                }
                var screenFields = new SerializedObject(screen);
                var tutorial = screenFields.FindProperty("_tutorial");
                if (tutorial.objectReferenceValue != controller)
                {
                    tutorial.objectReferenceValue = controller;
                    screenFields.ApplyModifiedPropertiesWithoutUndo();
                    changed = true;
                }
                if (!changed) return;
                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("The Battle scene could not be saved.");
            }
            finally
            {
                if (opened && scene.IsValid() && scene.isLoaded) EditorSceneManager.CloseScene(scene, true);
            }
        }

        private static void SetLayer(GameObject root, int layer)
        {
            foreach (var transform in root.GetComponentsInChildren<Transform>(true)) transform.gameObject.layer = layer;
        }
    }
}

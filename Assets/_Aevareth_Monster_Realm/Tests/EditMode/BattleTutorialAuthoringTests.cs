using System;
using System.Linq;
using System.Text.RegularExpressions;
using Aevareth.Adventure;
using Aevareth.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace Aevareth.Tests.EditMode
{
    /// <summary>The saved Battle scene owns one authored lesson owner, and its wording covers every lesson beat.</summary>
    public sealed class BattleTutorialAuthoringTests
    {
        private const string BattlePath = "Assets/_Aevareth_Monster_Realm/Scenes/Battle/Battle.unity";
        private const string ScriptPath = "Assets/_Aevareth_Monster_Realm/Data/Tutorial/BattleTutorialScript.asset";
        private static readonly string[] Placeholders =
            { "player", "starter", "companion", "enemy", "skill", "uses", "damage", "element", "enemyelement", "hp", "offence", "defence", "critical", "coins", "experience", "level", "statpoints", "stats", "newskills", "prism", "chance", "item" };

        [Test] public void SavedBattleSceneBindsOneLessonOwnerToTheRealDialogueArrowSkipAndBattle()
        {
            var scene = EditorSceneManager.OpenPreviewScene(BattlePath);
            try
            {
                var roots = scene.GetRootGameObjects();
                var screen = roots.SelectMany(go => go.GetComponentsInChildren<BattleScreen>(true)).Single();
                var controllers = roots.SelectMany(go => go.GetComponentsInChildren<BattleTutorialController>(true)).ToArray();
                Assert.That(controllers.Length, Is.EqualTo(1), "Exactly one lesson owner exists in the Battle scene.");
                var controller = controllers[0];
                Assert.That(new SerializedObject(screen).FindProperty("_tutorial").objectReferenceValue, Is.SameAs(controller));
                var fields = new SerializedObject(controller);
                Assert.That(fields.FindProperty("_battle").objectReferenceValue, Is.SameAs(screen));
                Assert.That(fields.FindProperty("_script").objectReferenceValue, Is.SameAs(AssetDatabase.LoadAssetAtPath<BattleTutorialScript>(ScriptPath)));
                var adapter = fields.FindProperty("_dialogue").objectReferenceValue as TutorialDialogueAdapter;
                Assert.That(adapter, Is.Not.Null);
                var story = new SerializedObject(adapter).FindProperty("_dialogue").objectReferenceValue as StoryDialogueView;
                Assert.That(story, Is.Not.Null, "Lessons reuse the existing story dialogue.");
                Assert.That(story.gameObject.activeSelf, Is.False, "The dialogue is hidden until a lesson speaks.");
                Assert.That(PrefabUtility.GetCorrespondingObjectFromSource(story.gameObject), Is.Not.Null, "The dialogue is an instance of the shared prefab.");
                var arrow = fields.FindProperty("_arrow").objectReferenceValue as TutorialArrowPresenter;
                Assert.That(arrow, Is.Not.Null);
                Assert.That(arrow.gameObject.activeSelf, Is.False, "The arrow is hidden until a lesson points.");
                Assert.That(PrefabUtility.GetCorrespondingObjectFromSource(arrow.gameObject), Is.Not.Null, "The arrow is the shared Wayfarer arrow prefab.");
                var skip = fields.FindProperty("_skipDialog").objectReferenceValue as SaveDialog;
                Assert.That(skip, Is.Not.Null); Assert.That(skip.IsAuthored, Is.True); Assert.That(skip.IsOpen, Is.False);
                Assert.That(controller.transform.IsChildOf(screen.transform), Is.True);
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        [Test] public void SavedBattleSceneBindsTheAuthoredSkillRevealPresentation()
        {
            var scene = EditorSceneManager.OpenPreviewScene(BattlePath);
            try
            {
                var controller = scene.GetRootGameObjects().SelectMany(go => go.GetComponentsInChildren<ProgressionSequenceController>(true)).Single();
                var fields = new SerializedObject(controller);
                var panel = fields.FindProperty("_skillRevealRoot").objectReferenceValue as GameObject;
                var artwork = fields.FindProperty("_skillArt").objectReferenceValue as SkillArtworkView;
                var card = fields.FindProperty("_skillCard").objectReferenceValue as SkillCardPanel;
                Assert.That(panel, Is.Not.Null, "The skill reveal owns a saved panel root.");
                Assert.That(panel.activeSelf, Is.False, "The reveal is hidden until the SkillUnlocked phase.");
                Assert.That(artwork, Is.Not.Null);
                Assert.That(artwork.Icon, Is.Not.Null);
                Assert.That(artwork.transform.IsChildOf(panel.transform), Is.True);
                Assert.That(card, Is.Not.Null, "The elemental panel shows the skill's element, type and effect.");
                Assert.That(card.gameObject, Is.SameAs(panel));
                Assert.That(fields.FindProperty("_skillSound").objectReferenceValue, Is.Not.Null);
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        [Test] public void WordingCoversEveryBeatAndOnlyUsesKnownPlaceholders()
        {
            var script = AssetDatabase.LoadAssetAtPath<BattleTutorialScript>(ScriptPath);
            Assert.That(script, Is.Not.Null);
            Assert.That(script.GuidePortrait, Is.Not.Null, "The guide keeps the Home tutorial's portrait.");
            var required = new (string name, string[] pages)[]
            {
                ("Introduction", script.Introduction), ("Skills", script.Skills), ("SkillPrompt", script.SkillPrompt), ("NoReadySkill", script.NoReadySkill),
                ("Effectiveness", script.Effectiveness), ("Stats", script.Stats), ("Winning", script.Winning), ("RewardsExplained", script.RewardsExplained),
                ("LevelUpExplanation", script.LevelUpExplanation),
                ("NotWon", script.NotWon), ("CaptureIntroduction", script.CaptureIntroduction), ("CaptureOpenBag", script.CaptureOpenBag),
                ("CaptureNoPrism", script.CaptureNoPrism), ("CaptureChoosePrism", script.CaptureChoosePrism), ("CaptureThrow", script.CaptureThrow),
                ("CaptureFailure", script.CaptureFailure), ("CaptureSuccess", script.CaptureSuccess)
            };
            foreach (var (name, pages) in required)
            {
                Assert.That(pages, Is.Not.Null.And.Not.Empty, name + " has wording.");
                foreach (string page in pages) AssertWording(name, page);
            }
            foreach (string single in new[] { script.OpenSlots, script.AttackEffective, script.AttackNeutral, script.AttackResisted, script.AttackBlocked,
                         script.RewardsWithCoins, script.RewardsWithoutCoins }) AssertWording("single line", single);
            StringAssert.Contains("{skill}", script.SkillPrompt[0], "The prompt names the highlighted skill.");
            StringAssert.Contains("{chance}", string.Join(" ", script.CaptureThrow), "The real capture chance is shown before the throw.");
        }

        [Test] public void EachDistinctItemBehaviourHasExactlyOneLessonWithAStableBit()
        {
            var script = AssetDatabase.LoadAssetAtPath<BattleTutorialScript>(ScriptPath);
            var lessons = script.ItemLessons;
            // Field-only growth, training and draw items never appear in the battle bag, so they have no battle lesson.
            var behaviours = Enum.GetValues(typeof(ItemEffect)).Cast<ItemEffect>()
                .Where(effect => effect != ItemEffect.Capture && !new ItemDefinition { Effect = effect }.IsFieldOnly).ToArray();
            Assert.That(lessons.Select(lesson => lesson.Effect), Is.EquivalentTo(behaviours),
                "Items that share a behaviour share one lesson; Prisms are taught by the capture lesson.");
            Assert.That(lessons.Select(lesson => lesson.Bit).Distinct().Count(), Is.EqualTo(lessons.Length));
            foreach (var lesson in lessons)
            {
                Assert.That(lesson.Bit, Is.InRange(0, 15));
                Assert.That(lesson.Lines, Is.Not.Empty); Assert.That(lesson.Limitations, Is.Not.Empty);
                foreach (string page in lesson.Lines.Concat(lesson.Limitations)) AssertWording(lesson.Effect.ToString(), page);
                StringAssert.Contains("{item}", lesson.Lines[0], lesson.Effect + " names the owned item.");
            }
            Assert.That(lessons.Single(lesson => lesson.Effect == ItemEffect.Heal).Bit, Is.Zero, "Shipped bits never move.");
        }

        private static void AssertWording(string name, string page)
        {
            Assert.That(page, Is.Not.Null.And.Not.Empty, name + " has text.");
            Assert.That(page.Length, Is.LessThan(260), name + " stays a short contextual line.");
            foreach (Match match in Regex.Matches(page, "\\{([a-z]+)\\}"))
                Assert.That(Placeholders, Does.Contain(match.Groups[1].Value), name + " uses an unknown placeholder: " + match.Value);
        }
    }
}

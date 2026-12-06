using System;
using Aevareth.Adventure;
using UnityEngine;

namespace Aevareth.UI
{
    /// <summary>One contextual item lesson, shown once per journey for one distinct item behaviour.</summary>
    [Serializable]
    public sealed class BattleItemLesson
    {
        public ItemEffect Effect;
        [Tooltip("Stable bit in the journey profile's item-lesson record. Never reuse or renumber a shipped bit.")]
        [Range(0, 15)] public int Bit;
        [Tooltip("Shown when the situation first applies. {item} names the owned item of this kind.")]
        [TextArea(2, 6)] public string[] Lines = Array.Empty<string>();
        [Tooltip("Shown once the item is selected (or the guidance ends): limits and the player's free choice.")]
        [TextArea(2, 6)] public string[] Limitations = Array.Empty<string>();
    }

    /// <summary>
    /// Authored wording for the battle, capture and item lessons. Placeholders: {player}, {starter}, {companion}, {enemy},
    /// {skill}, {uses}, {damage}, {element}, {enemyelement}, {hp}, {offence}, {defence}, {critical}, {coins}, {experience},
    /// {level}, {statpoints}, {stats}, {prism}, {chance}, {item}. Gameplay never reads this asset.
    /// </summary>
    [CreateAssetMenu(menuName = "Aevareth/Battle Tutorial Script")]
    public sealed class BattleTutorialScript : ScriptableObject
    {
        public string Speaker = "Lira";
        public Sprite GuidePortrait;
        public string SkipLabel = "Skip lesson";
        public string SkipTitle = "Skip this lesson?";
        [TextArea(2, 4)] public string SkipBody = "Battles and captures work exactly the same either way.";
        public string SkipYes = "Skip";
        public string SkipNo = "Keep learning";
        [Min(1f)] public float FallbackSeconds = 8f;

        [Header("First battle")]
        [TextArea(2, 6)] public string[] Introduction = Array.Empty<string>();
        [TextArea(2, 6)] public string[] Skills = Array.Empty<string>();
        [Tooltip("Appended to the skills lesson while fewer than four skills are equipped.")]
        [TextArea(2, 6)] public string OpenSlots;
        [TextArea(2, 6)] public string[] SkillPrompt = Array.Empty<string>();
        [TextArea(2, 6)] public string[] NoReadySkill = Array.Empty<string>();
        [TextArea(2, 6)] public string AttackEffective, AttackNeutral, AttackResisted, AttackBlocked;
        [TextArea(2, 6)] public string[] Effectiveness = Array.Empty<string>();
        [TextArea(2, 6)] public string[] Stats = Array.Empty<string>();
        [TextArea(2, 6)] public string[] Winning = Array.Empty<string>();
        [TextArea(2, 6)] public string RewardsWithCoins, RewardsWithoutCoins;
        [TextArea(2, 6)] public string[] RewardsExplained = Array.Empty<string>();
        [Header("First level-up milestone")]
        [Tooltip("Short lines shown on the Victory card while training points are available.")]
        [TextArea(2, 6)] public string[] LevelUpExplanation = Array.Empty<string>();
        [TextArea(2, 6)] public string[] NotWon = Array.Empty<string>();

        [Header("First capture")]
        [TextArea(2, 6)] public string[] CaptureIntroduction = Array.Empty<string>();
        [TextArea(2, 6)] public string[] CaptureOpenBag = Array.Empty<string>();
        [TextArea(2, 6)] public string[] CaptureNoPrism = Array.Empty<string>();
        [TextArea(2, 6)] public string[] CaptureChoosePrism = Array.Empty<string>();
        [TextArea(2, 6)] public string[] CaptureThrow = Array.Empty<string>();
        [TextArea(2, 6)] public string[] CaptureFailure = Array.Empty<string>();
        [TextArea(2, 6)] public string[] CaptureSuccess = Array.Empty<string>();

        [Header("Item lessons (one per distinct behaviour)")]
        public BattleItemLesson[] ItemLessons = Array.Empty<BattleItemLesson>();

        public BattleItemLesson LessonFor(ItemEffect effect)
        {
            if (ItemLessons != null) foreach (var lesson in ItemLessons) if (lesson != null && lesson.Effect == effect) return lesson;
            return null;
        }
    }
}

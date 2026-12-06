using System;
using UnityEngine;
using UnityEngine.Serialization;

namespace Aevareth.Adventure
{
    public enum NodeTrigger { None, Npc, Trainer, Wild, Boss, Treasure, Portal }
    public enum NodeVisitResult { Locked, Empty, Dialogue, Battle, Portal, Adventure }
    public enum NodeFacing { Forward, Backward, Left, Right }
    public enum WildRespawnPolicy { Legacy, Once, Revisit, Cooldown, RepeatableTraining }
    public enum PostgameTrainerRole { Regular, Elite, ElementalSpecialist, DivineChallenger }
    [Flags]
    public enum PostgameRegenerationPolicy
    {
        None = 0, WorldRevisit = 1, Cooldown = 2, WorldBoss = 4, Convergence = 8,
        WorldObjective = 16, Milestone = 32, RotatingEvent = 64
    }

    [Serializable]
    public sealed class NodeStoryPhase
    {
        public string Id;
        public string[] RequiredStoryFlags = Array.Empty<string>();
        public string GrantedStoryFlag;
        [TextArea] public string Dialogue;
    }

    [Serializable]
    public sealed class TrainerTeamMember
    {
        public MonsterDefinition Monster;
        [Range(1, MonsterGrowth.MaxLevel)] public int Level = 1;
        [Range(0, MonsterGrowth.MaxEvolutionStage)] public int Stage;
    }

    [Serializable]
    public sealed class MapNodeDefinition
    {
        public string Id;
        public string Title;
        public Vector2 Position;
        public Vector2 FieldPosition;
        public NodeTrigger Trigger;
        public bool IsRetired;
        [Tooltip("Expose this gameplay site independently of story and scenario content.")]
        public bool StandaloneGameplay;
        [Tooltip("In an endless world this site is generated and can be completed once per convergence depth.")]
        public bool EndlessGameplay;
        [Tooltip("Reuse this campaign site's physical interaction in the interconnected postgame.")]
        public bool PostgameGameplay;
        public PostgameRegenerationPolicy PostgameRegeneration = PostgameRegenerationPolicy.Convergence;
        [Min(0)] public int EndlessMinimumDepth;
        [Range(0, 100)] public int EndlessSpawnChancePercent = 100;
        [Tooltip("Optional conditions for a standalone site's discovery or availability.")]
        public ScenarioRequirements GameplayRequirements;
        public bool IsStory;
        public bool HideUntilUnlocked;
        public string[] PrerequisiteNodeIds = Array.Empty<string>();
        public string[] NeighborNodeIds = Array.Empty<string>();
        public bool AllowReplay = true;
        [Tooltip("After the first individual is resolved, tap the reserve sign to seek another native creature.")]
        public bool PracticeReserve;
        [Tooltip("Respawn rules for a standalone wild or trainer encounter. Legacy keeps its authored replay behavior.")]
        public WildRespawnPolicy RespawnPolicy;
        [Tooltip("Seconds between a successful outcome and the next encounter when the respawn policy is Cooldown.")]
        [Min(0)] public int RespawnCooldownSeconds;
        public bool HasValidRespawnPolicy => RespawnPolicy == WildRespawnPolicy.Legacy ||
            (Trigger == NodeTrigger.Wild && (StandaloneGameplay || StandaloneWildEncounter) ||
                Trigger == NodeTrigger.Trainer && StandaloneGameplay) &&
            string.IsNullOrEmpty(ScenarioEncounterId) && RespawnPolicy >= WildRespawnPolicy.Once &&
            RespawnPolicy <= WildRespawnPolicy.RepeatableTraining &&
            (RespawnPolicy != WildRespawnPolicy.Cooldown || RespawnCooldownSeconds > 0);
        public bool IsFiniteWild => Trigger == NodeTrigger.Wild &&
            (RespawnPolicy == WildRespawnPolicy.Once ||
                RespawnPolicy == WildRespawnPolicy.Legacy && !AllowReplay && !RequiresCapture);
        /// <summary>Only chests and non-canon (non-story) NPCs wait for a deliberate tap. Wild monsters, trainers, guardians and
        /// canon NPCs trigger when the player touches them.</summary>
        public bool RequiresTap => Trigger == NodeTrigger.Treasure || Trigger == NodeTrigger.Npc && !IsStory;
        public int RewardCoins;
        [Tooltip("Override the default chest items. The reward panel supports up to two distinct inventory items.")]
        public bool UseCustomTreasureRewards;
        public ItemGrant[] TreasureRewards = Array.Empty<ItemGrant>();
        [Tooltip("Optional weighted rewards for new discovery chests. Empty retains the existing fixed rewards.")]
        public TreasureRewardTable RandomTreasureRewards;
        [Tooltip("The lead companion finds a Prism of its element the first time this campaign chest is opened.")]
        public bool CompanionPrismFind;

        public ItemGrant[] ChestItems => UseCustomTreasureRewards ? TreasureRewards : new[]
        {
            new ItemGrant { ItemId = ItemIds.VitalDraught, Count = 1 },
            new ItemGrant { ItemId = ItemIds.GreaterVitalDraught, Count = 1 }
        };

        public bool HasValidTreasureRewards(CommerceCatalog catalog)
        {
            if (RandomTreasureRewards != null) return RandomTreasureRewards.IsValid(catalog);
            if (!UseCustomTreasureRewards) return true;
            if (TreasureRewards == null || TreasureRewards.Length > 2 || catalog == null || !catalog.IsValid) return false;
            var seen = new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
            foreach (var reward in TreasureRewards)
            {
                if (reward == null || reward.Count <= 0 || string.IsNullOrWhiteSpace(reward.ItemId) || !seen.Add(reward.ItemId)) return false;
                var item = catalog.FindItem(reward.ItemId);
                if (item == null || item.Icon == null) return false;
            }
            return true;
        }
        public string EventId;
        public string QuestId;
        public string RequiredStoryFlag;
        public string GrantedStoryFlag;
        public NodeStoryPhase[] StoryPhases = Array.Empty<NodeStoryPhase>();
        public string TargetWorldId;
        public string TargetNodeId;
        public string Speaker;
        public Sprite Portrait;
        [TextArea] public string Dialogue;
        public MonsterDefinition TrainerMonster;
        [Tooltip("Optional ordered team for a trainer or guardian. Empty uses the existing trainer monster and level.")]
        public TrainerTeamMember[] TrainerTeam = Array.Empty<TrainerTeamMember>();
        [Tooltip("Allow this authored wild habitat when story exploration is disabled.")]
        public bool StandaloneWildEncounter;
        public MonsterDefinition[] WildPool = Array.Empty<MonsterDefinition>();
        [Tooltip("Optional weights for wild stages 1 to 3. Empty uses GameBalance; stages above each monster's level are excluded.")]
        public int[] WildEvolutionStageWeights = Array.Empty<int>();
        public bool HasValidWildEvolutionWeights => WildEvolutionStageWeights == null || WildEvolutionStageWeights.Length == 0 ||
            GameBalance.ValidWildEvolutionWeights(WildEvolutionStageWeights);
        [Tooltip("Optional fixed wild species. Empty preserves legacy pool selection.")]
        public MonsterDefinition FixedMonster;
        [Tooltip("An ordinary fixed species can reserve an eligible form. Zero rolls the habitat weights.")]
        [Range(0, MonsterGrowth.MaxEvolutionStage)] public int GuaranteedWildEvolutionStage;
        public bool HasValidWildFormConfiguration => HasValidWildEvolutionWeights &&
            (GuaranteedWildEvolutionStage == 0 ||
                Trigger == NodeTrigger.Wild && FixedMonster != null && !FixedMonster.IsRetired &&
                FixedMonster.Kind == MonsterKind.Wild && FixedMonster.HasValidLevelPolicy &&
                !RequiresCapture && !PracticeReserve && string.IsNullOrEmpty(ScenarioEncounterId) &&
                FixedMonster.CanRestoreWildEvolutionStage(FixedMonster.ResolveEncounterLevel(Level), GuaranteedWildEvolutionStage));
        [Tooltip("Optional scenario encounter id. A missing or invalid referenced definition must not fall back to a random pool.")]
        public string ScenarioEncounterId;
        public int Level = 5;
        public string AdventureId;
        public string[] AdventureRequiredFlags = Array.Empty<string>();
        public EnemyStrategy Strategy = EnemyStrategy.Balanced;
        [Tooltip("Changes the generated trainer only during the interconnected postgame.")]
        public PostgameTrainerRole PostgameRole;
        public int DifficultyTier;
        public float CaptureResistance = 1f;
        [FormerlySerializedAs("Legendary")] public bool RequiresCapture;

        /// <summary>Returns a validated encounter-local copy, retaining legacy single-monster content.</summary>
        public bool TryGetTrainerTeam(out TrainerTeamMember[] team, out string error)
        {
            team = Array.Empty<TrainerTeamMember>();
            error = string.Empty;
            if (TrainerTeam == null || TrainerTeam.Length == 0)
            {
                if (!ValidTrainerMonster(TrainerMonster))
                {
                    error = "The trainer needs a valid configured monster.";
                    return false;
                }
                team = new[] { new TrainerTeamMember { Monster = TrainerMonster, Level = TrainerMonster.ResolveEncounterLevel(Level) } };
                return true;
            }
            if (TrainerTeam.Length > 4)
            {
                error = "A trainer team can contain at most four monsters.";
                return false;
            }
            var resolved = new TrainerTeamMember[TrainerTeam.Length];
            for (int i = 0; i < TrainerTeam.Length; i++)
            {
                var member = TrainerTeam[i];
                if (member == null || !ValidTrainerMonster(member.Monster) || member.Level < 1 || member.Level > MonsterGrowth.MaxLevel)
                {
                    error = "Every trainer team member needs a valid monster and a level from 1 to " + MonsterGrowth.MaxLevel + ".";
                    return false;
                }
                int level = member.Monster.ResolveEncounterLevel(member.Level);
                if (member.Stage != 0 && !member.Monster.CanRestoreWildEvolutionStage(level, member.Stage))
                {
                    error = "A trainer's configured form must be eligible at its encounter level.";
                    return false;
                }
                resolved[i] = new TrainerTeamMember { Monster = member.Monster, Level = level, Stage = member.Stage };
            }
            team = resolved;
            return true;
        }

        private static bool ValidTrainerMonster(MonsterDefinition monster)
        {
            if (monster == null || monster.IsRetired || string.IsNullOrWhiteSpace(monster.Id) || monster.MaxHp <= 0 || monster.Attack <= 0 ||
                !monster.HasValidLevelPolicy) return false;
            foreach (char character in monster.Id)
                if (char.IsControl(character)) return false;
            return true;
        }
    }
}

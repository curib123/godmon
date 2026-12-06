using System;
using UnityEngine;
using UnityEngine.Serialization;

namespace Aevareth.Adventure
{
    public enum EnemyStrategy { Balanced, Aggressive, Guardian, Controller, Adaptive }

    [Serializable]
    public struct GameplayPopulation
    {
        [Min(0)] public int WildCount, TrainerCount, ChestCount;

        public GameplayPopulation(int wilds, int trainers, int chests)
        { WildCount = wilds; TrainerCount = trainers; ChestCount = chests; }

        public bool IsValid => WildCount >= 0 && TrainerCount >= 0 && ChestCount >= 0;
    }

    [Serializable]
    public struct CampaignPopulationTarget
    {
        [Min(1)] public int Chapter;
        public GameplayPopulation Population;

        public CampaignPopulationTarget(int chapter, int wilds, int trainers, int chests)
        { Chapter = chapter; Population = new GameplayPopulation(wilds, trainers, chests); }
    }

    public enum ObjectiveStepKind { Npc, Wild, Trainer }

    [Serializable]
    public struct CampaignObjectiveTarget
    {
        [Min(1)] public int Chapter;
        [Min(2), Tooltip("HUD steps in this chapter, counting the Guardian.")] public int Steps;

        public CampaignObjectiveTarget(int chapter, int steps) { Chapter = chapter; Steps = steps; }
    }

    [Serializable]
    public struct PostgameLevelBand
    {
        [Min(1)] public int FirstTier;
        [Range(1, MonsterGrowth.MaxLevel)] public int MinimumLevel, MaximumLevel;

        public PostgameLevelBand(int firstTier, int minimumLevel, int maximumLevel)
        { FirstTier = firstTier; MinimumLevel = minimumLevel; MaximumLevel = maximumLevel; }
    }

    [CreateAssetMenu(menuName="Aevareth/Game Balance")]
    public sealed class GameBalance : ScriptableObject
    {
        public const string ResourcePath="Aevareth/Adventure/GameBalance";
        public const int CampaignChapterCount = 24;
        public const int DivineCaptureGuaranteeFailures = 12;
        public const int DivineCaptureGuaranteeHpPercent = 25;
        private static GameBalance _current;
        public static GameBalance Current
        {
            get
            {
                if(_current==null){_current=Resources.Load<GameBalance>(ResourcePath);if(_current==null)_current=CreateInstance<GameBalance>();}
                if(!_current.IsValid)throw new InvalidOperationException("GameBalance contains invalid rules.");
                return _current;
            }
        }
        public const int MaximumFamilyEvolutionBonusPerStage = 5;
        public int HpGrowthPercent=4,AttackGrowthPercent=3;
        [Range(0, 25)] public int LevelCriticalBasisPoints = 10;
        [Range(0, 10)] public int EvolutionHpPercentPerStage = 3;
        [Range(0, 10)] public int EvolutionOffencePercentPerStage = 4;
        [Range(0, 200)] public int EvolutionCriticalBasisPointsPerStage = 100;
        public float AllocationSoftCap=20,MaximumAllocationBonus=.65f,MaximumCriticalBonus=.20f;
        public float EnemyTrainingFraction=.85f;
        // Kept serialized for old assets and encounter snapshots; elemental rules are owned by ElementEffectiveness.json.
        [HideInInspector] public int StrongPercent=125,WeakPercent=75,NeutralPercent=100;
        public int CriticalPercent=150;
        public int DamageDefencePercent=50,MinimumDamage=1;
        [Header("Defence training")]
        [Min(0), Tooltip("Spent Defence points before specialization starts adding extra defence.")]
        public int DefenceSpecializationStart = 26;
        [Range(0, 40), Tooltip("Maximum spent points eligible for the specialization bonus.")]
        public int DefenceSpecializationPoints = 20;
        [Range(0, 4), Tooltip("Additional defence per eligible point. Enemy training uses its own existing allocation.")]
        public int DefenceSpecializationBonus = 2;
        [Header("Critical training")]
        [Min(0), Tooltip("Spent Critical points before specialization increases the chance gain.")]
        public int CriticalSpecializationStart = 18;
        [Range(0, 40), Tooltip("Maximum spent points eligible for the specialized gain.")]
        public int CriticalSpecializationPoints = 30;
        [Range(0, 100), Tooltip("Additional critical chance per eligible point in hundredths of a percentage point.")]
        public int CriticalSpecializationBonusBasisPoints = 50;
        [Header("Experience")]
        [Tooltip("Version 1 preserves existing EXP. Change the version before tuning coefficients; saves retain their source curve.")]
        public ExperienceCurveProfile ExperienceCurve=ExperienceCurveProfile.Default;
        public float WildExperienceMultiplier=1f,TrainerExperienceMultiplier=1.5f,BossExperienceMultiplier=2.5f;
        public float BattleExperienceScale=.5f;
        public double BattleExperiencePaceBase=1.1,BattleExperiencePaceDecay=.003,BattleExperienceDifficultyStep=.10;
        public double AdditionalEnemyExperienceMultiplier=.65,RepeatBattleExperienceMultiplier=1;
        [Header("Starter level")]
        [Tooltip("Level the chosen first bond begins its journey at, below its first evolution. Higher saved progress is never lowered.")]
        public int StarterLevel=5;
        [Header("First-clear campaign EXP")]
        [Tooltip("Explicit first-clear budgets take precedence over retained campaign pacing.")]
        public CampaignExperienceMilestone[] FirstClearExperienceMilestones=Array.Empty<CampaignExperienceMilestone>();
        [Tooltip("Compatibility for existing chapter battles. Disable when their budgets have been authored above.")]
        public bool UseLegacyCampaignExperience=true;
        [Tooltip("Levels below a later world's Guardian that the first win of its chapter duel raises the lead to. Zero meets the Guardian at its own level. Emerald Falls keeps its one-level opening gap.")]
        [Range(0, 5)] public int GuardianReadyGap=0;
        [Tooltip("Levels above the next world's minimum that a Guardian's first win raises the lead to. Four meets the next chapter duel at its authored level.")]
        [Range(0, 8)] public int NextWorldArrivalOffset=4;
        [Header("Opening opponents")]
        [Tooltip("Only this authored tutorial encounter receives the opening allowance. Other enemies keep their full level stats.")]
        public string OpeningEnemyMapId = "verdant-reach", OpeningEnemyNodeId = "gameplay-wild-006";
        [Tooltip("The configured tutorial opponent tapers toward full stats over these first levels. Zero disables the allowance.")]
        [Range(0, 10)] public int OpeningEnemyGraceLevels=5;
        [Range(0, 10)] public int OpeningEnemyHpPenaltyPerLevel=5, OpeningEnemyOffencePenaltyPerLevel=8, OpeningEnemyDefencePenaltyPerLevel=3;
        public int[] CampaignMinimumLevels = DefaultCampaignLevels(false);
        public int[] CampaignMaximumLevels = DefaultCampaignLevels(true);
        [Header("Course population")]
        [Tooltip("Physical gameplay slots by Atlas chapter. Intermediate chapters are interpolated.")]
        public CampaignPopulationTarget[] CampaignPopulationTargets =
        {
            new CampaignPopulationTarget(1, 5, 1, 2),
            new CampaignPopulationTarget(5, 12, 3, 3),
            new CampaignPopulationTarget(10, 20, 5, 4),
            new CampaignPopulationTarget(15, 30, 8, 5),
            new CampaignPopulationTarget(20, 40, 12, 7),
            new CampaignPopulationTarget(24, 50, 15, 10)
        };
        [Header("Campaign objectives")]
        [Tooltip("HUD steps per world, counting the Guardian, by Atlas chapter. Intermediate chapters are interpolated.")]
        public CampaignObjectiveTarget[] CampaignObjectiveTargets =
        {
            new CampaignObjectiveTarget(1, 3), new CampaignObjectiveTarget(5, 5), new CampaignObjectiveTarget(10, 7),
            new CampaignObjectiveTarget(16, 8), new CampaignObjectiveTarget(24, 10)
        };
        [Tooltip("Kinds of the steps before the Guardian, in order, repeating. A world's first steps are the first entries.")]
        public ObjectiveStepKind[] ObjectiveStepKinds = { ObjectiveStepKind.Npc, ObjectiveStepKind.Wild, ObjectiveStepKind.Trainer };
        [Range(0, 100), Tooltip("Share of steps that send the player back toward the arrival side.")]
        public int BackwardStepPercent = 35;
        [Min(20), Tooltip("Longest planned walk between two steps, in units (walking speed is 3 units per second). Also how far behind arrival new sites go.")]
        public float MaxStepLegUnits = 140f;
        [Tooltip("Physical slots available for deterministic Origin Realm encounters.")]
        public GameplayPopulation EndlessPopulation = new GameplayPopulation(24, 6, 4);
        [Min(1)] public int EndlessDepthsPerTeamMember = 2;
        [Min(1)] public int EndlessDepthsPerDifficultyTier = 3;
        [Range(1, 100), Tooltip("HP, offence and defence for Origin Champion reserves once rotating challenges begin.")]
        public int EndlessChampionReserveStatPercent = 90;
        [Range(0, MonsterGrowth.MaxLevel)] public int EndlessMaximumLevelBonus = 10;
        [Min(0)] public int EndlessMilestoneDepths = 5;
        [Range(0, 10), Tooltip("Field Recovery Kits awarded once after defeating the Origin Champion under all six conditions.")]
        public int OriginChampionMasteryKitReward = 2;
        [Header("Endless objectives")]
        [Min(2), Tooltip("Steps on the first convergence, counting the Champion. The route only guides: nothing gates the Champion on it.")]
        public int EndlessStartObjectiveSteps = 3;
        [Min(1), Tooltip("Convergences between each extra route step.")] public int EndlessDepthsPerObjectiveStep = 3;
        [Min(2)] public int EndlessMaxObjectiveSteps = 10;
        [Tooltip("Enemy level ranges by challenge tier after activating the interconnected postgame.")]
        public PostgameLevelBand[] PostgameLevelBands =
        {
            new PostgameLevelBand(1, 75, 90), new PostgameLevelBand(6, 85, 100),
            new PostgameLevelBand(11, 95, 100), new PostgameLevelBand(21, 100, 100), new PostgameLevelBand(51, 100, 100)
        };
        [Min(0), Tooltip("How often compatible Wild families enter regional encounter pools. Zero disables invasions.")]
        public int PostgameInvasionCycles = 4;
        [Range(0, 100), Tooltip("Additional coins per postgame difficulty tier. The bonus caps at five tiers.")]
        public int PostgameCoinsPerDifficultyTier = 8;
        public PostgameObjective[] PostgameObjectiveRotation =
        {
            new PostgameObjective(NodeTrigger.Wild, 2, 55), new PostgameObjective(NodeTrigger.Trainer, 1, 65),
            new PostgameObjective(NodeTrigger.Treasure, 1, 35), new PostgameObjective(NodeTrigger.Boss, 1, 90, 1)
        };
        public int RenewalMaxHpPercent=15,RenewalMaximumHeal=30,RenewalDamagePercent=30;
        public float MinimumExperienceRatio=.30f,MaximumExperienceRatio=1.5f;
        public double CaptureBase=.28,CaptureHpBonus=.50,CaptureMatchMultiplier=1.22,CaptureResistancePenalty=.12;
        public double CaptureMinimum=.05,CaptureMaximum=.95;
        public int FreePrismFloor=3,PrismPrice=30,RepeatWildCoins=12,RepeatTrainerCoins=22,RepeatBossCoins=40;
        [Tooltip("Additional battle coins per campaign chapter after the first; applies to ordinary first wins and replays.")]
        public int CampaignWildCoinStep=2,CampaignTrainerCoinStep=4,CampaignBossCoinStep=8;
        [Tooltip("Crystal price of the Aegis Elixir (Shield 30% of max HP for 5 turns).")]
        public int AegisElixirPrice=8;
        [Tooltip("Most of any one item the bag can carry. Larger stacks from older saves are kept but cannot grow.")]
        public int MaxItemStack=99;
        [Header("One-time rewards")]
        public int GuardianPrismReward=1, LanternTonicReward=1, LanternVialReward=1;
        [Tooltip("Coins added to the boss rate on a world Guardian's first clear: 250 at chapter one, the price of a companion.")]
        [Min(0)] public int GuardianFirstClearBonusCoins=210;
        [Tooltip("Crystals granted once for the lanterns-beacon-restored story milestone.")]
        public int LanternCrystalReward=5;
        [Tooltip("Coin rewards for 10, 25, 50, 75, 100, 125, 150 companions and the complete active collection.")]
        public int[] CodexRewardCoins={100,250,500,750,1000,1500,2000,3000};
        [Tooltip("Prisms distributed across elements for the eight companion milestones.")]
        public int[] CodexRewardPrisms={5,10,20,25,30,35,40,50};
        [Tooltip("Crystal rewards for the eight companion milestones.")]
        public int[] CodexRewardCrystals={3,5,10,15,20,25,30,50};
        [Header("Adventure challenge Crystal rewards")]
        [Tooltip("Crystals for defeating a Champion, Legendary or Superboss challenge. Tower-floor-only fights grant none, so the reward stays meaningfully rare.")]
        public int ChampionChallengeCrystalReward=3, LegendaryChallengeCrystalReward=5, SuperbossChallengeCrystalReward=8;
        [Header("World completion rewards")]
        [Tooltip("Crystals granted once for a world's boss victory and all required gameplay objectives.")]
        public int WorldCompletionCrystalReward=20;
        public int EvolutionTwo=15,EvolutionThree=40;
        [FormerlySerializedAs("EvolutionFour")] public int TrainingBonusLevelOne=40;
        [FormerlySerializedAs("EvolutionFive")] public int TrainingBonusLevelTwo=80;
        [Tooltip("Wild form weights for stages 1 to 3. Stages above the individual's level are excluded. Habitat overrides live on the map node.")]
        public int[] WildEvolutionStageWeights = { 10, 15, 20 };
        public bool IsValid => HpGrowthPercent>=0&&HpGrowthPercent<=20&&AttackGrowthPercent>=0&&AttackGrowthPercent<=20&&
            LevelCriticalBasisPoints>=0&&LevelCriticalBasisPoints<=25&&
            EvolutionHpPercentPerStage>=0&&EvolutionHpPercentPerStage<=10&&
            EvolutionOffencePercentPerStage>=0&&EvolutionOffencePercentPerStage<=10&&
            EvolutionCriticalBasisPointsPerStage>=0&&EvolutionCriticalBasisPointsPerStage<=200&&
            Finite(AllocationSoftCap)&&AllocationSoftCap>0&&Finite(MaximumAllocationBonus)&&MaximumAllocationBonus>=0&&MaximumAllocationBonus<=1&&
            Finite(MaximumCriticalBonus)&&MaximumCriticalBonus>=0&&MaximumCriticalBonus<=.5f&&Finite(EnemyTrainingFraction)&&EnemyTrainingFraction>=0&&EnemyTrainingFraction<=1.5f&&
            StrongPercent>=100&&StrongPercent<=200&&WeakPercent>0&&WeakPercent<=100&&NeutralPercent==100&&CriticalPercent>=100&&CriticalPercent<=200&&DamageDefencePercent>=0&&DamageDefencePercent<=100&&MinimumDamage>=1&&MinimumDamage<=100&&
            DefenceSpecializationStart>=0&&DefenceSpecializationPoints>=0&&DefenceSpecializationPoints<=40&&
            DefenceSpecializationBonus>=0&&DefenceSpecializationBonus<=4&&
            CriticalSpecializationStart>=0&&CriticalSpecializationPoints>=0&&CriticalSpecializationPoints<=40&&
            CriticalSpecializationBonusBasisPoints>=0&&CriticalSpecializationBonusBasisPoints<=100&&
            ExperienceCurve!=null&&ExperienceCurve.IsValid&&
            Finite(BattleExperienceScale)&&BattleExperienceScale>0&&BattleExperienceScale<=2&&StarterLevel>=1&&StarterLevel<EvolutionTwo&&ValidCampaignRanges()&&
            Finite(BattleExperiencePaceBase)&&BattleExperiencePaceBase>0&&BattleExperiencePaceBase<=5&&
            Finite(BattleExperiencePaceDecay)&&BattleExperiencePaceDecay>=0&&BattleExperiencePaceDecay<=.1&&
            BattleExperiencePaceBase-BattleExperiencePaceDecay*(MonsterGrowth.MaxLevel-1)>0&&
            Finite(BattleExperienceDifficultyStep)&&BattleExperienceDifficultyStep>=0&&BattleExperienceDifficultyStep<=1&&
            Finite(AdditionalEnemyExperienceMultiplier)&&AdditionalEnemyExperienceMultiplier>=0&&AdditionalEnemyExperienceMultiplier<=1&&
            Finite(RepeatBattleExperienceMultiplier)&&RepeatBattleExperienceMultiplier>=0&&RepeatBattleExperienceMultiplier<=1&&
            ValidExperienceMilestones()&&
            GuardianReadyGap>=0&&GuardianReadyGap<=5&&NextWorldArrivalOffset>=0&&NextWorldArrivalOffset<=8&&
            OpeningEnemyGraceLevels>=0&&OpeningEnemyGraceLevels<=10&&OpeningEnemyHpPenaltyPerLevel>=0&&OpeningEnemyHpPenaltyPerLevel<=10&&
            (OpeningEnemyGraceLevels==0||!string.IsNullOrWhiteSpace(OpeningEnemyMapId)&&!string.IsNullOrWhiteSpace(OpeningEnemyNodeId))&&
            OpeningEnemyOffencePenaltyPerLevel>=0&&OpeningEnemyOffencePenaltyPerLevel<=10&&OpeningEnemyDefencePenaltyPerLevel>=0&&OpeningEnemyDefencePenaltyPerLevel<=10&&
            RenewalMaxHpPercent>=0&&RenewalMaxHpPercent<=100&&RenewalMaximumHeal>=0&&RenewalMaximumHeal<=1000&&RenewalDamagePercent>=0&&RenewalDamagePercent<=50&&
            Finite(WildExperienceMultiplier)&&WildExperienceMultiplier>0&&WildExperienceMultiplier<=5&&
            Finite(TrainerExperienceMultiplier)&&TrainerExperienceMultiplier>=1&&TrainerExperienceMultiplier<=5&&Finite(BossExperienceMultiplier)&&BossExperienceMultiplier>=1&&BossExperienceMultiplier<=10&&
            Finite(MinimumExperienceRatio)&&Finite(MaximumExperienceRatio)&&MinimumExperienceRatio>0&&MaximumExperienceRatio>=MinimumExperienceRatio&&MaximumExperienceRatio<=3&&
            Finite(CaptureBase)&&CaptureBase>=0&&CaptureBase<=1&&Finite(CaptureHpBonus)&&CaptureHpBonus>=0&&CaptureHpBonus<=1&&
            Finite(CaptureMatchMultiplier)&&CaptureMatchMultiplier>=1&&CaptureMatchMultiplier<=3&&
            Finite(CaptureResistancePenalty)&&CaptureResistancePenalty>=0&&CaptureResistancePenalty<=1&&Finite(CaptureMinimum)&&Finite(CaptureMaximum)&&CaptureMinimum>0&&CaptureMaximum<1&&CaptureMaximum>=CaptureMinimum&&
            FreePrismFloor>=1&&FreePrismFloor<=10&&PrismPrice>0&&RepeatWildCoins>=0&&RepeatTrainerCoins>=RepeatWildCoins&&RepeatBossCoins>=RepeatTrainerCoins&&MaxItemStack>=1&&MaxItemStack<=9999&&
            CampaignWildCoinStep>=0&&CampaignWildCoinStep<=100&&CampaignTrainerCoinStep>=CampaignWildCoinStep&&CampaignTrainerCoinStep<=100&&CampaignBossCoinStep>=CampaignTrainerCoinStep&&CampaignBossCoinStep<=100&&
            AegisElixirPrice>0&&AegisElixirPrice<=1000&&
            GuardianPrismReward>=0&&GuardianPrismReward<=1000&&LanternTonicReward>=0&&LanternTonicReward<=1000&&LanternVialReward>=0&&LanternVialReward<=1000&&
            GuardianFirstClearBonusCoins>=0&&GuardianFirstClearBonusCoins<=100000&&
            LanternCrystalReward>=0&&LanternCrystalReward<=1000&&
            ValidCodexRewards(CodexRewardCoins,int.MaxValue)&&ValidCodexRewards(CodexRewardPrisms,1000)&&ValidCodexRewards(CodexRewardCrystals,1000)&&
            ChampionChallengeCrystalReward>=0&&ChampionChallengeCrystalReward<=1000&&LegendaryChallengeCrystalReward>=ChampionChallengeCrystalReward&&LegendaryChallengeCrystalReward<=1000&&
            SuperbossChallengeCrystalReward>=LegendaryChallengeCrystalReward&&SuperbossChallengeCrystalReward<=1000&&
            WorldCompletionCrystalReward>=0&&WorldCompletionCrystalReward<=1000&&
            EvolutionTwo>=2&&EvolutionThree>EvolutionTwo&&EvolutionThree<=MonsterGrowth.MaxLevel&&TrainingBonusLevelOne>20&&TrainingBonusLevelTwo>TrainingBonusLevelOne&&TrainingBonusLevelTwo<=100&&
            ValidWildEvolutionWeights(WildEvolutionStageWeights)&&ValidCourseRules()&&ValidPostgameLevelBands()&&PostgameInvasionCycles>=0&&
            PostgameCoinsPerDifficultyTier>=0&&PostgameCoinsPerDifficultyTier<=100&&
            (PostgameObjectiveRotation==null||Array.TrueForAll(PostgameObjectiveRotation,objective=>objective.IsValid));

        private bool ValidCourseRules()
        {
            if (!ValidPopulationTargets() || !ValidObjectiveTargets() ||
                ObjectiveStepKinds == null || ObjectiveStepKinds.Length == 0 ||
                BackwardStepPercent < 0 || BackwardStepPercent > 100 || !Finite(MaxStepLegUnits) || MaxStepLegUnits < 20 ||
                !EndlessPopulation.IsValid || EndlessDepthsPerTeamMember < 1 || EndlessDepthsPerDifficultyTier < 1 ||
                EndlessChampionReserveStatPercent < 1 || EndlessChampionReserveStatPercent > 100 ||
                EndlessMaximumLevelBonus < 0 || EndlessMaximumLevelBonus > MonsterGrowth.MaxLevel || EndlessMilestoneDepths < 0 ||
                OriginChampionMasteryKitReward < 0 || OriginChampionMasteryKitReward > 10 ||
                EndlessStartObjectiveSteps < 2 || EndlessDepthsPerObjectiveStep < 1 || EndlessMaxObjectiveSteps < EndlessStartObjectiveSteps)
                return false;
            foreach (var kind in ObjectiveStepKinds)
                if (kind != ObjectiveStepKind.Npc && kind != ObjectiveStepKind.Wild && kind != ObjectiveStepKind.Trainer) return false;
            return true;
        }

        private bool ValidPopulationTargets()
        {
            var targets = CampaignPopulationTargets;
            if (targets == null || targets.Length == 0 || targets[0].Chapter != 1) return false;
            int previousChapter = 0;
            foreach (var target in targets)
            {
                if (!target.Population.IsValid || target.Chapter <= previousChapter || target.Chapter > CampaignChapterCount) return false;
                previousChapter = target.Chapter;
            }
            return true;
        }

        private bool ValidObjectiveTargets()
        {
            var targets = CampaignObjectiveTargets;
            if (targets == null || targets.Length == 0 || targets[0].Chapter != 1) return false;
            int previousChapter = 0;
            foreach (var target in targets)
            {
                if (target.Steps < 2 || target.Chapter <= previousChapter || target.Chapter > CampaignChapterCount) return false;
                previousChapter = target.Chapter;
            }
            return true;
        }

        public PostgameLevelBand PostgameLevelsForTier(int tier)
        {
            for (int i = PostgameLevelBands.Length - 1; i > 0; i--)
                if (tier >= PostgameLevelBands[i].FirstTier) return PostgameLevelBands[i];
            return PostgameLevelBands[0];
        }

        private bool ValidPostgameLevelBands()
        {
            if (PostgameLevelBands == null || PostgameLevelBands.Length == 0 || PostgameLevelBands[0].FirstTier != 1) return false;
            int lastTier = 0;
            foreach (var band in PostgameLevelBands)
            {
                if (band.FirstTier <= lastTier || band.MinimumLevel < 1 || band.MaximumLevel < band.MinimumLevel ||
                    band.MaximumLevel > MonsterGrowth.MaxLevel) return false;
                lastTier = band.FirstTier;
            }
            return true;
        }

        public static bool ValidWildEvolutionWeights(int[] weights)
        {
            // Existing habitats can still carry two unused weights for the retired forms.
            if (weights == null || (weights.Length != MonsterGrowth.MaxEvolutionStage && weights.Length != 5) || weights[0] <= 0) return false;
            foreach (int weight in weights) if (weight < 0 || weight > 10000) return false;
            return true;
        }
        private static int[] DefaultCampaignLevels(bool maximum)
        {
            var levels = new int[CampaignChapterCount];
            for (int world = 0; world < levels.Length; world++)
            {
                int boss = 12 + (int)Math.Round(88.0 * world / (CampaignChapterCount - 1), MidpointRounding.AwayFromZero);
                levels[world] = maximum ? boss : world == 0 ? 1 : Math.Max(1, boss - 8);
            }
            return levels;
        }

        // World-index access is retained for existing callers. Chapter-facing APIs below are one-based.
        public int CampaignMinimum(int world)=>CampaignMinimumLevels[Math.Max(0,Math.Min(CampaignMinimumLevels.Length-1,world))];
        public int CampaignMaximum(int world)=>CampaignMaximumLevels[Math.Max(0,Math.Min(CampaignMaximumLevels.Length-1,world))];
        public int CampaignBossLevel(int chapter) => CampaignMaximum(Math.Max(1, chapter) - 1);

        /// <summary>Shared level envelope for authored and newly generated campaign encounters.</summary>
        public int CampaignEncounterLevel(int chapter, NodeTrigger trigger, int offset = 0, bool elite = false)
        {
            int boss = CampaignBossLevel(chapter);
            if (trigger == NodeTrigger.Boss) return boss;
            int minimum = trigger == NodeTrigger.Trainer ? boss - (elite ? 2 : 5) : CampaignMinimum(Math.Max(1, chapter) - 1);
            int maximum = trigger == NodeTrigger.Trainer ? boss + (elite ? 2 : -1) : boss - 3;
            return (int)Math.Max(1, Math.Min(Math.Min(MonsterGrowth.MaxLevel, maximum), (long)minimum + offset));
        }

        public int CampaignCoins(int chapter, NodeTrigger trigger)
        {
            int world = Math.Max(1, Math.Min(CampaignChapterCount, chapter)) - 1;
            int coins = trigger == NodeTrigger.Boss ? RepeatBossCoins : trigger == NodeTrigger.Trainer ? RepeatTrainerCoins : RepeatWildCoins;
            int step = trigger == NodeTrigger.Boss ? CampaignBossCoinStep : trigger == NodeTrigger.Trainer ? CampaignTrainerCoinStep : CampaignWildCoinStep;
            return (int)Math.Min(int.MaxValue, coins + (long)world * step);
        }

        /// <summary>A chapter's Guardian first clear: the boss rate plus the one-time bonus, so a later Guardian never pays less than an earlier one.</summary>
        public int CampaignGuardianCoins(int chapter) =>
            (int)Math.Min(int.MaxValue, (long)CampaignCoins(chapter, NodeTrigger.Boss) + GuardianFirstClearBonusCoins);
        public GameplayPopulation CampaignPopulationFor(int chapter, MapDefinition map)
        {
            if (map == null || chapter < 1) throw new ArgumentException("A population budget needs its map and Atlas chapter.");
            if (map.OverrideGameplayPopulation || map.IsEndless)
            {
                var population = map.OverrideGameplayPopulation ? map.GameplayPopulationOverride : EndlessPopulation;
                if (!population.IsValid) throw new InvalidOperationException("Invalid population budget for " + map.Id + ".");
                return population;
            }
            if (!ValidPopulationTargets())
                throw new InvalidOperationException("Campaign population targets must have valid counts and ascending Atlas chapters from Chapter 1.");
            var targets = CampaignPopulationTargets;
            for (int i = 1; i < targets.Length; i++)
            {
                var right = targets[i];
                if (chapter > right.Chapter) continue;
                var left = targets[i - 1];
                double fraction = (double)(chapter - left.Chapter) / (right.Chapter - left.Chapter);
                int Mix(int low, int high) => (int)Math.Round(low + (high - (double)low) * fraction, MidpointRounding.AwayFromZero);
                return new GameplayPopulation(Mix(left.Population.WildCount, right.Population.WildCount),
                    Mix(left.Population.TrainerCount, right.Population.TrainerCount), Mix(left.Population.ChestCount, right.Population.ChestCount));
            }
            return targets[targets.Length - 1].Population;
        }

        /// <summary>HUD steps of a campaign world, counting its Guardian.</summary>
        public int ObjectiveStepsFor(int chapter, MapDefinition map)
        {
            if (map == null || chapter < 1) throw new ArgumentException("An objective budget needs its map and Atlas chapter.");
            if (map.ObjectiveStepsOverride > 0) return Math.Max(2, map.ObjectiveStepsOverride);
            if (!ValidObjectiveTargets())
                throw new InvalidOperationException("Campaign objective targets need two or more steps and ascending Atlas chapters from Chapter 1.");
            var targets = CampaignObjectiveTargets;
            for (int i = 1; i < targets.Length; i++)
            {
                if (chapter > targets[i].Chapter) continue;
                var left = targets[i - 1];
                double fraction = (double)(chapter - left.Chapter) / (targets[i].Chapter - left.Chapter);
                return (int)Math.Round(left.Steps + (targets[i].Steps - (double)left.Steps) * fraction, MidpointRounding.AwayFromZero);
            }
            return targets[targets.Length - 1].Steps;
        }

        /// <summary>Route steps of a convergence, counting its Champion; the count rises one step every few convergences.</summary>
        public int EndlessObjectiveStepsFor(int depth) => (int)Math.Min(Math.Max(2, EndlessMaxObjectiveSteps),
            (long)Math.Max(2, EndlessStartObjectiveSteps) + Math.Max(0, depth) / Math.Max(1, EndlessDepthsPerObjectiveStep));

        public int GuardianReadyLevel(int world) => Math.Max(1, CampaignMaximum(world) - (world == 0 ? 1 : GuardianReadyGap));
        /// <summary>The lead's level after the first Guardian win in <paramref name="world"/>, ready for the next world's chapter duel.</summary>
        public int CampaignArrivalLevel(int world) => world + 1 < CampaignMinimumLevels.Length
            ? Math.Min(MonsterGrowth.MaxLevel - 1, CampaignMinimum(world + 1) + NextWorldArrivalOffset) : MonsterGrowth.MaxLevel - 1;
        private bool ValidCampaignRanges()
        {
            if(CampaignMinimumLevels==null||CampaignMaximumLevels==null||CampaignMinimumLevels.Length!=CampaignChapterCount||CampaignMaximumLevels.Length!=CampaignChapterCount||CampaignMinimumLevels[0]!=1)return false;
            for(int i=0;i<CampaignChapterCount;i++)if(CampaignMinimumLevels[i]<1||CampaignMaximumLevels[i]<CampaignMinimumLevels[i]||CampaignMaximumLevels[i]>100||i>0&&(CampaignMinimumLevels[i]<CampaignMinimumLevels[i-1]||CampaignMaximumLevels[i]<=CampaignMaximumLevels[i-1]))return false;
            return true;
        }
        private bool ValidExperienceMilestones()
        {
            if(FirstClearExperienceMilestones==null)return false;
            for(int i=0;i<FirstClearExperienceMilestones.Length;i++)
            {
                var milestone=FirstClearExperienceMilestones[i];
                if(milestone==null||!milestone.IsValid)return false;
                for(int j=0;j<i;j++)
                    if(FirstClearExperienceMilestones[j].MapId==milestone.MapId&&FirstClearExperienceMilestones[j].NodeId==milestone.NodeId)return false;
            }
            return true;
        }
        private static bool ValidCodexRewards(int[] rewards,int maximum)
        {
            if(rewards==null||rewards.Length!=8)return false;
            foreach(int reward in rewards)if(reward<0||reward>maximum)return false;
            return true;
        }
        private static bool Finite(double value)=>!double.IsNaN(value)&&!double.IsInfinity(value);
        public int AllocationBonus(int scaled,int points)
        {
            if(scaled<=0||points<=0)return 0;
            double maximum=(double)scaled*MaximumAllocationBonus;
            int cap=(int)Math.Min(int.MaxValue,Math.Floor(maximum));
            // A positive configured budget admits a useful first point. Later gains
            // remain integer-quantized; the UI quotes the actual next-point delta.
            if(cap<=0)return 0;
            int curved=(int)Math.Min(int.MaxValue,Math.Round(maximum*points/(points+(double)AllocationSoftCap),MidpointRounding.AwayFromZero));
            return Math.Min(cap,Math.Max(1,curved));
        }
        public int RepeatCoins(bool trainer,bool boss)=>boss?RepeatBossCoins:trainer?RepeatTrainerCoins:RepeatWildCoins;
        public MonsterStats EnemyStats(MapDefinition map, MapNodeDefinition node, MonsterDefinition monster, int level,
            EnemyStrategy? strategy = null, int? difficulty = null, int stage = 0)
        {
            var stats = EnemyStats(monster, level, strategy ?? node.Strategy, difficulty ?? node.DifficultyTier, stage);
            if (map.Id == OpeningEnemyMapId && node.Id == OpeningEnemyNodeId && node.Trigger == NodeTrigger.Wild &&
                !node.RequiresCapture && (strategy ?? node.Strategy) == EnemyStrategy.Balanced && (difficulty ?? node.DifficultyTier) == 0)
            {
                int grace = Math.Max(0, OpeningEnemyGraceLevels + 1 - MonsterGrowth.ClampLevel(level));
                stats = new MonsterStats(OpeningStat(stats.MaxHp, OpeningEnemyHpPenaltyPerLevel, grace),
                    OpeningStat(stats.Offence, OpeningEnemyOffencePenaltyPerLevel, grace),
                    OpeningStat(stats.Defence, OpeningEnemyDefencePenaltyPerLevel, grace), stats.CriticalChance);
            }
            if (node.Trigger == NodeTrigger.Trainer || node.Trigger == NodeTrigger.Boss)
            {
                foreach (var budget in map.ChallengeBudgets ?? Array.Empty<EncounterStatBudget>())
                    if (budget != null && budget.NodeId == node.Id)
                        return new MonsterStats(ScalePercent(stats.MaxHp, budget.HpPercent), ScalePercent(stats.Offence, budget.OffencePercent),
                            budget.DefencePercent <= 0 ? stats.Defence : ScalePercent(stats.Defence, budget.DefencePercent),
                            stats.CriticalChance);
            }
            if (node.Trigger != NodeTrigger.Wild || node.RequiresCapture || node.Strategy != EnemyStrategy.Balanced ||
                node.DifficultyTier != 0 || map.CommonWildBaseHpCap <= 0)
                return stats;

            // HP follows attack growth so an on-level ordinary encounter keeps roughly the same number of hits.
            int hp = Math.Min(stats.MaxHp, MonsterGrowth.ScaleAttack(map.CommonWildBaseHpCap, level));
            int offence = ScalePercent(stats.Offence, map.CommonWildOffencePercent);
            return new MonsterStats(hp, offence, stats.Defence, stats.CriticalChance);
        }
        private static int ScalePercent(int value, int percent) => (int)((long)value * Math.Max(1, Math.Min(100, percent)) / 100);

        internal MonsterStats ScaleOriginChampionReserve(MonsterStats stats) => new MonsterStats(
            Math.Max(1, ScalePercent(stats.MaxHp, EndlessChampionReserveStatPercent)),
            Math.Max(1, ScalePercent(stats.Offence, EndlessChampionReserveStatPercent)),
            ScalePercent(stats.Defence, EndlessChampionReserveStatPercent), stats.CriticalChance);

        internal int SpecializationDefenceBonus(int spentDefence) =>
            Math.Min(DefenceSpecializationPoints, Math.Max(0, Math.Max(0, spentDefence) - DefenceSpecializationStart)) *
            DefenceSpecializationBonus;

        internal float SpecializationCriticalBonus(int spent) =>
            Math.Min(CriticalSpecializationPoints, Math.Max(0, Math.Max(0, spent) - CriticalSpecializationStart)) *
            CriticalSpecializationBonusBasisPoints * .0001f;

        public MonsterStats EnemyStats(MonsterDefinition monster,int level,EnemyStrategy strategy,int tier,int stage=0)
        {
            int budget=(int)Math.Round(MonsterGrowth.PointBudget(level,Math.Max(1,monster.EvolutionFront?.Length??1))*Math.Min(1.25,EnemyTrainingFraction+Math.Max(0,Math.Min(5,tier))*.04));
            return MonsterStats.For(monster, level, EnemyAllocation(budget, strategy), stage, applyTrainingSpecialization: false);
        }

        internal static StatAllocation EnemyAllocation(int budget, EnemyStrategy strategy)
        {
            int offence = strategy == EnemyStrategy.Aggressive ? 55 : strategy == EnemyStrategy.Guardian ? 20 : 35;
            int defence = strategy == EnemyStrategy.Guardian ? 45 : 25;
            int hp = 90 - offence - defence;
            var allocation = new StatAllocation();
            // Assign each new point to the largest cumulative deficit. Recomputing from the same
            // prefix never removes an earlier point when a level or difficulty budget grows.
            for (int point = 1; point <= budget; point++)
            {
                int best = hp * point - allocation.Hp * 100;
                MonsterStat selected = MonsterStat.Hp;
                int score = offence * point - allocation.Offence * 100;
                if (score > best) { best = score; selected = MonsterStat.Offence; }
                score = defence * point - allocation.Defence * 100;
                if (score > best) { best = score; selected = MonsterStat.Defence; }
                if (10 * point - allocation.Critical * 100 > best) selected = MonsterStat.Critical;
                switch (selected)
                {
                    case MonsterStat.Offence: allocation.Offence++; break;
                    case MonsterStat.Defence: allocation.Defence++; break;
                    case MonsterStat.Critical: allocation.Critical++; break;
                    default: allocation.Hp++; break;
                }
            }
            return allocation;
        }
        private static int OpeningStat(int value,int penalty,int grace)=>(int)Math.Max(value==0?0:1,(long)value*Math.Max(10,100-penalty*grace)/100);
    }
}

using System;
using System.IO;
using System.Text;
using UnityEngine;

namespace Aevareth.Core
{
    /// <summary>Stores journey choices at an explicitly owned file path.</summary>
    public sealed class JourneyProfileStore
    {
        [Serializable]
        private sealed class ProfileData
        {
            public int version;
            public string characterId;
            public string starterId;
            public string characterName;
            public int characterAge;
            public int onboardingStage;
            public int tutorialPage;
            public int homeTutorialStatus;
            public int homeTutorialStep;
            // Version 5: battle, capture and item lessons.
            public int battleTutorialStatus;
            public int battleTutorialStep;
            public int captureTutorialStatus;
            public int captureTutorialStep;
            public bool itemTutorialsOffered;
            public int itemTutorialsSeen;
            // Version 6: contextual monster management and level-up lessons.
            public int monsterManagementTutorialStatus;
            public int monsterManagementTutorialStep;
            public int levelUpTutorialStatus;
            public int levelUpTutorialStep;
        }

        public string FilePath { get; }
        public string LastLoadError {get;private set;}=string.Empty;
        private int _loadedVersion;

        public JourneyProfileStore(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath))
                throw new ArgumentException("A profile file path is required.", nameof(filePath));

            FilePath = Path.GetFullPath(filePath);
        }

        public JourneyProfile Load()
        {
            LastLoadError=string.Empty;
            _loadedVersion = 0;
            if (!File.Exists(FilePath))
                return new JourneyProfile();

            // Read failures reach the owner; malformed data stays untouched for recovery.
            string json = File.ReadAllText(FilePath, Encoding.UTF8);
            try
            {
                ProfileData data = JsonUtility.FromJson<ProfileData>(json);
                if (data == null || data.version<1 || data.version>JourneyProfile.CurrentSchemaVersion)
                {LastLoadError="The saved journey format could not be read. The original file has been preserved.";return new JourneyProfile();}
                _loadedVersion = data.version;

                // Legacy choices remain intact until the owner explicitly saves the missing details.
                JourneyProfile profile=data.version == 1
                    ? new JourneyProfile(data.characterId, data.starterId)
                    : new JourneyProfile(data.characterId, data.starterId, data.characterName, data.characterAge);
                if(data.version<3)
                {
                    // Established journeys must not be forced through newly added onboarding.
                    var stage=profile.HasCharacter&&!string.IsNullOrEmpty(profile.StarterId)?JourneyOnboardingStage.Complete:
                        profile.HasCharacterDetails?JourneyOnboardingStage.StarterSelection:JourneyOnboardingStage.CharacterSelection;
                    return new JourneyProfile(profile.CharacterId,profile.StarterId,profile.CharacterName,profile.CharacterAge,stage,0,
                        stage==JourneyOnboardingStage.Complete?HomeTutorialStatus.NotOffered:HomeTutorialStatus.Pending);
                }
                var onboarding=(JourneyOnboardingStage)data.onboardingStage;
                // Version 3 predates the Home tutorial: established journeys keep it as an optional replay only.
                var home=data.version<4?(onboarding==JourneyOnboardingStage.Complete?HomeTutorialStatus.NotOffered:HomeTutorialStatus.Pending):(HomeTutorialStatus)data.homeTutorialStatus;
                if(data.version<5)
                {
                    // Version 4 predates the battle, capture and item lessons. A journey still owing the Home tutorial has not
                    // adventured yet, so it receives them; every other established journey keeps its familiar battles.
                    var owed=home==HomeTutorialStatus.Pending?HomeTutorialStatus.Pending:HomeTutorialStatus.NotOffered;
                    return new JourneyProfile(data.characterId,data.starterId,data.characterName,data.characterAge,onboarding,data.tutorialPage,home,data.version<4?0:data.homeTutorialStep,
                        owed,0,owed,0,owed==HomeTutorialStatus.Pending,0,owed,0,owed,0);
                }
                var management=data.version<6
                    ?(home==HomeTutorialStatus.Pending?HomeTutorialStatus.Pending:HomeTutorialStatus.NotOffered)
                    :(HomeTutorialStatus)data.monsterManagementTutorialStatus;
                var levelUp=data.version<6
                    ?(home==HomeTutorialStatus.Pending?HomeTutorialStatus.Pending:HomeTutorialStatus.NotOffered)
                    :(HomeTutorialStatus)data.levelUpTutorialStatus;
                return new JourneyProfile(data.characterId,data.starterId,data.characterName,data.characterAge,onboarding,data.tutorialPage,home,data.homeTutorialStep,
                    (HomeTutorialStatus)data.battleTutorialStatus,data.battleTutorialStep,(HomeTutorialStatus)data.captureTutorialStatus,data.captureTutorialStep,
                    data.itemTutorialsOffered,data.itemTutorialsSeen,management,
                    data.version<6?0:data.monsterManagementTutorialStep,levelUp,data.version<6?0:data.levelUpTutorialStep);
            }
            catch (ArgumentException)
            {
                LastLoadError="The saved journey could not be read. The original file has been preserved.";
                return new JourneyProfile();
            }
        }

        public void Save(JourneyProfile profile)
        {
            if (profile == null)
                throw new ArgumentNullException(nameof(profile));

            string directory = Path.GetDirectoryName(FilePath);
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);

            var data = new ProfileData
            {
                version = profile.SchemaVersion,
                characterId = profile.CharacterId,
                starterId = profile.StarterId,
                characterName = profile.CharacterName,
                characterAge = profile.CharacterAge,
                onboardingStage=(int)profile.OnboardingStage,
                tutorialPage=profile.TutorialPage,
                homeTutorialStatus=(int)profile.HomeTutorial,
                homeTutorialStep=profile.HomeTutorialStep,
                battleTutorialStatus=(int)profile.BattleTutorial,
                battleTutorialStep=profile.BattleTutorialStep,
                captureTutorialStatus=(int)profile.CaptureTutorial,
                captureTutorialStep=profile.CaptureTutorialStep,
                itemTutorialsOffered=profile.ItemTutorialsOffered,
                itemTutorialsSeen=profile.ItemTutorialsSeen,
                monsterManagementTutorialStatus=(int)profile.MonsterManagementTutorial,
                monsterManagementTutorialStep=profile.MonsterManagementTutorialStep,
                levelUpTutorialStatus=(int)profile.LevelUpTutorial,
                levelUpTutorialStep=profile.LevelUpTutorialStep
            };
            string temporaryPath = JourneyFileReplacement.TemporarySiblingPath(FilePath);
            try
            {
                using (var stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write,
                           FileShare.None))
                {
                    using (var writer = new StreamWriter(stream, new UTF8Encoding(false), 1024, true))
                    {
                        writer.Write(JsonUtility.ToJson(data, true));
                        writer.Flush();
                    }
                    stream.Flush(true);
                }

                if (File.Exists(FilePath))
                {
                    // Migration/corruption evidence is retained independently of the bounded routine copies.
                    var previous = new JourneyProfileStore(FilePath);
                    previous.Load();
                    if (!string.IsNullOrEmpty(previous.LastLoadError)) JourneyFileReplacement.BackupRetained(FilePath, "corrupt");
                    else if (previous._loadedVersion != JourneyProfile.CurrentSchemaVersion)
                        JourneyFileReplacement.BackupRetained(FilePath, "migration");
                    else JourneyFileReplacement.BackupAutosave(FilePath);
                    try
                    {
                        JourneyFileReplacement.ReplaceExisting(temporaryPath, FilePath);
                    }
                    catch (PlatformNotSupportedException exception)
                    {
                        throw new IOException("Atomic profile replacement is unavailable. The previous journey has been preserved.", exception);
                    }
                }
                else
                {
                    File.Move(temporaryPath, FilePath);
                }
                LastLoadError = string.Empty;
                _loadedVersion = profile.SchemaVersion;
            }
            finally
            {
                try
                {
                    if (File.Exists(temporaryPath))
                        File.Delete(temporaryPath);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }
}

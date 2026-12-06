using System;
using System.IO;

namespace Aevareth.Core
{
    /// <summary>Why a portable-save operation did not complete. Messages stay player-safe (no paths).</summary>
    public enum SaveProblem
    {
        None,
        Canceled,
        NoSave,
        Missing,
        TooLarge,
        NotASave,
        Corrupted,
        Incompatible,
        WrongEnvironment,
        InvalidProgress,
        StorageFailure,
        RolledBack
    }

    public sealed class SaveOperationResult
    {
        public bool Success => Problem == SaveProblem.None;
        public SaveProblem Problem { get; }
        public string Message { get; }
        public SavePreview Preview { get; }
        public bool RollbackFailed { get; }

        public SaveOperationResult(SavePreview preview = null)
        { Problem = SaveProblem.None; Message = string.Empty; Preview = preview; }

        public SaveOperationResult(SaveProblem problem, string message, bool rollbackFailed = false)
        { Problem = problem; Message = message ?? string.Empty; RollbackFailed = rollbackFailed; }

        public override string ToString() => Success ? "OK" : Problem + ": " + Message;
    }

    /// <summary>What the player sees before replacing progress: derived from the validated documents.</summary>
    public sealed class SavePreview
    {
        public string CharacterName { get; }
        public string WorldId { get; }
        public string WorldName { get; }
        public DateTime? ExportedUtc { get; }
        public int FormatVersion { get; }
        public bool HasWorldProgress { get; }

        public SavePreview(string characterName, string worldId, DateTime? exportedUtc, int formatVersion, bool hasWorldProgress)
        {
            CharacterName = string.IsNullOrWhiteSpace(characterName) ? "New adventurer" : characterName.Trim();
            WorldId = worldId ?? string.Empty;
            WorldName = PortableJourneySaves.WorldDisplayName(WorldId);
            ExportedUtc = exportedUtc;
            FormatVersion = formatVersion;
            HasWorldProgress = hasWorldProgress;
        }

        public string ExportedText => ExportedUtc.HasValue
            ? ExportedUtc.Value.ToLocalTime().ToString("yyyy-MM-dd HH:mm") : "Unknown date";

        public string Summary => CharacterName + "\n" + WorldName + "\nExported " + ExportedText;
    }

    public sealed class AutosaveStatus
    {
        public bool HasSave { get; }
        public bool Healthy { get; }
        public DateTime? LastSavedUtc { get; }
        public string Message { get; }

        public AutosaveStatus(bool hasSave, bool healthy, DateTime? lastSavedUtc, string message)
        { HasSave = hasSave; Healthy = healthy; LastSavedUtc = lastSavedUtc; Message = message; }
    }

    /// <summary>One journey storage root. The default is the player's; tests supply isolated directories.</summary>
    public sealed class SaveLocation
    {
        public string Directory { get; }
        public string ProfilePath { get; }
        public string WorldPath { get; }
        public bool IsTestSession { get; }
        /// <summary>Re-reads the live documents into the running session; returns an error or empty.</summary>
        public Func<string> Reload { get; }
        // Explicit temporary-location tests can fail a storage boundary without touching real saves.
        internal Action<string> BeforeFileOperation { get; }

        public string BackupRoot => Path.Combine(Directory, "SaveBackups");
        public string JournalPath => Path.Combine(BackupRoot, "pending-transaction.json");

        public SaveLocation(string directory, bool isTestSession, Func<string> reload = null)
        {
            if (string.IsNullOrWhiteSpace(directory)) throw new ArgumentException("A save directory is required.", nameof(directory));
            Directory = Path.GetFullPath(directory);
            ProfilePath = Path.Combine(Directory, "journey-profile.json");
            WorldPath = Path.Combine(Directory, "world-progress.json");
            IsTestSession = isTestSession;
            Reload = reload;
        }

        internal SaveLocation(string directory, bool isTestSession, Func<string> reload, Action<string> beforeFileOperation)
            : this(directory, isTestSession, reload) => BeforeFileOperation = beforeFileOperation;

        /// <summary>The current player's storage and portable-save environment.</summary>
        public static SaveLocation Default
        {
            get
            {
                bool test = false;
#if UNITY_EDITOR
                test = JourneySavePaths.IsTestSession;
#elif UNITY_ANDROID && AEVARETH_ANDROID_CHEAT_TEST
                test = AndroidCheatTestBootstrap.IsTestPackage;
#endif
                return new SaveLocation(JourneySavePaths.DirectoryPath, test, ReloadRunningSession);
            }
        }

        private static string ReloadRunningSession()
        {
            var root = AppRoot.Instance;
            if (root == null) return string.Empty;
            root.ReloadJourneyFromDisk(true);
            if (!string.IsNullOrEmpty(root.ProfileLoadError)) return root.ProfileLoadError;
            return root.World.LastError ?? string.Empty;
        }
    }
}

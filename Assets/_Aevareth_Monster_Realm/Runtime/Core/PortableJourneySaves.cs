using System;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Aevareth.Adventure;
using UnityEngine;

namespace Aevareth.Core
{
    /// <summary>
    /// Portable (.aevsave), versioned export/import of the two canonical journey documents, plus the
    /// New Game and backup-restore transactions. It reuses JourneyProfileStore and WorldSession for
    /// validation and never changes the automatic-save formats.
    /// </summary>
    public static class PortableJourneySaves
    {
        public const string Extension = "aevsave";
        public const int Format = 1;
        public const int MaximumBytes = 8 * 1024 * 1024;
        private const string ProfileName = "journey-profile.json";
        private const string WorldName = "world-progress.json";
        private const string BackupMarker = "backup.complete";
        private const string EmptyDigest = "empty";
        internal const string RecoveryPendingMessage = "Your saved journey needs recovery. Restart to retry; your backup has been preserved.";

        [Serializable]
        private sealed class Package
        {
            public int format;
            public string createdUtc;
            public bool testSession;
            public string appVersion;
            public int profileVersion;
            public int worldVersion;
            public string characterName;
            public string worldId;
            public string profile;
            public string world;
            public string digest;
        }

        [Serializable] private sealed class ProfileProbe { public int version; public string characterName; }
        [Serializable] private sealed class WorldProbe { public int version; public string currentMapId; }
        [Serializable] private sealed class Journal
        {
            public int format;
            public string backup, expectedDigest, kind;
            public bool emptyOriginal, committed;
        }
        [Serializable] private sealed class BackupManifest
        {
            public int format;
            public bool hasProfile, hasWorld;
            public string digest;
        }

        private sealed class SaveFileException : Exception
        {
            public SaveProblem Problem { get; }
            public SaveFileException(SaveProblem problem, string message) : base(message) { Problem = problem; }
        }

        // ---- Default-location conveniences used by UI -------------------------------------------------
        public static bool HasLocalSave => HasSave(SaveLocation.Default);
        public static string SuggestedName => SuggestName(SaveLocation.Default.IsTestSession);

        public static string SuggestName(bool testSession) =>
            (testSession ? "Aevareth_TestSave_" : "Aevareth_Save_") +
            DateTime.Now.ToString("yyyy-MM-dd_HHmm", CultureInfo.InvariantCulture) + "." + Extension;

        public static bool HasSave(SaveLocation where) =>
            File.Exists(where.ProfilePath) || File.Exists(where.WorldPath);

        public static string WorldDisplayName(string worldId)
        {
            if (string.IsNullOrWhiteSpace(worldId)) return "Journey beginning";
            var words = worldId.Replace('_', '-').Split(new[] { '-', ' ' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < words.Length; i++)
                words[i] = char.ToUpperInvariant(words[i][0]) + words[i].Substring(1);
            return string.Join(" ", words);
        }

        // ---- Autosave status -----------------------------------------------------------------------
        public static AutosaveStatus GetAutosaveStatus(SaveLocation where)
        {
            bool blocked = !string.IsNullOrEmpty(RecoveryError(where));
            var root = AppRoot.Instance;
            if (!blocked && root != null && SamePath(where.ProfilePath, JourneySavePaths.ProfilePath))
            {
                var world = root.World;
                blocked = !string.IsNullOrEmpty(root.ProfileLoadError) || !world.CanReadPersistedProgress;
                if (!blocked && world.LastSaveWriteFailed)
                    return new AutosaveStatus(HasSave(where), false, null, "The latest autosave failed. Previous progress was kept.");
            }
            if (blocked)
                return new AutosaveStatus(HasSave(where), false, null, "Autosave paused: saved data needs attention");
            DateTime? last = null;
            foreach (string path in new[] { where.ProfilePath, where.WorldPath })
                if (File.Exists(path))
                {
                    DateTime t = File.GetLastWriteTimeUtc(path);
                    if (!last.HasValue || t > last.Value) last = t;
                }
            return last.HasValue
                ? new AutosaveStatus(true, true, last, "Autosave on - saved " + last.Value.ToLocalTime().ToString("MMM d, HH:mm", CultureInfo.InvariantCulture))
                : new AutosaveStatus(false, true, null, "Autosave on - no progress saved yet");
        }

        // ---- Export ----------------------------------------------------------------------------------
        public static SaveOperationResult Export(string destination) => Export(SaveLocation.Default, destination);

        public static SaveOperationResult Export(SaveLocation where, string destination)
        {
            try
            {
                string recoveryError = RecoveryError(where);
                if (!string.IsNullOrEmpty(recoveryError)) throw new SaveFileException(SaveProblem.StorageFailure, recoveryError);
                if (string.IsNullOrWhiteSpace(destination)) throw new SaveFileException(SaveProblem.StorageFailure, "Choose where to save the file.");
                if (!File.Exists(where.ProfilePath)) throw new SaveFileException(SaveProblem.NoSave, "There is no saved journey to export yet.");
                string full = Path.GetFullPath(destination);
                if (SamePath(full, where.ProfilePath) || SamePath(full, where.WorldPath))
                    throw new SaveFileException(SaveProblem.StorageFailure, "A save cannot be exported over the active game save.");

                // Recovery must be settled before independently valid documents are trusted as one journey.
                byte[] profile = File.ReadAllBytes(where.ProfilePath);
                byte[] world = File.Exists(where.WorldPath) ? File.ReadAllBytes(where.WorldPath) : Array.Empty<byte>();
                SavePreview preview = ValidateDocuments(where, profile, world, null);
                var package = new Package
                {
                    format = Format,
                    createdUtc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture),
                    testSession = where.IsTestSession,
                    appVersion = Application.version,
                    profileVersion = JourneyProfile.CurrentSchemaVersion,
                    worldVersion = ProbeWorldVersion(world),
                    characterName = preview.CharacterName,
                    worldId = preview.WorldId,
                    profile = Convert.ToBase64String(profile),
                    world = Convert.ToBase64String(world),
                    digest = Digest(profile, world)
                };
                byte[] payload = Encoding.UTF8.GetBytes(JsonUtility.ToJson(package, true));
                if (payload.Length > MaximumBytes) throw new SaveFileException(SaveProblem.TooLarge, "The save is too large to export.");
                WriteAtomic(full, payload);
                return new SaveOperationResult(preview);
            }
            catch (Exception ex) { return Fail(ex, "The save could not be exported."); }
        }

        // ---- Preview / import -----------------------------------------------------------------------
        public static SaveOperationResult ReadPreview(string source) => ReadPreview(SaveLocation.Default, source);

        public static SaveOperationResult ReadPreview(SaveLocation where, string source)
        {
            try { return new SaveOperationResult(ReadPackage(where, source, out _, out _)); }
            catch (Exception ex) { return Fail(ex, "The save file could not be read."); }
        }

        public static SaveOperationResult Import(string source) => Import(SaveLocation.Default, source);

        public static SaveOperationResult Import(SaveLocation where, string source)
        {
            byte[] profile, world; SavePreview preview;
            try { preview = ReadPackage(where, source, out profile, out world); }
            catch (Exception ex) { return Fail(ex, "The save file could not be read."); }
            var result = Apply(where, "before-import", Digest(profile, world), profile, world);
            return result.Success ? new SaveOperationResult(preview) : result;
        }

        // ---- New game ---------------------------------------------------------------------------------
        public static SaveOperationResult StartNew() => StartNew(SaveLocation.Default);

        public static SaveOperationResult StartNew(SaveLocation where) =>
            Apply(where, "before-new", EmptyDigest, null, null);

        // ---- Backups ----------------------------------------------------------------------------------
        public static string[] ListBackups(SaveLocation where)
        {
            if (!Directory.Exists(where.BackupRoot)) return Array.Empty<string>();
            var names = new System.Collections.Generic.List<string>();
            foreach (string dir in Directory.GetDirectories(where.BackupRoot))
                if (File.Exists(Path.Combine(dir, BackupMarker))) names.Add(Path.GetFileName(dir));
            names.Sort(StringComparer.Ordinal);
            names.Reverse();
            return names.ToArray();
        }

        /// <summary>Restores a retained backup folder through the same all-or-nothing transaction.</summary>
        public static SaveOperationResult RestoreBackup(SaveLocation where, string backupName)
        {
            try
            {
                if (!ValidBackupName(backupName))
                    throw new SaveFileException(SaveProblem.Missing, "That backup does not exist.");
                string dir = Path.Combine(where.BackupRoot, backupName);
                if (!File.Exists(Path.Combine(dir, BackupMarker))) throw new SaveFileException(SaveProblem.Missing, "That backup does not exist.");
                ReadBackup(dir, out byte[] profile, out byte[] world);
                if (profile == null) throw new SaveFileException(SaveProblem.Missing, "That backup holds no journey profile.");
                ValidateDocuments(where, profile, world ?? Array.Empty<byte>(), null);
                return Apply(where, "before-restore", Digest(profile, world ?? Array.Empty<byte>()), profile, world);
            }
            catch (Exception ex) { return Fail(ex, "The backup could not be restored."); }
        }

        // ---- Interrupted transaction recovery ---------------------------------------------------------
        /// <summary>
        /// Call before the live documents are read. If a previous import/new-game stopped part-way, the
        /// retained backup is restored unless the transaction has durably committed. Older journals
        /// retain their historical intended-digest recovery rule.
        /// </summary>
        public static bool RecoverInterruptedTransaction(SaveLocation where)
        {
            try
            {
                var journal = ReadJournal(where);
                if (!ValidJournal(journal)) return false;
                if (JournalCommitted(where, journal))
                {
                    where.BeforeFileOperation?.Invoke("recovery-journal-delete");
                    File.Delete(where.JournalPath);
                    return false;
                }
                if (journal.emptyOriginal) RestoreDocuments(where, null, null);
                else RestoreFromBackup(where, Path.Combine(where.BackupRoot, journal.backup));
                where.BeforeFileOperation?.Invoke("recovery-journal-delete");
                File.Delete(where.JournalPath);
                return true;
            }
            catch (Exception ex) when (ex is IOException || ex is InvalidDataException || ex is UnauthorizedAccessException || ex is ArgumentException)
            {
                Debug.LogWarning("An interrupted save operation could not be recovered yet: " + ex.Message);
                return false;
            }
        }

        /// <summary>A committed journal awaiting cleanup is safe to load; an unfinished or unreadable one is not.</summary>
        internal static string RecoveryError(SaveLocation where)
        {
            try
            {
                var journal = ReadJournal(where);
                if (journal == null) return string.Empty;
                // A legacy digest only proves commitment while these exact documents remain in place.
                if (ValidJournal(journal) && journal.committed)
                    return string.Empty;
            }
            catch (Exception exception) when (exception is IOException || exception is InvalidDataException || exception is UnauthorizedAccessException || exception is ArgumentException) { }
            return RecoveryPendingMessage;
        }

        private static Journal ReadJournal(SaveLocation where)
        {
            // File.Exists also returns false for unreadable files. Only an absent path means no transaction.
            try
            {
                return JsonUtility.FromJson<Journal>(File.ReadAllText(where.JournalPath, Encoding.UTF8)) ??
                    throw new InvalidDataException("The save recovery journal is invalid.");
            }
            catch (FileNotFoundException) { return null; }
            catch (DirectoryNotFoundException) { return null; }
        }

        private static bool ValidJournal(Journal journal)
        {
            if (journal == null || journal.format < 0 || journal.format > 1 || !ValidDigest(journal.expectedDigest)) return false;
            if (journal.format == 0) return !journal.emptyOriginal && !journal.committed && ValidBackupName(journal.backup);
            return journal.emptyOriginal ? string.IsNullOrEmpty(journal.backup) : ValidBackupName(journal.backup);
        }

        private static bool JournalCommitted(SaveLocation where, Journal journal) =>
            journal.format == 1 ? journal.committed : LiveDigest(where) == journal.expectedDigest;

        private static bool ValidDigest(string value)
        {
            if (value == EmptyDigest) return true;
            if (value == null || value.Length != 64) return false;
            foreach (char digit in value)
                if (!(digit >= '0' && digit <= '9') && !(digit >= 'a' && digit <= 'f') && !(digit >= 'A' && digit <= 'F')) return false;
            return true;
        }

        // ---- Transaction core ---------------------------------------------------------------------------
        private static SaveOperationResult Apply(SaveLocation where, string label, string expectedDigest, byte[] profile, byte[] world)
        {
            string backup = null;
            bool journaled = false, mutationStarted = false, committed = false;
            try
            {
                var previousJournal = ReadJournal(where);
                if (previousJournal != null)
                {
                    if (!ValidJournal(previousJournal) || !JournalCommitted(where, previousJournal))
                        throw new SaveFileException(SaveProblem.StorageFailure, RecoveryPendingMessage);
                    where.BeforeFileOperation?.Invoke("recovery-journal-delete");
                    DeleteIfExists(where.JournalPath);
                }
                // Read both originals before preparing a backup. No preparation failure may alter live files.
                byte[] originalProfile = ReadIfExists(where.ProfilePath), originalWorld = ReadIfExists(where.WorldPath);
                bool hadSave = originalProfile != null || originalWorld != null;
                if (hadSave)
                {
                    backup = Path.Combine(where.BackupRoot, label + "-" + DateTime.UtcNow.ToString("yyyyMMddTHHmmssfff", CultureInfo.InvariantCulture) + "-" + Guid.NewGuid().ToString("N").Substring(0, 8));
                    Directory.CreateDirectory(backup);
                    where.BeforeFileOperation?.Invoke("backup-profile");
                    if (originalProfile != null) WriteAtomic(Path.Combine(backup, ProfileName), originalProfile);
                    where.BeforeFileOperation?.Invoke("backup-world");
                    if (originalWorld != null) WriteAtomic(Path.Combine(backup, WorldName), originalWorld);
                    where.BeforeFileOperation?.Invoke("backup-marker");
                    WriteAtomic(Path.Combine(backup, BackupMarker), Encoding.UTF8.GetBytes(JsonUtility.ToJson(new BackupManifest
                    {
                        format = 1, hasProfile = originalProfile != null, hasWorld = originalWorld != null,
                        digest = Digest(originalProfile ?? Array.Empty<byte>(), originalWorld ?? Array.Empty<byte>())
                    })));
                }
                var journal = new Journal { format = 1, backup = backup == null ? null : Path.GetFileName(backup),
                    emptyOriginal = !hadSave, expectedDigest = expectedDigest, kind = label };
                where.BeforeFileOperation?.Invoke("journal");
                WriteAtomic(where.JournalPath, Encoding.UTF8.GetBytes(JsonUtility.ToJson(journal)));
                journaled = true;
                mutationStarted = true;
                where.BeforeFileOperation?.Invoke("apply-profile");
                ReplaceDocument(where.ProfilePath, profile);
                where.BeforeFileOperation?.Invoke("apply-world");
                ReplaceDocument(where.WorldPath, profile == null || world == null || world.Length == 0 ? null : world);

                string reloadError = where.Reload != null ? where.Reload() : string.Empty;
                if (!string.IsNullOrEmpty(reloadError))
                    throw new SaveFileException(SaveProblem.InvalidProgress, "The saved game could not be reloaded.");
                journal.committed = true;
                where.BeforeFileOperation?.Invoke("commit-journal");
                WriteAtomic(where.JournalPath, Encoding.UTF8.GetBytes(JsonUtility.ToJson(journal)));
                committed = true;
                where.BeforeFileOperation?.Invoke("commit-journal-delete");
                DeleteIfExists(where.JournalPath);
                return new SaveOperationResult();
            }
            catch (Exception ex)
            {
                // Cleanup cannot turn a durably committed transaction into a rollback. Startup removes its journal.
                if (committed) return new SaveOperationResult();
                if (!mutationStarted) return Fail(ex, "Your progress was kept; the operation could not start.");
                bool rollbackFailed = false;
                if (journaled)
                {
                    try
                    {
                        if (backup != null) RestoreFromBackup(where, backup);
                        else RestoreDocuments(where, null, null);
                        string reloadError = where.Reload?.Invoke();
                        if (!string.IsNullOrEmpty(reloadError)) throw new IOException("The restored journey could not be reloaded.");
                        DeleteIfExists(where.JournalPath);
                    }
                    catch (Exception) { rollbackFailed = true; } // The journal stays so the next launch retries.
                }
                string message = rollbackFailed ? "The operation could not finish. Restart to recover your saved progress." :
                    ex is SaveFileException sf ? sf.Message : "Your progress was kept; the operation could not finish.";
                var root = AppRoot.Instance;
                if (rollbackFailed && root != null && SamePath(where.ProfilePath, JourneySavePaths.ProfilePath))
                    root.BlockJourneyForRecovery(RecoveryPendingMessage);
                return new SaveOperationResult(SaveProblem.RolledBack, message, rollbackFailed);
            }
        }

        private static void RestoreFromBackup(SaveLocation where, string backup)
        {
            ReadBackup(backup, out byte[] profile, out byte[] world);
            RestoreDocuments(where, profile, world);
        }

        private static void RestoreDocuments(SaveLocation where, byte[] profile, byte[] world)
        {
            where.BeforeFileOperation?.Invoke("rollback-profile");
            ReplaceDocument(where.ProfilePath, profile);
            where.BeforeFileOperation?.Invoke("rollback-world");
            ReplaceDocument(where.WorldPath, world);
        }

        private static void ReadBackup(string directory, out byte[] profile, out byte[] world)
        {
            string marker = Path.Combine(directory, BackupMarker);
            if (!File.Exists(marker)) throw new InvalidDataException("The backup is incomplete.");
            // Read and validate the whole pair before replacing either live document.
            profile = ReadIfExists(Path.Combine(directory, ProfileName));
            world = ReadIfExists(Path.Combine(directory, WorldName));
            string text = File.ReadAllText(marker, Encoding.UTF8).Trim();
            if (!text.StartsWith("{", StringComparison.Ordinal))
            {
                if ((profile == null && world == null) || !DateTime.TryParse(text, CultureInfo.InvariantCulture,
                    DateTimeStyles.RoundtripKind, out _)) throw new InvalidDataException("The backup marker is invalid.");
                return; // Retain completed backups made before manifests were introduced.
            }
            var manifest = JsonUtility.FromJson<BackupManifest>(text);
            if (manifest == null || manifest.format != 1 || manifest.hasProfile != (profile != null) ||
                manifest.hasWorld != (world != null) || !string.Equals(manifest.digest,
                    Digest(profile ?? Array.Empty<byte>(), world ?? Array.Empty<byte>()), StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("The backup is incomplete or damaged.");
        }

        private static string LiveDigest(SaveLocation where)
        {
            if (!File.Exists(where.ProfilePath) && !File.Exists(where.WorldPath)) return EmptyDigest;
            if (!File.Exists(where.ProfilePath)) return "partial";
            byte[] world = File.Exists(where.WorldPath) ? File.ReadAllBytes(where.WorldPath) : Array.Empty<byte>();
            return Digest(File.ReadAllBytes(where.ProfilePath), world);
        }

        // ---- Package reading and validation -------------------------------------------------------------
        private static SavePreview ReadPackage(SaveLocation where, string source, out byte[] profile, out byte[] world)
        {
            if (string.IsNullOrWhiteSpace(source) || !File.Exists(source))
                throw new SaveFileException(SaveProblem.Missing, "The save file could not be found.");
            long length = new FileInfo(source).Length;
            if (length > MaximumBytes) throw new SaveFileException(SaveProblem.TooLarge, "That file is too large to be an Aevareth save.");
            if (length == 0) throw new SaveFileException(SaveProblem.NotASave, "That file is empty.");

            string text = File.ReadAllText(source, Encoding.UTF8).TrimStart('﻿', ' ', '\t', '\r', '\n');
            if (!text.StartsWith("{", StringComparison.Ordinal))
                throw new SaveFileException(SaveProblem.NotASave, "That is not an Aevareth save file.");
            Package package;
            try { package = JsonUtility.FromJson<Package>(text); }
            catch (ArgumentException) { throw new SaveFileException(SaveProblem.Corrupted, "The save file is damaged and cannot be read."); }
            if (package == null || package.format <= 0 || string.IsNullOrEmpty(package.profile) || string.IsNullOrEmpty(package.digest))
                throw new SaveFileException(SaveProblem.NotASave, "That is not an Aevareth save file.");
            if (package.format > Format)
                throw new SaveFileException(SaveProblem.Incompatible, "This save was made by a newer version of Aevareth. Update the game to load it.");
            if (package.testSession != where.IsTestSession)
                throw new SaveFileException(SaveProblem.WrongEnvironment, package.testSession
                    ? "This is a test save and cannot be loaded into a real adventure."
                    : "This is a real adventure save and cannot be loaded into a test session.");
            try
            {
                profile = Convert.FromBase64String(package.profile);
                world = Convert.FromBase64String(package.world ?? string.Empty);
            }
            catch (FormatException) { throw new SaveFileException(SaveProblem.Corrupted, "The save file is damaged and cannot be read."); }
            if (!string.Equals(Digest(profile, world), package.digest, StringComparison.OrdinalIgnoreCase))
                throw new SaveFileException(SaveProblem.Corrupted, "The save file failed its integrity check. It may be damaged or edited.");
            DateTime? created = DateTime.TryParse(package.createdUtc, CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind, out DateTime parsed) ? parsed.ToUniversalTime() : (DateTime?)null;
            return ValidateDocuments(where, profile, world, created, package.format);
        }

        private static SavePreview ValidateDocuments(SaveLocation where, byte[] profile, byte[] world, DateTime? created, int format = Format)
        {
            if (profile == null || profile.Length == 0 || profile.Length > MaximumBytes || world.Length > MaximumBytes)
                throw new SaveFileException(SaveProblem.InvalidProgress, "The save contains no usable progress.");
            string folder = Path.Combine(where.Directory, "SaveValidation", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                string profileFile = Path.Combine(folder, ProfileName);
                File.WriteAllBytes(profileFile, profile);
                var store = new JourneyProfileStore(profileFile);
                JourneyProfile loaded;
                try { loaded = store.Load(); }
                catch (Exception ex) when (ex is IOException || ex is ArgumentException)
                { throw new SaveFileException(SaveProblem.InvalidProgress, "The saved adventurer could not be read."); }
                if (!string.IsNullOrEmpty(store.LastLoadError))
                    throw new SaveFileException(SaveProblem.Incompatible, "The saved adventurer uses a format this version cannot read.");
                if (!loaded.HasCharacter)
                    throw new SaveFileException(SaveProblem.InvalidProgress, "The save has no adventurer.");
                string worldId = string.Empty;
                if (world.Length > 0)
                {
                    string worldFile = Path.Combine(folder, WorldName);
                    File.WriteAllBytes(worldFile, world);
                    var session = new WorldSession(worldFile);
                    if (!string.IsNullOrEmpty(session.LastError) || session.LoadedSaveVersion == 0)
                        throw new SaveFileException(SaveProblem.Incompatible, "The saved world progress is damaged or from a newer version.");
                    worldId = session.Progress.CurrentMapId;
                }
                return new SavePreview(loaded.CharacterName, worldId, created, format, world.Length > 0);
            }
            finally
            {
                try { Directory.Delete(folder, true); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        private static int ProbeWorldVersion(byte[] world)
        {
            if (world.Length == 0) return 0;
            try { return JsonUtility.FromJson<WorldProbe>(Encoding.UTF8.GetString(world)).version; }
            catch (ArgumentException) { return 0; }
        }

        public static string Digest(byte[] profile, byte[] world)
        {
            using (var sha = SHA256.Create())
            {
                byte[] combined = new byte[profile.Length + world.Length + 8];
                Buffer.BlockCopy(BitConverter.GetBytes((long)profile.Length), 0, combined, 0, 8);
                Buffer.BlockCopy(profile, 0, combined, 8, profile.Length);
                Buffer.BlockCopy(world, 0, combined, profile.Length + 8, world.Length);
                return BitConverter.ToString(sha.ComputeHash(combined)).Replace("-", "").ToLowerInvariant();
            }
        }

        // ---- File helpers -----------------------------------------------------------------------------
        private static SaveOperationResult Fail(Exception ex, string fallback)
        {
            if (ex is SaveFileException sf) return new SaveOperationResult(sf.Problem, sf.Message);
            if (ex is IOException || ex is UnauthorizedAccessException)
                return new SaveOperationResult(SaveProblem.StorageFailure, "The device storage could not be used. Check free space and try again.");
            Debug.LogWarning(fallback + " " + ex.GetType().Name + ": " + ex.Message);
            return new SaveOperationResult(SaveProblem.StorageFailure, fallback);
        }

        private static bool SamePath(string a, string b) =>
            string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);

        private static bool ValidBackupName(string name) => !string.IsNullOrEmpty(name) && name != "." && name != ".." &&
            name == Path.GetFileName(name) && name.IndexOf('/') < 0 && name.IndexOf('\\') < 0;
        private static byte[] ReadIfExists(string path)
        {
            try { return File.ReadAllBytes(path); }
            catch (FileNotFoundException) { return null; }
            catch (DirectoryNotFoundException) { return null; }
        }
        private static void ReplaceDocument(string path, byte[] bytes)
        { if (bytes == null) DeleteIfExists(path); else WriteAtomic(path, bytes); }
        private static void DeleteIfExists(string path)
        {
            try { File.Delete(path); }
            catch (DirectoryNotFoundException) { }
        }

        private static void WriteAtomic(string path, byte[] bytes)
        {
            string directory = Path.GetDirectoryName(Path.GetFullPath(path));
            Directory.CreateDirectory(directory);
            string temporary = JourneyFileReplacement.TemporarySiblingPath(path);
            try
            {
                using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush(true);
                }
                if (File.Exists(path))
                {
                    try { JourneyFileReplacement.ReplaceExisting(temporary, path); }
                    catch (PlatformNotSupportedException exception)
                    { throw new IOException("Atomic save replacement is unavailable. The previous journey has been preserved.", exception); }
                }
                else File.Move(temporary, path);
            }
            finally
            {
                try { if (File.Exists(temporary)) File.Delete(temporary); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }
}

using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Aevareth.Adventure;
using Aevareth.Core;
using NUnit.Framework;
using UnityEngine;

namespace Aevareth.Tests.EditMode
{
    /// <summary>Real filesystem failure cases. Every document belongs to one temporary test directory.</summary>
    public sealed class SaveStorageRegressionTests
    {
        private const string Profile = "{\"version\":3,\"characterId\":\"wayfarer\",\"starterId\":\"leafkit\",\"characterName\":\"Keeper\",\"characterAge\":21,\"onboardingStage\":4,\"tutorialPage\":4}";
        private const string World = "{\"version\":27,\"currentMapId\":\"verdant-reach\",\"coins\":73}";
        private const string IncomingWorld = "{\"version\":27,\"currentMapId\":\"tideglass-coast\",\"coins\":19}";

        [Serializable] private sealed class Package
        {
            public int format = 1;
            public bool testSession = true;
            public string profile, world, digest;
        }
        [Serializable] private sealed class LegacyJournal { public string backup, expectedDigest, kind; }
        [Serializable] private sealed class RecoveryJournal
        {
            public int format;
            public string backup, expectedDigest = new string('0', 64);
            public bool emptyOriginal, committed;
        }

        private sealed class Fixture : IDisposable
        {
            internal readonly string Root = Path.Combine(Path.GetTempPath(), "aevareth-save-storage-" + Guid.NewGuid().ToString("N"));
            internal SaveLocation Location;
            internal string PackagePath;
            internal Fixture(bool seed = true, Func<string> reload = null, Action<string> fault = null)
            {
                Directory.CreateDirectory(Root);
                Location = (SaveLocation)Activator.CreateInstance(typeof(SaveLocation), BindingFlags.Instance | BindingFlags.NonPublic,
                    null, new object[] { Path.Combine(Root, "live"), true, reload, fault }, null);
                Directory.CreateDirectory(Location.Directory);
                if (seed) { File.WriteAllText(Location.ProfilePath, Profile); File.WriteAllText(Location.WorldPath, World); }
                byte[] profile = Encoding.UTF8.GetBytes(Profile.Replace("Keeper", "Visitor"));
                byte[] world = Encoding.UTF8.GetBytes(IncomingWorld);
                PackagePath = Path.Combine(Root, "incoming.aevsave");
                File.WriteAllText(PackagePath, JsonUtility.ToJson(new Package { profile = Convert.ToBase64String(profile),
                    world = Convert.ToBase64String(world), digest = PortableJourneySaves.Digest(profile, world) }));
            }
            internal SaveLocation WithoutFaults() => new SaveLocation(Location.Directory, true);
            public void Dispose() { if (Directory.Exists(Root)) Directory.Delete(Root, true); }
        }

        private static void Require(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }
        private static string[] Snapshot(SaveLocation where) => new[] {
            File.Exists(where.ProfilePath) ? Convert.ToBase64String(File.ReadAllBytes(where.ProfilePath)) : null,
            File.Exists(where.WorldPath) ? Convert.ToBase64String(File.ReadAllBytes(where.WorldPath)) : null };
        private static void Same(string[] expected, SaveLocation where, string message) =>
            Require(expected.SequenceEqual(Snapshot(where)), message);
        private static void FailAt(string step, string target)
        { if (step == target) throw new IOException("Injected storage failure at " + target); }
        private static string Backup(Fixture fixture) => Path.Combine(fixture.Location.BackupRoot,
            PortableJourneySaves.ListBackups(fixture.Location).Single());
        private static string AutosavePath(string path, int index) => path + ".backup-autosave-" + index;
        private static string[] BackupBytes(SaveLocation where) => Directory.Exists(where.BackupRoot)
            ? Directory.GetFiles(where.BackupRoot, "*", SearchOption.AllDirectories).OrderBy(path => path, StringComparer.Ordinal)
                .Select(path => path + ":" + Convert.ToBase64String(File.ReadAllBytes(path))).ToArray()
            : Array.Empty<string>();
        private static string RecoveryError(SaveLocation where) => (string)typeof(PortableJourneySaves)
            .GetMethod("RecoveryError", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, new object[] { where });
        private static WorldSession GuardedWorld(SaveLocation where, string loadError = null) =>
            (WorldSession)Activator.CreateInstance(typeof(WorldSession), BindingFlags.Instance | BindingFlags.NonPublic,
                null, new object[] { where.WorldPath, new Func<DateTime>(() => DateTime.UtcNow), loadError,
                    new Func<string>(() => RecoveryError(where)) }, null);

        [Test] public void BackupDirectoryFailureNeverChangesEitherLiveDocument()
        {
            using (var fixture = new Fixture())
            {
                var where = fixture.Location;
                string[] before = Snapshot(where);
                File.WriteAllText(where.BackupRoot, "backup directory obstruction");
                var result = PortableJourneySaves.StartNew(where);
                Require(!result.Success && !result.RollbackFailed, "Preparation must fail without attempting rollback.");
                Same(before, where, "Failed backup preparation removed or changed live progress.");
            }
        }

        [Test] public void UnresolvedRollbackCannotExportAMixedJourneyOrReplaceAnExistingExport()
        {
            using (var fixture = new Fixture(fault: step =>
            { if (step == "apply-world" || step == "rollback-profile") throw new IOException("Injected " + step); }))
            {
                Require(PortableJourneySaves.Import(fixture.Location, fixture.PackagePath).RollbackFailed,
                    "The regression must leave the imported profile with the original world.");
                Require(new JourneyProfileStore(fixture.Location.ProfilePath).Load().CharacterName == "Visitor" &&
                    new WorldSession(fixture.Location.WorldPath).Progress.Coins == 73, "The fixture must contain two different journeys.");
                string[] documents = Snapshot(fixture.Location), backups = BackupBytes(fixture.Location);
                string target = Path.Combine(fixture.Root, "export.aevsave");
                var result = PortableJourneySaves.Export(fixture.Location, target);
                Require(!result.Success && result.Message == RecoveryError(fixture.Location),
                    "Export must reject the unresolved pair with the recovery reason.");
                Require(!File.Exists(target), "A rejected export must not create a portable package.");
                File.WriteAllText(target, "keep previous export");
                Require(!PortableJourneySaves.Export(fixture.Location, target).Success &&
                    File.ReadAllText(target) == "keep previous export", "Recovery must also protect an existing export destination.");
                Require(!PortableJourneySaves.GetAutosaveStatus(fixture.Location).Healthy,
                    "The status must report unresolved recovery even without a running AppRoot.");
                Same(documents, fixture.Location, "A rejected export changed the mixed live documents.");
                Require(backups.SequenceEqual(BackupBytes(fixture.Location)), "Export changed the retained original pair or recovery journal.");
                Require(PortableJourneySaves.RecoverInterruptedTransaction(fixture.WithoutFaults()), "The rejected export must leave recovery possible.");
                Require(PortableJourneySaves.Export(fixture.Location, target).Success, "Export must resume after successful recovery.");
            }
        }

        [Test] public void InvalidAndUnreadableRecoveryBlockExportBeforeAnyDestinationWrite()
        {
            foreach (bool unreadable in new[] { false, true })
            using (var fixture = new Fixture())
            {
                Directory.CreateDirectory(fixture.Location.BackupRoot);
                if (unreadable) Directory.CreateDirectory(fixture.Location.JournalPath);
                else File.WriteAllText(fixture.Location.JournalPath, "{\"format\":1,\"committed\":true,\"expectedDigest\":\"invalid\"}");
                string[] documents = Snapshot(fixture.Location);
                string target = Path.Combine(fixture.Root, "export.aevsave");
                File.WriteAllText(target, "keep export");
                var result = PortableJourneySaves.Export(fixture.Location, target);
                Require(!result.Success && result.Message == RecoveryError(fixture.Location), "Invalid or unreadable recovery must block export.");
                Require(File.ReadAllText(target) == "keep export", "Recovery rejection replaced an existing destination.");
                Require(!PortableJourneySaves.GetAutosaveStatus(fixture.Location).Healthy, "Unreadable recovery must pause the displayed status.");
                Same(documents, fixture.Location, "Export changed documents while recovery was invalid or unreadable.");
            }
        }

        [Test] public void NormalAndCommittedCleanupExportsPreserveExactDocumentsAndBackups()
        {
            foreach (bool committed in new[] { false, true })
            using (var fixture = new Fixture(fault: step => { if (committed) FailAt(step, "commit-journal-delete"); }))
            {
                if (committed) Require(PortableJourneySaves.Import(fixture.Location, fixture.PackagePath).Success,
                    "The fixture must leave a committed journal awaiting cleanup.");
                string[] documents = Snapshot(fixture.Location), backups = BackupBytes(fixture.Location);
                string target = Path.Combine(fixture.Root, "export.aevsave");
                Require(PortableJourneySaves.Export(fixture.Location, target).Success, "A verified current journey must remain exportable.");
                var imported = new SaveLocation(Path.Combine(fixture.Root, "export-check"), true);
                Require(PortableJourneySaves.Import(imported, target).Success, "The exported current journey must import successfully.");
                Same(documents, imported, "The portable package changed the committed document bytes.");
                Same(documents, fixture.Location, "Export changed its source journey.");
                Require(backups.SequenceEqual(BackupBytes(fixture.Location)), "Export must not delete or rewrite backups or committed journals.");
                Require(PortableJourneySaves.GetAutosaveStatus(fixture.Location).Healthy, "Committed cleanup must not mark a healthy journey as paused.");
            }
        }

        [Test] public void PersistedProgressReadSafetyDistinguishesLoadFailureFromRejectedActions()
        {
            using (var fixture = new Fixture(seed: false))
            {
                var fresh = GuardedWorld(fixture.Location);
                Require(fresh.LoadedSaveVersion == 0 && fresh.CanReadPersistedProgress,
                    "A valid new journey must permit persisted-progress decisions.");
                Require(fresh.Save(), "The new journey must save successfully.");
                var loaded = GuardedWorld(fixture.Location);
                Require(loaded.LoadedSaveVersion == WorldSession.CurrentSaveVersion && loaded.CanReadPersistedProgress,
                    "A valid loaded journey must permit persisted-progress decisions.");
                Require(!loaded.TryAllocateStat("missing", MonsterStat.Offence, "leafkit", Array.Empty<MonsterDefinition>()) &&
                    !string.IsNullOrEmpty(loaded.LastError) && loaded.CanReadPersistedProgress,
                    "An ordinary rejected action must not make valid progress unreadable.");
                File.WriteAllText(fixture.Location.WorldPath, "{\"version\":99}");
                var invalid = GuardedWorld(fixture.Location);
                Require(!string.IsNullOrEmpty(invalid.LastError) && !invalid.CanReadPersistedProgress,
                    "A failed world load must not expose its empty fallback as authoritative progress.");
                var blocked = GuardedWorld(fixture.Location, "Recovery is pending.");
                Require(!blocked.CanReadPersistedProgress, "A blocked load must remain unsafe for persisted-progress decisions.");
            }
        }

        [Test] public void EveryPreparationBoundaryLeavesOriginalBytesAndSessionUntouched()
        {
            foreach (string target in new[] { "backup-profile", "backup-world", "backup-marker", "journal" })
            {
                int reloads = 0;
                using (var fixture = new Fixture(reload: () => { reloads++; return string.Empty; }, fault: step => FailAt(step, target)))
                {
                    string[] before = Snapshot(fixture.Location);
                    var result = PortableJourneySaves.Import(fixture.Location, fixture.PackagePath);
                    Require(!result.Success && !result.RollbackFailed, "Preparation failure must not claim a failed rollback: " + target);
                    Same(before, fixture.Location, "Preparation changed live documents: " + target);
                    Require(reloads == 0 && !File.Exists(fixture.Location.JournalPath), "Preparation must not reload or leave a started transaction.");
                    if (target != "journal") Require(PortableJourneySaves.ListBackups(fixture.Location).Length == 0,
                        "An unfinished backup must not become restorable.");
                }
            }
        }

        [Test] public void FailureAfterFirstReplacementRestoresTheWholeOriginalPair()
        {
            using (var fixture = new Fixture(fault: step => FailAt(step, "apply-world")))
            {
                string[] before = Snapshot(fixture.Location);
                var result = PortableJourneySaves.Import(fixture.Location, fixture.PackagePath);
                Require(!result.Success && !result.RollbackFailed, "A recoverable write failure must report rollback.");
                Same(before, fixture.Location, "Only one original document was restored.");
                Require(!File.Exists(fixture.Location.JournalPath), "Successful rollback must finish its journal.");
            }
        }

        [Test] public void FailedRollbackRetainsItsJournalAndRecoversBothDocumentsOnRetry()
        {
            using (var fixture = new Fixture(reload: () => "reload failed", fault: step => FailAt(step, "rollback-world")))
            {
                string[] before = Snapshot(fixture.Location);
                var result = PortableJourneySaves.Import(fixture.Location, fixture.PackagePath);
                Require(!result.Success && result.RollbackFailed && File.Exists(fixture.Location.JournalPath),
                    "A partial rollback must retain a recovery journal.");
                Require(Snapshot(fixture.Location)[0] == before[0] &&
                    File.ReadAllText(fixture.Location.WorldPath) == IncomingWorld, "The fault must leave the intended mixed-pair regression state.");
                string journal = File.ReadAllText(fixture.Location.JournalPath);
                string[] interrupted = Snapshot(fixture.Location);
                Require(!PortableJourneySaves.StartNew(fixture.WithoutFaults()).Success, "A new transaction must not overwrite unresolved recovery.");
                Same(interrupted, fixture.Location, "A second operation changed an interrupted journey.");
                Require(File.ReadAllText(fixture.Location.JournalPath) == journal, "The original recovery journal was overwritten.");
                Require(PortableJourneySaves.RecoverInterruptedTransaction(fixture.WithoutFaults()), "Recovery must retry the complete original pair.");
                Same(before, fixture.Location, "Recovery did not restore the original bytes.");
                Require(!PortableJourneySaves.RecoverInterruptedTransaction(fixture.WithoutFaults()), "Recovery must be idempotent.");
            }
        }

        [Test] public void IncompleteOrDamagedBackupCannotPartiallyOverwriteLiveDocuments()
        {
            foreach (bool missingMarker in new[] { true, false })
            using (var fixture = new Fixture(reload: () => "reload failed", fault: step => FailAt(step, "rollback-profile")))
            {
                var result = PortableJourneySaves.Import(fixture.Location, fixture.PackagePath);
                Require(result.RollbackFailed, "The fixture must retain the prepared journal.");
                string backup = Backup(fixture);
                if (missingMarker) File.Delete(Path.Combine(backup, "backup.complete"));
                else File.WriteAllText(Path.Combine(backup, "world-progress.json"), "torn backup");
                string[] before = Snapshot(fixture.Location);
                Require(!PortableJourneySaves.RecoverInterruptedTransaction(fixture.WithoutFaults()), "Incomplete backup recovery must fail closed.");
                Same(before, fixture.Location, "Backup validation must precede either restoration write.");
                Require(File.Exists(fixture.Location.JournalPath), "Unresolved recovery must keep its journal.");
            }
        }

        [Test] public void EmptyInstallationImportIsJournaledAndCanRecoverAPartialWrite()
        {
            using (var fixture = new Fixture(seed: false, fault: step =>
            { if (step == "apply-world" || step == "rollback-profile") throw new IOException("injected interruption"); }))
            {
                var result = PortableJourneySaves.Import(fixture.Location, fixture.PackagePath);
                Require(result.RollbackFailed && File.Exists(fixture.Location.ProfilePath), "The fixture must stop after the first imported document.");
                Require(File.Exists(fixture.Location.JournalPath), "An empty original also needs a recovery journal.");
                Require(PortableJourneySaves.ListBackups(fixture.Location).Length == 0, "No historical backup is needed for an empty original.");
                Require(PortableJourneySaves.RecoverInterruptedTransaction(fixture.WithoutFaults()), "Recovery must restore the empty original.");
                Require(!PortableJourneySaves.HasSave(fixture.Location), "Recovery left partially imported progress.");
            }
        }

        [Test] public void CommitFailureRollsBackButCommittedCleanupFailurePreservesLaterAutosaves()
        {
            using (var fixture = new Fixture(fault: step => FailAt(step, "commit-journal")))
            {
                string[] before = Snapshot(fixture.Location);
                var result = PortableJourneySaves.Import(fixture.Location, fixture.PackagePath);
                Require(!result.Success && !result.RollbackFailed, "An uncommitted transaction must roll back.");
                Same(before, fixture.Location, "Commit preparation failure did not restore the original.");
            }
            using (var fixture = new Fixture(fault: step =>
            { if (step == "commit-journal-delete" || step == "recovery-journal-delete") throw new IOException("journal cleanup unavailable"); }))
            {
                Require(PortableJourneySaves.Import(fixture.Location, fixture.PackagePath).Success, "Journal cleanup cannot undo a durable commit.");
                Require(File.Exists(fixture.Location.JournalPath), "The cleanup fault must leave the committed journal.");
                Require(!PortableJourneySaves.RecoverInterruptedTransaction(fixture.Location) && File.Exists(fixture.Location.JournalPath),
                    "The recovery cleanup fault must keep the committed marker.");
                Require(RecoveryError(fixture.Location).Length == 0, "A committed marker awaiting cleanup must allow the verified journey to load.");
                var committed = GuardedWorld(fixture.Location);
                Require(committed.Progress.Coins == 19 && committed.Save(), "A committed journey must remain usable while cleanup is unavailable.");
                const string laterWorld = "{\"version\":27,\"coins\":999}";
                File.WriteAllText(fixture.Location.WorldPath, laterWorld);
                Require(RecoveryError(fixture.Location).Length == 0, "Later autosaves must not turn a committed marker into an unfinished transaction.");
                string[] before = Snapshot(fixture.Location);
                Require(!PortableJourneySaves.RecoverInterruptedTransaction(fixture.WithoutFaults()), "A committed journal needs cleanup only.");
                Same(before, fixture.Location, "Recovery rolled back progress saved after the committed import.");
                Require(!File.Exists(fixture.Location.JournalPath), "Committed journal cleanup did not finish.");
            }
        }

        [Test] public void FailedRollbackReloadKeepsRecoveryPendingEvenWhenFilesWereRestored()
        {
            using (var fixture = new Fixture(reload: () => "still unavailable"))
            {
                string[] before = Snapshot(fixture.Location);
                var result = PortableJourneySaves.StartNew(fixture.Location);
                Require(result.RollbackFailed && File.Exists(fixture.Location.JournalPath), "A failed rollback reload must remain pending.");
                Same(before, fixture.Location, "Rollback bytes must survive a failed in-memory reload.");
                Require(PortableJourneySaves.RecoverInterruptedTransaction(fixture.WithoutFaults()), "A later startup must finish the rollback.");
            }
        }

        [Test] public void NewTransactionRetriesCommittedCleanupAndBacksUpTheLatestDocuments()
        {
            bool cleanupBlocked = true;
            using (var fixture = new Fixture(fault: step =>
            {
                if (cleanupBlocked && (step == "commit-journal-delete" || step == "recovery-journal-delete"))
                    throw new IOException("Injected cleanup failure");
            }))
            {
                var where = fixture.Location;
                Require(PortableJourneySaves.Import(where, fixture.PackagePath).Success && File.Exists(where.JournalPath),
                    "The fixture needs a committed import awaiting cleanup.");
                File.WriteAllText(where.WorldPath, "{\"version\":27,\"coins\":999}");
                var latest = Snapshot(where);
                var retained = BackupBytes(where);
                Require(!PortableJourneySaves.StartNew(where).Success, "A blocked cleanup must reject the new transaction.");
                Same(latest, where, "A blocked cleanup changed the latest progress.");
                Require(retained.SequenceEqual(BackupBytes(where)), "A blocked cleanup changed the backup or commit marker.");

                cleanupBlocked = false;
                Require(PortableJourneySaves.StartNew(where).Success, "A new transaction should retry cleanup without a restart.");
                Require(!File.Exists(where.JournalPath) && !PortableJourneySaves.HasSave(where), "New Game must complete normally after cleanup.");
                string backup = PortableJourneySaves.ListBackups(where).Single(name => name.StartsWith("before-new-", StringComparison.Ordinal));
                Require(PortableJourneySaves.RestoreBackup(where, backup).Success, "The new transaction must back up the latest journey.");
                Same(latest, where, "The new transaction backed up older progress instead of the latest documents.");
            }
        }

        [Test] public void PreparedRecoveryBlocksCachedAndNewSessionsUntilTheWholePairIsRestored()
        {
            using (var fixture = new Fixture(reload: () => "reload failed", fault: step => FailAt(step, "rollback-profile")))
            {
                var cached = GuardedWorld(fixture.Location);
                string[] original = Snapshot(fixture.Location);
                Require(PortableJourneySaves.Import(fixture.Location, fixture.PackagePath).RollbackFailed,
                    "The regression must leave a prepared journal and imported pair.");
                string error = RecoveryError(fixture.Location);
                Require(error.Length > 0, "Matching imported bytes do not commit a new-format journal.");
                string[] interrupted = Snapshot(fixture.Location);
                Require(!PortableJourneySaves.StartNew(fixture.Location).Success, "A prepared transaction must block New Game.");
                var blocked = GuardedWorld(fixture.Location, error);
                Require(blocked.Progress.Coins == 0 && blocked.LastError == error, "A blocked startup must not load interrupted world data.");
                Require(!cached.Save() && !blocked.Save(), "A pending recovery must pause both cached and newly opened session writes.");
                Same(interrupted, fixture.Location, "A blocked session overwrote interrupted documents.");
                Require(!PortableJourneySaves.RecoverInterruptedTransaction(fixture.Location) && RecoveryError(fixture.Location).Length > 0,
                    "A failed recovery retry must remain blocked.");
                Require(PortableJourneySaves.RecoverInterruptedTransaction(fixture.WithoutFaults()), "A later retry must finish recovery.");
                Same(original, fixture.Location, "Retry failed to restore the full original pair.");
                Require(RecoveryError(fixture.Location).Length == 0, "Successful recovery must clear the startup guard.");
                var reopened = GuardedWorld(fixture.Location);
                Require(reopened.Progress.Coins == 73 && reopened.Save(), "A freshly reloaded session must resume normal autosaves.");
            }
        }

        [Test] public void LegacyCommitAwaitingCleanupBlocksAutosavesUntilTheMarkerIsRemoved()
        {
            using (var fixture = new Fixture(fault: step => FailAt(step, "recovery-journal-delete")))
            {
                var where = fixture.Location;
                var cached = GuardedWorld(where);
                string[] before = Snapshot(where);
                Directory.CreateDirectory(where.BackupRoot);
                var journal = new LegacyJournal
                {
                    backup = "before-import-legacy",
                    kind = "before-import",
                    expectedDigest = PortableJourneySaves.Digest(File.ReadAllBytes(where.ProfilePath), File.ReadAllBytes(where.WorldPath))
                };
                File.WriteAllText(where.JournalPath, JsonUtility.ToJson(journal));
                Require(!PortableJourneySaves.RecoverInterruptedTransaction(where) && File.Exists(where.JournalPath),
                    "A failed deletion must leave the matching legacy marker.");
                Require(!cached.CanReadPersistedProgress && !cached.Save(),
                    "New writes would invalidate the legacy marker's only evidence that the operation committed.");
                Same(before, where, "A failed cleanup or blocked autosave changed live documents.");

                Require(!PortableJourneySaves.RecoverInterruptedTransaction(fixture.WithoutFaults()) && !File.Exists(where.JournalPath),
                    "A matching legacy marker needs cleanup without rollback.");
                Same(before, where, "Legacy cleanup rolled back committed progress.");
                Require(cached.CanReadPersistedProgress && cached.Save(), "Autosaves must resume once the legacy marker is gone.");
            }
        }

        [Test] public void InvalidJournalAuthorityCannotDeleteOrActivateLiveDocuments()
        {
            var invalid = new[] {
                new RecoveryJournal { format = 0, emptyOriginal = true },
                new RecoveryJournal { format = 0, backup = "legacy", committed = true },
                new RecoveryJournal { format = 1, emptyOriginal = true, backup = "contradictory" },
                new RecoveryJournal { format = 1, backup = "backup", expectedDigest = "partial" },
                new RecoveryJournal { format = 1, emptyOriginal = true, committed = true, expectedDigest = new string('g', 64) },
                new RecoveryJournal { format = 2, emptyOriginal = true }
            };
            foreach (var journal in invalid)
            using (var fixture = new Fixture())
            {
                Directory.CreateDirectory(fixture.Location.BackupRoot);
                string json = JsonUtility.ToJson(journal);
                File.WriteAllText(fixture.Location.JournalPath, json);
                string[] before = Snapshot(fixture.Location);
                Require(!PortableJourneySaves.RecoverInterruptedTransaction(fixture.Location), "An invalid journal must not authorize recovery.");
                Require(!PortableJourneySaves.StartNew(fixture.Location).Success, "An invalid journal must block New Game.");
                Require(RecoveryError(fixture.Location).Length > 0, "An invalid journal must not activate possibly mixed documents.");
                Same(before, fixture.Location, "Invalid journal authority changed live documents.");
                Require(File.ReadAllText(fixture.Location.JournalPath) == json, "Invalid journal evidence must remain intact.");
            }
        }

        [Test] public void AnUnreadableJournalPathIsNotTreatedAsAnAbsentTransaction()
        {
            using (var fixture = new Fixture())
            {
                Directory.CreateDirectory(fixture.Location.JournalPath);
                string[] before = Snapshot(fixture.Location);
                Require(!PortableJourneySaves.RecoverInterruptedTransaction(fixture.Location), "An obstructed journal cannot recover yet.");
                Require(RecoveryError(fixture.Location).Length > 0, "An unreadable journal path must block activation.");
                Require(!PortableJourneySaves.StartNew(fixture.Location).Success, "A journal obstruction must reject a new transaction.");
                Same(before, fixture.Location, "An unreadable journal changed live progress.");
                Require(Directory.Exists(fixture.Location.JournalPath), "Journal evidence must remain available for repair.");
                Directory.Delete(fixture.Location.JournalPath);
                Require(RecoveryError(fixture.Location).Length == 0, "A repaired absent journal must permit a load retry.");
            }
        }

        [Test] public void SuccessfulNewGameAndLegacyTimestampBackupsRemainRecoverable()
        {
            using (var fixture = new Fixture())
            {
                string[] before = Snapshot(fixture.Location);
                Require(PortableJourneySaves.StartNew(fixture.Location).Success, "New Game must succeed after a complete backup.");
                string name = PortableJourneySaves.ListBackups(fixture.Location).Single();
                Require(PortableJourneySaves.RestoreBackup(fixture.Location, name).Success, "Manifest-backed restore must succeed.");
                Same(before, fixture.Location, "Restore changed the backed-up bytes.");
                string legacy = Path.Combine(fixture.Location.BackupRoot, "before-new-legacy");
                Directory.CreateDirectory(legacy);
                File.WriteAllText(Path.Combine(legacy, "journey-profile.json"), Profile);
                File.WriteAllText(Path.Combine(legacy, "world-progress.json"), World);
                File.WriteAllText(Path.Combine(legacy, "backup.complete"), DateTime.UtcNow.ToString("o"));
                Require(PortableJourneySaves.RestoreBackup(fixture.Location, "before-new-legacy").Success, "Previously completed backups must remain compatible.");
                Same(before, fixture.Location, "Legacy restore changed old progress.");
                File.WriteAllText(fixture.Location.WorldPath, IncomingWorld);
                File.WriteAllText(fixture.Location.JournalPath, JsonUtility.ToJson(new LegacyJournal {
                    backup = "before-new-legacy", kind = "before-import", expectedDigest = new string('0', 64) }));
                Require(PortableJourneySaves.RecoverInterruptedTransaction(fixture.Location), "Old interrupted journals must remain recoverable.");
                Same(before, fixture.Location, "Legacy journal recovery changed the original pair.");
            }
        }

        [Test] public void RoutineWorldAndProfileSavesKeepThreeCopiesAndPreserveHistoricalFiles()
        {
            using (var fixture = new Fixture(seed: false))
            {
                string path = fixture.Location.WorldPath;
                File.WriteAllText(path + ".backup-historical", "keep historical world");
                var world = new WorldSession(path);
                var addCoins = typeof(WorldProgress).GetMethod("AddCoins", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                for (int i = 1; i <= 101; i++) { addCoins.Invoke(world.Progress, new object[] { 1 }); Require(world.Save(), world.LastError); }
                Require(Directory.GetFiles(fixture.Location.Directory, "world-progress.json.backup-autosave-*").Length == 3,
                    "Routine world saves must have exactly three bounded recovery slots.");
                for (int i = 1; i <= 3; i++) Require(new WorldSession(AutosavePath(path, i)).Progress.Coins == 101 - i,
                    "World backup rotation lost the previous committed values.");
                Require(File.ReadAllText(path + ".backup-historical") == "keep historical world", "Rotation removed a historical world backup.");

                path = fixture.Location.ProfilePath;
                File.WriteAllText(path + ".backup-historical", "keep historical profile");
                var store = new JourneyProfileStore(path);
                for (int i = 0; i <= 100; i++) store.Save(new JourneyProfile("wayfarer", "leafkit", "Player" + i, 21));
                Require(Directory.GetFiles(fixture.Location.Directory, "journey-profile.json.backup-autosave-*").Length == 3,
                    "Routine profile saves must have exactly three bounded recovery slots.");
                for (int i = 1; i <= 3; i++) Require(new JourneyProfileStore(AutosavePath(path, i)).Load().CharacterName == "Player" + (100 - i),
                    "Profile backup rotation lost the previous committed values.");
                Require(File.ReadAllText(path + ".backup-historical") == "keep historical profile", "Rotation removed a historical profile backup.");
                Require(Directory.GetFiles(fixture.Location.Directory, "*.tmp-*").Length == 0, "Completed writes leaked temporary files.");
            }
        }

        [Test] public void LegacyWorldMigrationRetainsOriginalInALongSaveDirectory()
        {
            using (var fixture = new Fixture())
            {
                const string legacyWorld = "{\"version\":26,\"coins\":7}";
                string directory = Path.Combine(fixture.Root, new string('n', Math.Max(1, 145 - fixture.Root.Length - 1)));
                Directory.CreateDirectory(directory);
                string path = Path.Combine(directory, "world-progress.json");
                File.WriteAllText(path, legacyWorld);

                var world = new WorldSession(path);
                Require(world.Save(), world.LastError);
                string[] backups = Directory.GetFiles(directory, "world-progress.json.backup-migration-*");
                Require(backups.Length == 1 && File.ReadAllText(backups[0]) == legacyWorld,
                    "Migration must retain the original bytes in the same save directory.");
                Require(new WorldSession(path).Progress.Coins == 7, "The migrated journey must reload with its progress.");
                Require(Directory.GetFiles(directory, "*.tmp-*").Length == 0, "Migration leaked a temporary file.");
            }
        }

        [Test] public void MigrationAndCorruptionEvidenceSurvivesRepeatedRoutineSaves()
        {
            using (var fixture = new Fixture())
            {
                const string legacyWorld = "{\"version\":26,\"coins\":7}";
                File.WriteAllText(fixture.Location.WorldPath, legacyWorld);
                var world = new WorldSession(fixture.Location.WorldPath);
                for (int i = 0; i < 12; i++) Require(world.Save(), world.LastError);
                string[] migration = Directory.GetFiles(fixture.Location.Directory, "world-progress.json.backup-migration-*");
                Require(migration.Length == 1 && File.ReadAllText(migration[0]) == legacyWorld,
                    "World migration must retain the original once, outside routine rotation.");
                var store = new JourneyProfileStore(fixture.Location.ProfilePath);
                var current = new JourneyProfile("wayfarer", "leafkit", "Current", 21);
                for (int i = 0; i < 12; i++) store.Save(current);
                migration = Directory.GetFiles(fixture.Location.Directory, "journey-profile.json.backup-migration-*");
                Require(migration.Length == 1 && File.ReadAllText(migration[0]) == Profile,
                    "Profile migration evidence must survive routine rotation.");
                const string incompatible = "{\"version\":99,\"futureEvidence\":42}";
                File.WriteAllText(fixture.Location.ProfilePath, incompatible);
                for (int i = 0; i < 12; i++) new JourneyProfileStore(fixture.Location.ProfilePath).Save(current);
                string[] corrupt = Directory.GetFiles(fixture.Location.Directory, "journey-profile.json.backup-corrupt-*");
                Require(corrupt.Length == 1 && File.ReadAllText(corrupt[0]) == incompatible,
                    "Saving without a preceding Load must still retain unreadable profile evidence.");
            }
        }

        [Test] public void BackupRotationFailureLeavesTheCurrentJourneyUntouched()
        {
            using (var fixture = new Fixture(seed: false))
            {
                var world = new WorldSession(fixture.Location.WorldPath);
                Require(world.Save(), world.LastError);
                string[] before = Snapshot(fixture.Location);
                Directory.CreateDirectory(AutosavePath(fixture.Location.WorldPath, 1));
                Require(!world.Save(), "A blocked backup must reject the world save.");
                Same(before, fixture.Location, "Backup rotation failure replaced the world document.");
                var profile = new JourneyProfileStore(fixture.Location.ProfilePath);
                profile.Save(new JourneyProfile("wayfarer", "leafkit", "Keeper", 21));
                before = Snapshot(fixture.Location);
                Directory.CreateDirectory(AutosavePath(fixture.Location.ProfilePath, 1));
                bool failed = false;
                try { profile.Save(new JourneyProfile("wanderer", "aquafin", "Visitor", 22)); }
                catch (IOException) { failed = true; }
                Require(failed, "A blocked backup must reject the profile save.");
                Same(before, fixture.Location, "Backup rotation failure replaced the profile document.");
                Require(Directory.GetFiles(fixture.Location.Directory, "*.tmp-*").Length == 0, "Failed writes leaked temporary files.");
            }
        }
    }
}

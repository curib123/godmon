using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Aevareth.Adventure;
using Aevareth.Core;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Aevareth.Tests.EditMode
{
    /// <summary>Portable save export/import, New Game, backups, recovery and test isolation on temp-only storage.</summary>
    public sealed class PortableJourneySavesTests
    {
        private const string Profile = "{\"version\":3,\"characterId\":\"wayfarer\",\"starterId\":\"leafkit\",\"characterName\":\"Aelia\",\"characterAge\":21,\"onboardingStage\":4,\"tutorialPage\":4}";
        // A rich v14 world: location, quests/story flags, captures, party, levels, HP, sleeping, skills, uses, inventory, coins.
        private const string World = "{\"version\":14,\"currentMapId\":\"verdant-reach\",\"completedNodes\":[\"verdant-reach/camp\"],\"storyFlags\":[\"verdant-story-1\",\"kept-story\"]," +
            "\"capturedMonsterIds\":[\"leafkit\",\"aquafin\"],\"seenMonsterIds\":[\"leafkit\",\"aquafin\",\"flampio\"],\"depletedWildNodes\":[],\"coins\":250," +
            "\"currentNodes\":[{\"mapId\":\"verdant-reach\",\"nodeId\":\"camp\",\"facing\":0}],\"activeMonsterId\":\"leafkit\",\"equippedMonsterIds\":[\"leafkit\",\"aquafin\"]," +
            "\"monsterExperience\":[{\"monsterId\":\"leafkit\",\"experience\":900},{\"monsterId\":\"aquafin\",\"experience\":120}]," +
            "\"monsterHealth\":[{\"monsterId\":\"leafkit\",\"hp\":7}],\"farmSlots\":[\"aquafin\",\"\",\"\"]," +
            "\"learnedSkills\":[{\"monsterId\":\"leafkit\",\"skillIds\":[\"vine-lash\",\"leaf-guard\"]}]," +
            "\"equippedSkills\":[{\"monsterId\":\"leafkit\",\"skillIds\":[\"vine-lash\",\"leaf-guard\",\"\",\"\"]}]," +
            "\"skillUses\":[{\"monsterId\":\"leafkit\",\"skillId\":\"vine-lash\",\"spent\":3}],\"skillSeed\":5," +
            "\"monsterRecovery\":[{\"monsterId\":\"aquafin\",\"utcTicks\":638000000000000000,\"fraction\":0.25,\"inBattle\":false}]," +
            "\"inventory\":[{\"itemId\":\"herb-tonic\",\"count\":4},{\"itemId\":\"prism-grass\",\"count\":6}]}";

        [Serializable]
        private sealed class Pack
        {
            public int format; public string createdUtc; public bool testSession; public string appVersion;
            public int profileVersion, worldVersion; public string characterName, worldId;
            public string profile, world, digest;
        }

        [Serializable] private sealed class CheatSkills
        {
            public SkillSlots[] learnedSkills, equippedSkills;
        }

        [Serializable] private sealed class SkillSlots
        {
            public string monsterId;
            public string[] skillIds;
        }

        private string _root;
        private int _reloads;

        [SetUp] public void SetUp()
        {
            _root = Path.Combine(Path.GetTempPath(), "aevareth-portable-saves-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_root);
            _reloads = 0;
        }

        [TearDown] public void TearDown() { if (Directory.Exists(_root)) Directory.Delete(_root, true); }

        private SaveLocation Loc(string name, bool test = false, Func<string> reload = null)
        {
            string dir = Path.Combine(_root, name);
            Directory.CreateDirectory(dir);
            return new SaveLocation(dir, test, reload ?? (() => { _reloads++; return string.Empty; }));
        }

        private static void Seed(SaveLocation where, string profile = Profile, string world = World)
        {
            File.WriteAllText(where.ProfilePath, profile);
            if (world != null) File.WriteAllText(where.WorldPath, world);
        }

        [Test]
        public void FullCheatSaveKeepsUnlocksWithoutRepeatingTheSkillCatalog()
        {
            string fixture = Environment.GetEnvironmentVariable("AEVARETH_CHEAT_SAVE_FIXTURE");
            if (string.IsNullOrEmpty(fixture) || Environment.GetEnvironmentVariable("AEVARETH_PROFILE_CHEAT_SAVE") != "1")
                Assert.Ignore("Run the scoped full-cheat save profile to exercise the Android test library.");
            Assert.That(JourneySavePaths.IsTestSession, Is.True);
            var location = Loc("full-cheat", test: true);
            Assert.That(PortableJourneySaves.Import(location, fixture).Success, Is.True);
            string original = File.ReadAllText(location.WorldPath);
            var originalSlots = JsonUtility.FromJson<CheatSkills>(original).equippedSkills
                .ToDictionary(record => record.monsterId, record => record.skillIds);
            var session = new WorldSession(location.WorldPath);
            var catalog = AssetDatabase.FindAssets("t:MonsterDefinition",
                    new[] { "Assets/_Aevareth_Monster_Realm/Data/Adventure/Monsters" })
                .Select(AssetDatabase.GUIDToAssetPath).Select(AssetDatabase.LoadAssetAtPath<MonsterDefinition>).ToArray();
            Assert.That(session.GetOwnedMonsters("leafkit", catalog).Count, Is.EqualTo(174));
            Assert.That(session.TryUpdateRecovery("leafkit", catalog), Is.True, session.LastError);

            const int ticks = 20;
            var timer = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < ticks; i++)
                if (!session.TryUpdateRecovery()) Assert.Fail(session.LastError);
            timer.Stop();
            Assert.That(session.Save(), Is.True, session.LastError);
            string refreshed = File.ReadAllText(location.WorldPath);
            Assert.That(JsonUtility.FromJson<CheatSkills>(refreshed).learnedSkills, Is.Empty);
            var reopened = new WorldSession(location.WorldPath);
            foreach (var monster in reopened.GetOwnedMonsters("leafkit", catalog))
            {
                Assert.That(reopened.Progress.GetKnownSkillIds(monster), Is.EqualTo(BattleSkills.All.Select(skill => skill.Id)), monster.Id);
                Assert.That(reopened.Progress.GetEquippedSkills(monster).Select(skill => skill?.Id),
                    Is.EqualTo(originalSlots[monster.Id]), monster.Id);
            }
            var worlds = RealmAdventureCatalog.Load().Worlds;
            Assert.That(worlds, Has.Length.EqualTo(25));
            Assert.That(worlds.All(reopened.IsWorldUnlocked), Is.True);
            Assert.That(worlds.All(world => reopened.Progress.GetCurrentNodeId(world.Id) == session.Progress.GetCurrentNodeId(world.Id)), Is.True);
            TestContext.WriteLine($"CHEAT_RECOVERY ticks={ticks} milliseconds={timer.Elapsed.TotalMilliseconds:F1} " +
                $"worldBytes={new FileInfo(location.WorldPath).Length}");
        }

        private string Export(SaveLocation from, string name = "out.aevsave")
        {
            string file = Path.Combine(_root, name);
            var result = PortableJourneySaves.Export(from, file);
            Assert.That(result.Success, Is.True, result.ToString());
            return file;
        }

        private string Craft(string profile, string world, int format = 1, bool test = false, string digest = null)
        {
            byte[] p = Encoding.UTF8.GetBytes(profile), w = world == null ? new byte[0] : Encoding.UTF8.GetBytes(world);
            var pack = new Pack
            {
                format = format, createdUtc = DateTime.UtcNow.ToString("o"), testSession = test, appVersion = "t", profile = Convert.ToBase64String(p),
                world = Convert.ToBase64String(w), digest = digest ?? PortableJourneySaves.Digest(p, w)
            };
            string file = Path.Combine(_root, "crafted-" + Guid.NewGuid().ToString("N") + ".aevsave");
            File.WriteAllText(file, JsonUtility.ToJson(pack));
            return file;
        }

        private static string[] Snapshot(SaveLocation where) => new[]
        {
            File.Exists(where.ProfilePath) ? File.ReadAllText(where.ProfilePath) : null,
            File.Exists(where.WorldPath) ? File.ReadAllText(where.WorldPath) : null
        };

        // ---- First launch, status, naming -----------------------------------------------------------
        [Test] public void FirstLaunchWithoutASaveReportsNothingToLoadAndNothingToExport()
        {
            var empty = Loc("empty");
            Assert.That(PortableJourneySaves.HasSave(empty), Is.False);
            var status = PortableJourneySaves.GetAutosaveStatus(empty);
            Assert.That(status.HasSave, Is.False);
            Assert.That(status.Healthy, Is.True);
            Assert.That(status.Message, Does.Contain("no progress saved yet"));
            Assert.That(PortableJourneySaves.Export(empty, Path.Combine(_root, "none.aevsave")).Problem, Is.EqualTo(SaveProblem.NoSave));
            Assert.That(File.Exists(Path.Combine(_root, "none.aevsave")), Is.False);
        }

        [Test] public void AutosaveStatusReportsTheLastSavedTime()
        {
            var where = Loc("status"); Seed(where);
            var status = PortableJourneySaves.GetAutosaveStatus(where);
            Assert.That(status.HasSave && status.Healthy, Is.True);
            Assert.That(status.LastSavedUtc.HasValue, Is.True);
            Assert.That(status.Message, Does.StartWith("Autosave on - saved"));
        }

        [Test] public void DefaultFilenameFollowsTheDocumentedPattern()
        {
            Assert.That(PortableJourneySaves.SuggestName(false), Does.Match(@"^Aevareth_Save_\d{4}-\d{2}-\d{2}_\d{4}\.aevsave$"));
            Assert.That(PortableJourneySaves.SuggestName(true), Does.StartWith("Aevareth_TestSave_"));
        }

        // ---- Autosave / reopen ------------------------------------------------------------------------
        [Test] public void GameplayChangesAutosaveAndSurviveClosingAndReopening()
        {
            var where = Loc("autosave");
            File.WriteAllText(where.WorldPath, "{\"version\":7,\"monsterExperience\":[{\"monsterId\":\"leafkit\",\"experience\":1080}],\"monsterHealth\":[{\"monsterId\":\"leafkit\",\"hp\":7}]}");
            File.WriteAllText(where.ProfilePath, Profile);
            var authored = AssetDatabase.LoadAssetAtPath<MonsterDefinition>("Assets/_Aevareth_Monster_Realm/Data/Adventure/Monsters/leafkit.asset");
            var monster = Object.Instantiate(authored);
            try
            {
                var session = new WorldSession(where.WorldPath);
                Assert.That(session.TryAllocateStat("leafkit", MonsterStat.Offence, "leafkit", new[] { monster }), Is.True);
                var reopened = new WorldSession(where.WorldPath); // "closing and reopening the game"
                Assert.That(reopened.LastError, Is.Empty);
                Assert.That(reopened.LoadedSaveVersion, Is.EqualTo(WorldSession.CurrentSaveVersion));
                Assert.That(reopened.Progress.GetAllocation("leafkit").Total, Is.EqualTo(1));
                Assert.That(PortableJourneySaves.GetAutosaveStatus(where).HasSave, Is.True);
            }
            finally { Object.DestroyImmediate(monster); }
        }

        // ---- Export / import --------------------------------------------------------------------------
        [Test] public void ExportedPackageCarriesVersionMetadataAndAChecksum()
        {
            var source = Loc("source"); Seed(source);
            string text = File.ReadAllText(Export(source));
            Assert.That(text, Does.Contain("\"format\": 1"));
            Assert.That(text, Does.Contain("\"characterName\": \"Aelia\""));
            Assert.That(text, Does.Contain("\"worldId\": \"verdant-reach\""));
            Assert.That(text, Does.Contain("\"worldVersion\": 14"));
            Assert.That(text, Does.Match("\"digest\": \"[0-9a-f]{64}\""));
            Assert.That(Directory.GetFiles(_root, "*.tmp-*"), Is.Empty, "Atomic writes must leave no temporary file.");
            Assert.That(Directory.Exists(Path.Combine(source.Directory, "SaveValidation")) &&
                Directory.GetDirectories(Path.Combine(source.Directory, "SaveValidation")).Length > 0, Is.False);
        }

        [Test] public void ImportingASaveFromAnotherInstallationRestoresProgressExactly()
        {
            var other = Loc("other-install"); Seed(other);
            string file = Export(other);
            var mine = Loc("mine");
            Seed(mine, "{\"version\":3,\"characterId\":\"wanderer\",\"starterId\":\"aquafin\",\"characterName\":\"Old\",\"characterAge\":9,\"onboardingStage\":4,\"tutorialPage\":4}",
                "{\"version\":14,\"currentMapId\":\"tideglass-coast\",\"coins\":5}");
            string[] before = Snapshot(mine);

            var preview = PortableJourneySaves.ReadPreview(mine, file);
            Assert.That(preview.Success, Is.True, preview.ToString());
            Assert.That(preview.Preview.CharacterName, Is.EqualTo("Aelia"));
            Assert.That(preview.Preview.WorldName, Is.EqualTo("Verdant Reach"));
            Assert.That(preview.Preview.ExportedUtc.HasValue, Is.True);
            Assert.That(Snapshot(mine), Is.EqualTo(before), "Previewing must never touch live progress.");

            var result = PortableJourneySaves.Import(mine, file);
            Assert.That(result.Success, Is.True, result.ToString());
            Assert.That(_reloads, Is.EqualTo(1), "The session is reinitialised exactly once.");
            Assert.That(Snapshot(mine), Is.EqualTo(Snapshot(other)), "Profile and world restore together, byte for byte.");

            var world = new WorldSession(mine.WorldPath);
            Assert.That(world.LastError, Is.Empty);
            Assert.That(world.Progress.CurrentMapId, Is.EqualTo("verdant-reach"));
            Assert.That(world.Progress.Coins, Is.EqualTo(250));
            Assert.That(world.Progress.CapturedMonsterIds, Is.EquivalentTo(new[] { "leafkit", "aquafin" }));
            Assert.That(world.Progress.HasStoryFlag("kept-story"), Is.True);
            Assert.That(world.Progress.EquippedMonsterIds, Is.EqualTo(new[] { "leafkit", "aquafin" }));
            Assert.That(world.Progress.GetMonsterLevel("leafkit"), Is.EqualTo(9));
            Assert.That(world.Progress.Inventory["prism-grass"], Is.EqualTo(6));
            Assert.That(world.Progress.GetFarmMonster(0), Is.EqualTo("aquafin"));
            var profile = new JourneyProfileStore(mine.ProfilePath).Load();
            Assert.That(profile.CharacterName, Is.EqualTo("Aelia"));
            Assert.That(profile.StarterId, Is.EqualTo("leafkit"));

            var backups = PortableJourneySaves.ListBackups(mine);
            Assert.That(backups, Has.Length.EqualTo(1));
            var backed = File.ReadAllText(Path.Combine(mine.BackupRoot, backups[0], "journey-profile.json"));
            Assert.That(backed, Is.EqualTo(before[0]), "The replaced progress is recoverable.");
            Assert.That(File.Exists(mine.JournalPath), Is.False, "A finished transaction leaves no journal.");
        }

        [Test] public void ImportIntoAnEmptyInstallationNeedsNoBackup()
        {
            var other = Loc("o"); Seed(other); string file = Export(other);
            var fresh = Loc("fresh");
            Assert.That(PortableJourneySaves.Import(fresh, file).Success, Is.True);
            Assert.That(PortableJourneySaves.ListBackups(fresh), Is.Empty);
            Assert.That(Snapshot(fresh), Is.EqualTo(Snapshot(other)));
        }

        [Test] public void ASaveWithoutWorldProgressRoundTripsAndClearsStaleWorldData()
        {
            var other = Loc("o"); Seed(other, Profile, null); string file = Export(other);
            var mine = Loc("mine"); Seed(mine);
            Assert.That(PortableJourneySaves.Import(mine, file).Success, Is.True);
            Assert.That(File.Exists(mine.WorldPath), Is.False, "Imported data is never merged with existing world progress.");
        }

        // ---- Legacy versions -----------------------------------------------------------------------------
        [Test] public void EveryLegacyWorldVersionExportsAndImports([NUnit.Framework.Range(1, 14)] int version)
        {
            var legacy = Loc("legacy"); Seed(legacy, Profile, "{\"version\":" + version + ",\"currentMapId\":\"verdant-reach\",\"coins\":3}");
            string file = Export(legacy);
            var mine = Loc("mine");
            var result = PortableJourneySaves.Import(mine, file);
            Assert.That(result.Success, Is.True, result.ToString());
            Assert.That(File.ReadAllText(mine.WorldPath), Is.EqualTo(File.ReadAllText(legacy.WorldPath)), "Legacy documents are preserved untouched.");
            Assert.That(new WorldSession(mine.WorldPath).LoadedSaveVersion, Is.EqualTo(version));
        }

        [TestCase("{\"version\":1,\"characterId\":\"wanderer\",\"starterId\":\"leafkit\"}", JourneyOnboardingStage.Complete)]
        [TestCase("{\"version\":2,\"characterId\":\"wayfarer\",\"starterId\":\"aquafin\",\"characterName\":\"Mira\",\"characterAge\":30}", JourneyOnboardingStage.Complete)]
        [TestCase("{\"version\":2,\"characterId\":\"wayfarer\",\"characterName\":\"Mira\",\"characterAge\":30}", JourneyOnboardingStage.StarterSelection)]
        public void LegacyProfilesImportWithTheirRoutingIntact(string profile, JourneyOnboardingStage stage)
        {
            var legacy = Loc("legacy"); Seed(legacy, profile, null);
            string file = Export(legacy);
            var mine = Loc("mine");
            Assert.That(PortableJourneySaves.Import(mine, file).Success, Is.True);
            Assert.That(new JourneyProfileStore(mine.ProfilePath).Load().OnboardingStage, Is.EqualTo(stage));
        }

        // ---- Rejection matrix ------------------------------------------------------------------------------
        private void AssertRejected(string file, params SaveProblem[] allowed)
        {
            var mine = Loc("guarded-" + Guid.NewGuid().ToString("N").Substring(0, 6)); Seed(mine);
            string[] before = Snapshot(mine);
            var preview = PortableJourneySaves.ReadPreview(mine, file);
            var import = PortableJourneySaves.Import(mine, file);
            Assert.That(preview.Success, Is.False); Assert.That(import.Success, Is.False);
            Assert.That(allowed, Does.Contain(import.Problem), import.ToString());
            Assert.That(import.Message, Is.Not.Empty);
            Assert.That(import.Message, Does.Not.Contain(_root), "Messages must not expose filesystem paths.");
            Assert.That(Snapshot(mine), Is.EqualTo(before), "A rejected file never changes progress.");
            Assert.That(PortableJourneySaves.ListBackups(mine), Is.Empty);
            Assert.That(_reloads, Is.Zero);
        }

        [Test] public void MissingFileIsReported() => AssertRejected(Path.Combine(_root, "gone.aevsave"), SaveProblem.Missing);

        [Test] public void EmptyAndNonSaveFilesAreReported()
        {
            string empty = Path.Combine(_root, "empty.aevsave"); File.WriteAllBytes(empty, new byte[0]);
            AssertRejected(empty, SaveProblem.NotASave);
            string text = Path.Combine(_root, "notes.aevsave"); File.WriteAllText(text, "hello, this is not a save");
            AssertRejected(text, SaveProblem.NotASave);
            string unrelated = Path.Combine(_root, "other.aevsave"); File.WriteAllText(unrelated, "{\"hello\":1}");
            AssertRejected(unrelated, SaveProblem.NotASave);
        }

        [Test] public void TruncatedAndTamperedFilesAreCorrupted()
        {
            var source = Loc("s"); Seed(source);
            string good = File.ReadAllText(Export(source));
            string truncated = Path.Combine(_root, "t.aevsave"); File.WriteAllText(truncated, good.Substring(0, good.Length / 2));
            AssertRejected(truncated, SaveProblem.Corrupted, SaveProblem.NotASave);
            // Flip one base64 character of the profile: the checksum must catch it.
            int at = good.IndexOf("\"profile\": \"", StringComparison.Ordinal) + 20;
            char flip = good[at] == 'A' ? 'B' : 'A';
            string tampered = Path.Combine(_root, "x.aevsave"); File.WriteAllText(tampered, good.Substring(0, at) + flip + good.Substring(at + 1));
            AssertRejected(tampered, SaveProblem.Corrupted);
            string badBase64 = Path.Combine(_root, "b.aevsave"); File.WriteAllText(badBase64, good.Replace("\"profile\": \"", "\"profile\": \"!!"));
            AssertRejected(badBase64, SaveProblem.Corrupted);
        }

        [Test] public void IncompatibleVersionsAreReported()
        {
            AssertRejected(Craft(Profile, World, format: 99), SaveProblem.Incompatible);
            AssertRejected(Craft("{\"version\":99,\"characterId\":\"wayfarer\"}", World), SaveProblem.Incompatible);
            AssertRejected(Craft(Profile, "{\"version\":99,\"currentMapId\":\"verdant-reach\"}"), SaveProblem.Incompatible);
            AssertRejected(Craft(Profile, "{\"version\":14,\"coins\":-5}"), SaveProblem.Incompatible);
            AssertRejected(Craft(Profile, "{not json"), SaveProblem.Incompatible);
        }

        [Test] public void MissingRequiredDataIsReported()
        {
            AssertRejected(Craft("{\"version\":3}", World), SaveProblem.InvalidProgress);
            AssertRejected(Craft("{\"version\":3,\"characterId\":\"hacker\"}", World), SaveProblem.Incompatible, SaveProblem.InvalidProgress);
        }

        [Test] public void OversizedFilesAreRefusedWithoutReading()
        {
            string big = Path.Combine(_root, "big.aevsave");
            using (var s = File.Create(big)) s.SetLength(PortableJourneySaves.MaximumBytes + 1);
            AssertRejected(big, SaveProblem.TooLarge);
        }

        // ---- Rollback, interruption -----------------------------------------------------------------------------
        [Test] public void AFailedReloadRollsBackBothDocumentsAndKeepsOldProgress()
        {
            var other = Loc("o"); Seed(other); string file = Export(other);
            int calls = 0;
            var mine = Loc("mine", false, () => ++calls == 1 ? "boom" : string.Empty);
            Seed(mine, Profile.Replace("Aelia", "Keeper"), "{\"version\":14,\"currentMapId\":\"tideglass-coast\",\"coins\":77}");
            string[] before = Snapshot(mine);
            var result = PortableJourneySaves.Import(mine, file);
            Assert.That(result.Problem, Is.EqualTo(SaveProblem.RolledBack));
            Assert.That(result.RollbackFailed, Is.False);
            Assert.That(Snapshot(mine), Is.EqualTo(before));
            Assert.That(calls, Is.EqualTo(2), "The session is reloaded again from the restored documents.");
            Assert.That(File.Exists(mine.JournalPath), Is.False);
        }

        [Test] public void AThrowingReloadAlsoRollsBack()
        {
            var other = Loc("o"); Seed(other); string file = Export(other);
            int calls = 0;
            var mine = Loc("mine", false, () => { if (++calls == 1) throw new InvalidOperationException("x"); return string.Empty; });
            Seed(mine, Profile.Replace("Aelia", "Keeper"), null);
            string[] before = Snapshot(mine);
            Assert.That(PortableJourneySaves.Import(mine, file).Success, Is.False);
            Assert.That(Snapshot(mine), Is.EqualTo(before));
        }

        private static void CopyTree(string from, string to)
        {
            Directory.CreateDirectory(to);
            foreach (string f in Directory.GetFiles(from)) File.Copy(f, Path.Combine(to, Path.GetFileName(f)), true);
            foreach (string d in Directory.GetDirectories(from)) CopyTree(d, Path.Combine(to, Path.GetFileName(d)));
        }

        [Test] public void AnInterruptedImportIsRolledBackOnTheNextLaunch()
        {
            var other = Loc("o"); Seed(other); string file = Export(other);
            string frozen = Path.Combine(_root, "frozen-crash-state");
            SaveLocation mine = null;
            int captures = 0;
            mine = Loc("mine", false, () => { if (captures++ == 0) CopyTree(mine.Directory, frozen); return "simulate crash here"; });
            Seed(mine, Profile.Replace("Aelia", "Keeper"), "{\"version\":14,\"currentMapId\":\"tideglass-coast\",\"coins\":77}");
            string[] before = Snapshot(mine);
            PortableJourneySaves.Import(mine, file);

            // Emulate a process death right after the live documents were replaced but before commit.
            Directory.Delete(mine.Directory, true); CopyTree(frozen, mine.Directory);
            Assert.That(File.Exists(mine.JournalPath), Is.True);
            Assert.That(Snapshot(mine), Is.EqualTo(Snapshot(other)), "The crash state holds the half-applied import.");
            File.WriteAllText(mine.WorldPath, "{\"version\":14,"); // torn write of the second document
            Assert.That(PortableJourneySaves.RecoverInterruptedTransaction(mine), Is.True);
            Assert.That(Snapshot(mine), Is.EqualTo(before), "Both documents return to the previous valid save.");
            Assert.That(File.Exists(mine.JournalPath), Is.False);
            Assert.That(PortableJourneySaves.RecoverInterruptedTransaction(mine), Is.False, "Recovery is idempotent.");
        }

        [Test] public void ALegacyImportThatFinishedWritingIsNotUndoneByRecovery()
        {
            var other = Loc("o"); Seed(other); string file = Export(other);
            var mine = Loc("mine");
            Seed(mine, Profile.Replace("Aelia", "Keeper"), null);
            Assert.That(PortableJourneySaves.Import(mine, file).Success, Is.True);
            // Journals before format 1 used the intended digest as their commit acknowledgement.
            string digest = PortableJourneySaves.Digest(File.ReadAllBytes(mine.ProfilePath), File.ReadAllBytes(mine.WorldPath));
            File.WriteAllText(mine.JournalPath, "{\"backup\":\"" + PortableJourneySaves.ListBackups(mine)[0] +
                "\",\"expectedDigest\":\"" + digest + "\",\"kind\":\"before-import\"}");
            Assert.That(PortableJourneySaves.RecoverInterruptedTransaction(mine), Is.False);
            Assert.That(Snapshot(mine), Is.EqualTo(Snapshot(other)));
            Assert.That(File.Exists(mine.JournalPath), Is.False);
        }

        // ---- New Game -------------------------------------------------------------------------------------------
        [Test] public void StartingNewWithoutASaveCreatesNoBackupAndReloadsTheSession()
        {
            var fresh = Loc("fresh");
            Assert.That(PortableJourneySaves.StartNew(fresh).Success, Is.True);
            Assert.That(PortableJourneySaves.ListBackups(fresh), Is.Empty);
            Assert.That(_reloads, Is.EqualTo(1));
        }

        [Test] public void StartingNewKeepsTheOldSaveAsARecoverableBackup()
        {
            var mine = Loc("mine"); Seed(mine); string[] before = Snapshot(mine);
            Assert.That(PortableJourneySaves.StartNew(mine).Success, Is.True);
            Assert.That(PortableJourneySaves.HasSave(mine), Is.False, "A fresh journey starts with no progress.");
            var backups = PortableJourneySaves.ListBackups(mine);
            Assert.That(backups, Has.Length.EqualTo(1));
            Assert.That(backups[0], Does.StartWith("before-new-"));
            Assert.That(PortableJourneySaves.RestoreBackup(mine, backups[0]).Success, Is.True);
            Assert.That(Snapshot(mine), Is.EqualTo(before), "The backup restores the previous journey exactly.");
        }

        [Test] public void AFailedNewGameReloadRestoresTheOldJourney()
        {
            int calls = 0;
            var mine = Loc("mine", false, () => ++calls == 1 ? "boom" : string.Empty);
            Seed(mine); string[] before = Snapshot(mine);
            Assert.That(PortableJourneySaves.StartNew(mine).Problem, Is.EqualTo(SaveProblem.RolledBack));
            Assert.That(Snapshot(mine), Is.EqualTo(before));
        }

        [Test] public void RestoreBackupRejectsUnknownOrTraversingNames()
        {
            var mine = Loc("mine"); Seed(mine);
            Assert.That(PortableJourneySaves.RestoreBackup(mine, "nope").Problem, Is.EqualTo(SaveProblem.Missing));
            Assert.That(PortableJourneySaves.RestoreBackup(mine, "..").Problem, Is.EqualTo(SaveProblem.Missing));
            Assert.That(PortableJourneySaves.RestoreBackup(mine, "../mine").Problem, Is.EqualTo(SaveProblem.Missing));
        }

        // ---- Isolation ------------------------------------------------------------------------------------------
        [Test] public void TestSessionAndProductionSavesCannotBeInterchanged()
        {
            var test = Loc("test", true); Seed(test);
            var production = Loc("production", false); Seed(production);
            string testFile = Export(test, "test.aevsave"), prodFile = Export(production, "prod.aevsave");
            string[] before = Snapshot(production);
            var rejected = PortableJourneySaves.Import(production, testFile);
            Assert.That(rejected.Problem, Is.EqualTo(SaveProblem.WrongEnvironment));
            Assert.That(Snapshot(production), Is.EqualTo(before));
            Assert.That(PortableJourneySaves.Import(Loc("test2", true), prodFile).Problem, Is.EqualTo(SaveProblem.WrongEnvironment));
            Assert.That(PortableJourneySaves.Import(Loc("test3", true), testFile).Success, Is.True);
        }

        [Test] public void TheDefaultLocationIsTheIsolatedTestStorageDuringExplicitTestSessions()
        {
            string session = Environment.GetEnvironmentVariable("AEVARETH_TEST_SESSION");
            if (string.IsNullOrEmpty(session)) Assert.Ignore("Launch with AEVARETH_TEST_SESSION to verify the scoped default location.");
            var def = SaveLocation.Default;
            Assert.That(def.IsTestSession, Is.True);
            Assert.That(def.Directory, Does.Contain(Path.Combine("Temp", "AevarethTests", session)));
            Assert.That(def.Directory, Is.Not.EqualTo(Path.GetFullPath(Application.persistentDataPath)));
        }

        [Test] public void TheNewProductTitleKeepsExistingJourneyStorageAndAndroidPackage()
        {
            Assert.That(PlayerSettings.productName, Is.EqualTo("GodMon Monsters of the Gods"));
            Assert.That(PlayerSettings.GetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.Android),
                Is.EqualTo("com.DefaultCompany.aevareth_monster"));

            const string company = "DefaultCompany";
            string oldDirectory = Path.Combine(_root, company, "aevareth_monster");
            string newDirectory = Path.Combine(_root, company, "new-title");
            var oldSave = new SaveLocation(oldDirectory, false);
            Directory.CreateDirectory(oldSave.Directory);
            Seed(oldSave);
            var resolve = typeof(JourneySavePaths).GetMethod("ResolveDesktopDirectory",
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
            Assert.That(resolve, Is.Not.Null);
            string Resolve(string directory, string product, bool macPlayer = false) =>
                (string)resolve.Invoke(null, new object[] { directory, company, product, macPlayer });
            Assert.That(Resolve(newDirectory, "Isolated playtest"), Is.EqualTo(newDirectory));
            Assert.That(Resolve(oldDirectory, "aevareth_monster"), Is.EqualTo(oldDirectory));
            foreach (string title in new[] { PlayerSettings.productName, "GodMon: Monsters of the Gods" })
            {
                var rebranded = new SaveLocation(Resolve(newDirectory, title), false);
                Assert.That(rebranded.Directory, Is.EqualTo(oldDirectory));
                Assert.That(File.ReadAllText(rebranded.ProfilePath), Is.EqualTo(Profile));
                Assert.That(File.ReadAllText(rebranded.WorldPath), Is.EqualTo(World));
            }

            string macDirectory = Path.Combine(_root, "unity.DefaultCompany.new-title");
            Assert.That(Resolve(macDirectory, PlayerSettings.productName, macPlayer: true), Is.EqualTo(oldDirectory));
            string separateMacDirectory = Path.Combine(_root, "separate", "unity.DefaultCompany.new-title");
            string oldMacDirectory = Path.Combine(_root, "separate", "unity.DefaultCompany.aevareth_monster");
            Assert.That(Resolve(separateMacDirectory, PlayerSettings.productName, macPlayer: true), Is.EqualTo(oldMacDirectory));
        }

        [Test] public void ExportRefusesToOverwriteTheActiveSave()
        {
            var mine = Loc("mine"); Seed(mine); string[] before = Snapshot(mine);
            Assert.That(PortableJourneySaves.Export(mine, mine.ProfilePath).Success, Is.False);
            Assert.That(PortableJourneySaves.Export(mine, mine.WorldPath).Success, Is.False);
            Assert.That(Snapshot(mine), Is.EqualTo(before));
        }

        [Test] public void ExportingAnUnreadableLiveSaveIsRefusedWithoutWritingAFile()
        {
            var mine = Loc("mine"); Seed(mine, "{broken", null);
            string target = Path.Combine(_root, "x.aevsave");
            Assert.That(PortableJourneySaves.Export(mine, target).Success, Is.False);
            Assert.That(File.Exists(target), Is.False);
        }

        [Test] public void WorldNamesAreReadableWithoutRequiringCatalogAssets()
        {
            Assert.That(PortableJourneySaves.WorldDisplayName("verdant-reach"), Is.EqualTo("Verdant Reach"));
            Assert.That(PortableJourneySaves.WorldDisplayName(""), Is.EqualTo("Journey beginning"));
        }
    }
}

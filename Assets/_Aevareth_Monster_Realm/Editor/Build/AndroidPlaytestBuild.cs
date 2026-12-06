using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Aevareth.Core;
using Aevareth.Core.Advertising;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace Aevareth.Editor
{
    /// <summary>Builds a debug-signed, non-development APK for an explicit device playtest.</summary>
    public static class AndroidPlaytestBuild
    {
        private const string SceneRoot = "Assets/_Aevareth_Monster_Realm/Scenes/";
        private const string MonsterRoot = "Assets/_Aevareth_Monster_Realm/Art/Monsters/";
        private const string MonsterAtlasRoot = "Assets/_Aevareth_Monster_Realm/Art/Atlases/Monsters/";

        internal const string AdventurePackage = "com.aevareth.monster.adventure.test";

        public static void Build() => BuildIsolated(AdventurePackage, "Aevareth Adventure Playtest");

        internal static void BuildIsolated(string identifier, string productName)
        {
            RequireBatchTestSession();
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
                throw new InvalidOperationException("Start the batch Editor with -buildTarget Android.");
            if (!AdsSafety.IsTestApplicationId(identifier))
                throw new InvalidOperationException("An isolated APK requires a recognized test application ID.");

            string output = NewPath("AEVARETH_PLAYTEST_APK", ".apk");
            string receiptPath = NewPath("AEVARETH_PLAYTEST_RECEIPT", ".json");
            bool cheatBuild = string.Equals(Environment.GetEnvironmentVariable("AEVARETH_ANDROID_CHEAT_BUILD"), "1", StringComparison.Ordinal);
            bool adventureProfile = identifier == AdventurePackage && !cheatBuild &&
                Environment.GetEnvironmentVariable("AEVARETH_ADVENTURE_PROFILE") == "1";
            if (cheatBuild && !identifier.EndsWith(".test", StringComparison.Ordinal))
                throw new InvalidOperationException("An Android cheat APK requires a separate .test application ID.");

            string[] scenes = EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path).ToArray();
            string[] established = { "Bootstrap/Bootstrap", "Onboarding/Onboarding", "Character Creation/Character Creation",
                "Starter Selection/Starter Selection", "Home/Home", "World Map/World Map", "Battle/Battle" };
            if (!scenes.Take(established.Length).SequenceEqual(established.Select(path => SceneRoot + path + ".unity")) ||
                !scenes.Contains(SceneRoot + "Platformer/Verdant Reach.unity") ||
                scenes.Any(scene => !scene.StartsWith(SceneRoot, StringComparison.Ordinal) || !File.Exists(scene)))
                throw new InvalidOperationException("The enabled game scenes must exist, with Bootstrap first and Verdant Reach included.");

            Directory.CreateDirectory(Path.GetDirectoryName(output));
            Directory.CreateDirectory(Path.GetDirectoryName(receiptPath));
            WithPlaytestSettings(identifier, productName, cheatBuild, adventureProfile, () =>
            {
                BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = scenes, locationPathName = output, target = BuildTarget.Android,
                    options = BuildOptions.DetailedBuildReport | (cheatBuild ? BuildOptions.Development | BuildOptions.AllowDebugging : BuildOptions.None),
                    extraScriptingDefines = cheatBuild ? new[] { "AEVARETH_ANDROID_CHEAT_TEST" } :
                        adventureProfile ? new[] { "AEVARETH_ADVENTURE_PROFILE" } : Array.Empty<string>()
                });
                var receipt = CreateReceipt(report, output, scenes, false);
                File.WriteAllText(receiptPath, JsonUtility.ToJson(receipt, true));
                if (report.summary.result != BuildResult.Succeeded || !File.Exists(output))
                    throw new InvalidOperationException("Playtest APK build failed; inspect its receipt and Editor log.");
                if (receipt.applicationId != identifier)
                    throw new InvalidOperationException("The built APK did not use the selected playtest package.");
            });
            Debug.Log("AEVARETH_PLAYTEST_BUILD_SUCCEEDED " + output + " applicationId=" + identifier);
        }

        private static void WithPlaytestSettings(string identifier, string productName, bool cheatBuild, bool adventureProfile, Action build)
        {
            using var files = new PlaytestBuildFiles();
            var backend = PlayerSettings.GetScriptingBackend(NamedBuildTarget.Android);
            var architectures = PlayerSettings.Android.targetArchitectures;
            var orientation = PlayerSettings.defaultInterfaceOrientation;
            bool portrait = PlayerSettings.allowedAutorotateToPortrait;
            bool upsideDown = PlayerSettings.allowedAutorotateToPortraitUpsideDown;
            bool landscapeLeft = PlayerSettings.allowedAutorotateToLandscapeLeft;
            bool landscapeRight = PlayerSettings.allowedAutorotateToLandscapeRight;
            bool customKeystore = PlayerSettings.Android.useCustomKeystore;
            bool splitBinary = PlayerSettings.Android.splitApplicationBinary;
            bool appBundle = EditorUserBuildSettings.buildAppBundle;
            bool exportProject = EditorUserBuildSettings.exportAsGoogleAndroidProject;
            bool development = EditorUserBuildSettings.development;
            bool debugging = EditorUserBuildSettings.allowDebugging;
            bool profiler = EditorUserBuildSettings.connectProfiler;
            bool frameTimings = PlayerSettings.enableFrameTimingStats;
            try
            {
                PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
                PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
                PlayerSettings.defaultInterfaceOrientation = UIOrientation.Portrait;
                PlayerSettings.allowedAutorotateToPortrait = true;
                PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
                PlayerSettings.allowedAutorotateToLandscapeLeft = false;
                PlayerSettings.allowedAutorotateToLandscapeRight = false;
                PlayerSettings.Android.useCustomKeystore = false;
                PlayerSettings.Android.splitApplicationBinary = false;
                EditorUserBuildSettings.buildAppBundle = false;
                EditorUserBuildSettings.exportAsGoogleAndroidProject = false;
                EditorUserBuildSettings.development = cheatBuild;
                EditorUserBuildSettings.allowDebugging = cheatBuild;
                EditorUserBuildSettings.connectProfiler = false;
                if (adventureProfile) PlayerSettings.enableFrameTimingStats = true;
                WithPlaytestIdentity(identifier, productName, build);
            }
            finally
            {
                PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, backend);
                PlayerSettings.Android.targetArchitectures = architectures;
                PlayerSettings.defaultInterfaceOrientation = orientation;
                PlayerSettings.allowedAutorotateToPortrait = portrait;
                PlayerSettings.allowedAutorotateToPortraitUpsideDown = upsideDown;
                PlayerSettings.allowedAutorotateToLandscapeLeft = landscapeLeft;
                PlayerSettings.allowedAutorotateToLandscapeRight = landscapeRight;
                PlayerSettings.Android.useCustomKeystore = customKeystore;
                PlayerSettings.Android.splitApplicationBinary = splitBinary;
                EditorUserBuildSettings.buildAppBundle = appBundle;
                EditorUserBuildSettings.exportAsGoogleAndroidProject = exportProject;
                EditorUserBuildSettings.development = development;
                EditorUserBuildSettings.allowDebugging = debugging;
                EditorUserBuildSettings.connectProfiler = profiler;
                PlayerSettings.enableFrameTimingStats = frameTimings;
            }
        }

        private sealed class PlaytestBuildFiles : IDisposable
        {
            private const string ResourcesFolder = "Assets/Resources";
            private static readonly string[] Files =
            {
                "ProjectSettings/ProjectSettings.asset",
                ResourcesFolder + "/PerformanceTestRunInfo.json",
                ResourcesFolder + "/PerformanceTestRunInfo.json.meta",
                ResourcesFolder + "/PerformanceTestRunSettings.json",
                ResourcesFolder + "/PerformanceTestRunSettings.json.meta",
                ResourcesFolder + ".meta"
            };

            private readonly bool _hadFolder = Directory.Exists(ResourcesFolder);
            private readonly string _backup = Path.Combine("Temp", "AndroidPlaytestRestore-" + Guid.NewGuid().ToString("N"));
            private readonly byte[][] _originals = Files.Select(path => File.Exists(path) ? File.ReadAllBytes(path) : null).ToArray();

            public PlaytestBuildFiles()
            {
                // Reserve the original bytes on the project volume before the build can exhaust its staging space.
                Directory.CreateDirectory(_backup);
                try
                {
                    for (int i = 0; i < Files.Length; i++)
                        if (_originals[i] != null) File.WriteAllBytes(Backup(i), _originals[i]);
                }
                catch { RemoveBackup(); throw; }
            }

            public void Dispose()
            {
                // A failed build can serialize temporary PlayerSettings and skip the performance package's post-build cleanup.
                // Move the reserved original back atomically and retain any untouched user files and original GUIDs.
                if (_hadFolder) Directory.CreateDirectory(ResourcesFolder);
                for (int i = 0; i < Files.Length; i++)
                {
                    string path = Files[i];
                    byte[] original = _originals[i];
                    if (original == null)
                    {
                        if (path == ResourcesFolder + ".meta" && Directory.Exists(ResourcesFolder) &&
                            Directory.EnumerateFileSystemEntries(ResourcesFolder).Any()) continue;
                        if (File.Exists(path)) File.Delete(path);
                    }
                    else if (File.Exists(path))
                    {
                        if (!File.ReadAllBytes(path).SequenceEqual(original))
                            JourneyFileReplacement.ReplaceExisting(Backup(i), path);
                    }
                    else
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(path));
                        File.Move(Backup(i), path);
                    }
                }
                if (!_hadFolder && Directory.Exists(ResourcesFolder) && !Directory.EnumerateFileSystemEntries(ResourcesFolder).Any())
                    Directory.Delete(ResourcesFolder);
                RemoveBackup();
            }

            private string Backup(int index) => Path.Combine(_backup, index.ToString());

            private void RemoveBackup()
            {
                for (int i = 0; i < Files.Length; i++)
                    if (File.Exists(Backup(i))) File.Delete(Backup(i));
                Directory.Delete(_backup);
            }
        }

        private static void WithPlaytestIdentity(string identifier, string label, Action build)
        {
            if (PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android) == identifier)
                throw new InvalidOperationException("The playtest package must differ from the project's Android identity.");
            string originalProduct = PlayerSettings.productName;
            // A project can inherit its Android ID without a serialized Android entry. Preserve that distinction.
            var settings = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset").OfType<PlayerSettings>().Single();
            using var before = new SerializedObject(settings);
            var ids = before.FindProperty("applicationIdentifier");
            var overrides = before.FindProperty("overrideDefaultApplicationIdentifier");
            if (ids == null || overrides == null) throw new InvalidOperationException("Missing Android identity settings.");
            try
            {
                using var current = new SerializedObject(settings);
                current.FindProperty("overrideDefaultApplicationIdentifier").boolValue = true;
                current.ApplyModifiedPropertiesWithoutUndo();
                PlayerSettings.productName = label;
                PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, identifier);
                if (PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android) != identifier)
                    throw new InvalidOperationException("Unity could not activate the isolated playtest package.");
                build();
            }
            finally
            {
                PlayerSettings.productName = originalProduct;
                using var restore = new SerializedObject(settings);
                restore.CopyFromSerializedProperty(ids);
                restore.CopyFromSerializedProperty(overrides);
                restore.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        /// <summary>Re-reads the retained detailed report without rebuilding or changing build settings.</summary>
        public static void CaptureLastBuildReceipt()
        {
            RequireBatchTestSession();
            string output = ExistingPath("AEVARETH_PLAYTEST_APK", ".apk");
            string receiptPath = NewPath("AEVARETH_PLAYTEST_RECEIPT", ".json");
            BuildReport report = BuildReport.GetLatestReport();
            if (report == null || report.summary.platform != BuildTarget.Android || report.summary.result != BuildResult.Succeeded ||
                string.IsNullOrWhiteSpace(report.summary.outputPath) ||
                !string.Equals(Path.GetFullPath(report.summary.outputPath), output, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("The retained report must be a successful Android build of AEVARETH_PLAYTEST_APK.");
            if (report.packedAssets == null || report.packedAssets.Length == 0)
                throw new InvalidOperationException("The retained build report has no detailed packed assets.");
            string[] scenes = report.scenesUsingAssets.SelectMany(group => group.list)
                .SelectMany(asset => asset.scenePaths).Distinct().OrderBy(path => path, StringComparer.Ordinal).ToArray();
            Directory.CreateDirectory(Path.GetDirectoryName(receiptPath));
            File.WriteAllText(receiptPath, JsonUtility.ToJson(CreateReceipt(report, output, scenes, true), true));
            Debug.Log("AEVARETH_PLAYTEST_RECEIPT_CAPTURED " + receiptPath + " apk=" + output);
        }

        private static void RequireBatchTestSession()
        {
            if (!Application.isBatchMode || !JourneySavePaths.IsTestSession)
                throw new InvalidOperationException("A batch Editor and AEVARETH_TEST_SESSION are required.");
            JourneySavePaths.ResolveDirectory(Environment.GetEnvironmentVariable("AEVARETH_TEST_SESSION"));
            PlatformerWorldSceneAuthoring.RequireIdleCleanScenes();
        }

        private static Receipt CreateReceipt(BuildReport report, string output, string[] scenes, bool retainedReport)
        {
            string[] atlasPaths = AssetDatabase.FindAssets("t:SpriteAtlas").Select(AssetDatabase.GUIDToAssetPath).ToArray();
            var duplicate = atlasPaths.GroupBy(Path.GetFileNameWithoutExtension, StringComparer.Ordinal)
                .FirstOrDefault(group => group.Count() > 1 && group.Any(path => path.StartsWith(MonsterAtlasRoot, StringComparison.Ordinal)));
            if (duplicate != null) throw new InvalidOperationException("Monster atlas names must be globally unique: " + duplicate.Key);
            var packed = report.packedAssets.SelectMany(file => file.contents.Select(asset =>
            {
                string path = string.IsNullOrEmpty(asset.sourceAssetPath)
                    ? AssetDatabase.GUIDToAssetPath(asset.sourceAssetGUID.ToString()) : asset.sourceAssetPath;
                return new
                {
                    file = file.shortPath, asset, path,
                    classification = ClassifyPackedPath(path, asset.type == typeof(Texture2D), atlasPaths)
                };
            })).ToArray();
            var receipt = new Receipt
            {
                completedUtc = CompletionUtc(report.summary), unity = Application.unityVersion,
                result = report.summary.result.ToString(), apk = output,
                applicationId = PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android),
                company = retainedReport ? null : PlayerSettings.companyName, product = PlayerSettings.productName,
                version = PlayerSettings.bundleVersion, versionCode = PlayerSettings.Android.bundleVersionCode,
                capturedFromLastBuild = retainedReport,
                scenes = scenes, bytes = report.summary.totalSize,
                apkFileBytes = File.Exists(output) ? new FileInfo(output).Length : 0,
                seconds = report.summary.totalTime.TotalSeconds,
                errors = report.summary.totalErrors, warnings = report.summary.totalWarnings,
                packedMonsterAssets = packed.Where(entry => entry.classification.monsterPath != null)
                    .GroupBy(entry => entry.classification.monsterPath, StringComparer.Ordinal)
                    .Select(group => new PackedMonsterAsset
                    {
                        path = group.Key, bytes = group.Aggregate(0UL, (total, entry) => total + entry.asset.packedSize)
                    }).OrderBy(asset => asset.path, StringComparer.Ordinal).ToArray(),
                generatedMonsterTextureAssets = packed.Where(entry => entry.classification.generatedAtlas)
                    .Select(entry => PhysicalTexture(entry.file, entry.asset, entry.path, entry.classification.monsterPath)).ToArray(),
                unclassifiedTexture2DAssets = packed.Where(entry => entry.classification.unclassifiedTexture)
                    .Select(entry => PhysicalTexture(entry.file, entry.asset, entry.path, null)).ToArray(),
                messages = report.steps.SelectMany(step => step.messages)
                    .Where(message => message.type == LogType.Warning || message.type == LogType.Error || message.type == LogType.Exception)
                    .Select(message => message.type + ": " + message.content).Distinct().ToArray()
            };
            receipt.packedMonsterBytes = receipt.packedMonsterAssets.Aggregate(0UL, (total, asset) => total + asset.bytes);
            receipt.generatedMonsterTextureBytes = receipt.generatedMonsterTextureAssets.Aggregate(0UL, (total, asset) => total + asset.bytes);
            receipt.unclassifiedTexture2DBytes = receipt.unclassifiedTexture2DAssets.Aggregate(0UL, (total, asset) => total + asset.bytes);
            if (report.summary.result == BuildResult.Succeeded) ReadApkIdentity(output, receipt);
            return receipt;
        }

        private static string CompletionUtc(BuildSummary summary)
        {
            // Unity stores UTC ticks but constructs buildEndedAt with DateTimeKind.Unspecified.
            return DateTime.SpecifyKind(summary.buildEndedAt, DateTimeKind.Utc).ToString("o");
        }

        private static void ReadApkIdentity(string apk, Receipt receipt)
        {
            string sdk = Path.Combine(BuildPipeline.GetPlaybackEngineDirectory(BuildTarget.Android, BuildOptions.None), "SDK");
#if UNITY_ANDROID
            if (!string.IsNullOrEmpty(UnityEditor.Android.AndroidExternalToolsSettings.sdkRootPath))
                sdk = UnityEditor.Android.AndroidExternalToolsSettings.sdkRootPath;
#endif
            string executable = Application.platform == RuntimePlatform.WindowsEditor ? "aapt.exe" : "aapt";
            var aapt = Directory.EnumerateDirectories(Path.Combine(sdk, "build-tools"))
                .Select(dir => new { path = Path.Combine(dir, executable), version = Version.TryParse(Path.GetFileName(dir), out var v) ? v : new Version() })
                .Where(tool => File.Exists(tool.path)).OrderByDescending(tool => tool.version).First();
            using var process = Process.Start(new ProcessStartInfo(aapt.path, "dump badging \"" + apk.Replace("\"", "\\\"") + "\"")
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true
            });
            var error = process.StandardError.ReadToEndAsync();
            string badging = process.StandardOutput.ReadToEnd();
            process.WaitForExit();
            if (process.ExitCode != 0) throw new InvalidOperationException("Could not inspect built APK: " + error.GetAwaiter().GetResult());
            var package = Regex.Match(badging, @"^package: name='([^']+)' versionCode='(\d+)' versionName='([^']*)'", RegexOptions.Multiline);
            var label = Regex.Match(badging, @"^application-label:'(.*)'\r?$", RegexOptions.Multiline);
            if (!package.Success || !label.Success) throw new InvalidOperationException("Missing package identity or application label in the APK.");
            receipt.applicationId = package.Groups[1].Value;
            receipt.versionCode = int.Parse(package.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture);
            receipt.version = package.Groups[3].Value;
            receipt.product = label.Groups[1].Value;
        }

        private static PackedPath ClassifyPackedPath(string path, bool texture2D, string[] atlasPaths)
        {
            path = path ?? string.Empty;
            if (path.StartsWith(MonsterRoot, StringComparison.Ordinal) || path.StartsWith(MonsterAtlasRoot, StringComparison.Ordinal))
                return new PackedPath { monsterPath = path };
            if (texture2D)
                foreach (string atlas in atlasPaths.Where(value => value.StartsWith(MonsterAtlasRoot, StringComparison.Ordinal)))
                {
                    string name = Path.GetFileNameWithoutExtension(atlas);
                    string pattern = @"\ABuilt-in Texture2D: sactx-[0-9]+-[1-9][0-9]*x[1-9][0-9]*-[A-Za-z0-9 _]+-" +
                        Regex.Escape(name) + @"-[0-9a-fA-F]{8,32}\z";
                    if (!Regex.IsMatch(path, pattern, RegexOptions.CultureInvariant)) continue;
                    if (atlasPaths.Count(value => string.Equals(Path.GetFileNameWithoutExtension(value), name, StringComparison.Ordinal)) != 1)
                        throw new InvalidOperationException("Monster atlas names must be globally unique: " + name);
                    return new PackedPath { monsterPath = atlas, generatedAtlas = true };
                }
            return new PackedPath
            {
                unclassifiedTexture = texture2D && !path.StartsWith("Assets/", StringComparison.Ordinal) &&
                    !path.StartsWith("Packages/", StringComparison.Ordinal)
            };
        }

        private static UnclassifiedTexture PhysicalTexture(string file, PackedAssetInfo asset, string path, string atlas) =>
            new UnclassifiedTexture
            {
                packedFile = file, sourceAssetPath = asset.sourceAssetPath, sourceAssetGuid = asset.sourceAssetGUID.ToString(),
                type = asset.type != null ? asset.type.FullName : string.Empty, path = path, resolvedAtlas = atlas,
                id = asset.id, offset = asset.offset, bytes = asset.packedSize
            };

        private static string ExistingPath(string variable, string extension)
        {
            string value = Environment.GetEnvironmentVariable(variable);
            if (string.IsNullOrWhiteSpace(value)) throw new InvalidOperationException("Missing build environment variable: " + variable);
            string path = Path.GetFullPath(value);
            string assets = Path.GetFullPath(Application.dataPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (!path.EndsWith(extension, StringComparison.OrdinalIgnoreCase) || !File.Exists(path) || path.StartsWith(assets, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Use an existing " + extension + " outside Assets: " + variable);
            return path;
        }

        internal static string NewPath(string variable, string extension)
        {
            string value = Environment.GetEnvironmentVariable(variable);
            if (string.IsNullOrWhiteSpace(value)) throw new InvalidOperationException("Missing build environment variable: " + variable);
            string path = Path.GetFullPath(value);
            string assets = Path.GetFullPath(Application.dataPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (!path.EndsWith(extension, StringComparison.OrdinalIgnoreCase) || File.Exists(path) || Directory.Exists(path) ||
                path.StartsWith(assets, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Use a new " + extension + " output path outside Assets: " + variable);
            return path;
        }

        [Serializable]
        private sealed class PackedMonsterAsset
        {
            public string path;
            public ulong bytes;
        }

        [Serializable]
        private sealed class UnclassifiedTexture
        {
            public string packedFile, sourceAssetPath, sourceAssetGuid, type, path, resolvedAtlas;
            public long id;
            public ulong offset, bytes;
        }

        private sealed class PackedPath
        {
            public string monsterPath;
            public bool generatedAtlas, unclassifiedTexture;
        }

        [Serializable]
        private sealed class Receipt
        {
            public string completedUtc, unity, result, apk, applicationId, company, product, version;
            public int versionCode, errors, warnings;
            public string[] scenes, messages;
            public ulong bytes;
            public long apkFileBytes;
            public bool capturedFromLastBuild;
            public ulong packedMonsterBytes;
            public PackedMonsterAsset[] packedMonsterAssets;
            public ulong generatedMonsterTextureBytes;
            public UnclassifiedTexture[] generatedMonsterTextureAssets;
            public ulong unclassifiedTexture2DBytes;
            public UnclassifiedTexture[] unclassifiedTexture2DAssets;
            public double seconds;
        }
    }
}

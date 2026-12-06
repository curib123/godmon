#if AEVARETH_ANDROID_CHEAT_TEST && UNITY_ANDROID
using System;
using System.IO;
using UnityEngine;

namespace Aevareth.Core
{
    /// <summary>
    /// Seeds a separate debug/test Android package on first launch. Production
    /// APKs do not compile this code or receive any of its test save assets.
    /// </summary>
    internal static class AndroidCheatTestBootstrap
    {
        private const string TestPackage = "com.aevareth.monster.fullcheat.test";
        private const string ResourceRoot = "AevarethTestData/";
        internal static bool IsTestPackage => string.Equals(Application.identifier, TestPackage, StringComparison.Ordinal);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void InitializeTestSave()
        {
            if (!IsTestPackage)
            {
                Debug.LogError("Aevareth cheat build has the wrong application ID; refusing to seed data.");
                return;
            }

            string directory = JourneySavePaths.DirectoryPath;
            Directory.CreateDirectory(directory);
            ImportOnce(ResourceRoot + "journey-profile", JourneySavePaths.ProfilePath);
            ImportOnce(ResourceRoot + "world-progress", JourneySavePaths.WorldPath);
            Debug.LogWarning("AEVARETH ANDROID TEST ONLY: immortal opponents and party, all monster families captured, all test skills unlocked.");
        }

        private static void ImportOnce(string resourceName, string destination)
        {
            if (File.Exists(destination)) return; // Keep test progress on later launches.
            TextAsset data = Resources.Load<TextAsset>(resourceName);
            if (data == null || string.IsNullOrWhiteSpace(data.text))
                throw new InvalidOperationException("Missing embedded test fixture: " + resourceName);
            File.WriteAllText(destination, data.text);
            Resources.UnloadAsset(data);
        }
    }
}
#endif

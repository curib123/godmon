using System;
using System.Collections.Generic;
using System.Linq;
using Aevareth.Adventure;
using Aevareth.UI;
using UnityEditor;
using UnityEngine;

namespace Aevareth.Editor
{
    /// <summary>
    /// The importer, registration and progression steps every authored skill shares: sprite sheet and rune import settings,
    /// mono PCM cues, the presentation catalog, rune library and UI theme, and the monsters' skill progressions.
    /// </summary>
    internal static class SkillAssetImport
    {
        private const string Root = "Assets/_Aevareth_Monster_Realm/";
        private const string ThemePath = Root + "Resources/Aevareth/UI/AevarethUiTheme.asset";

        internal static void ConfigureImporters(string skillName, string sheet, string icon, string smallIcon, string audioPrefix, string[] phases, bool reuseArt = false)
        {
            if (!reuseArt)
            {
                Sheet(skillName, sheet);
                SingleSprite(skillName, icon, 512);
                SingleSprite(skillName, smallIcon, 256);
            }
            foreach (string phase in phases)
            {
                string path = audioPrefix + phase + ".wav";
                var importer = AssetImporter.GetAtPath(path) as AudioImporter ??
                    throw new InvalidOperationException("Missing " + skillName + " cue: " + path);
                var settings = importer.defaultSampleSettings;
                settings.loadType = AudioClipLoadType.DecompressOnLoad;
                settings.compressionFormat = AudioCompressionFormat.PCM;
                settings.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate;
                settings.preloadAudioData = false;
                importer.defaultSampleSettings = settings;
                importer.forceToMono = false; // Masters are already mono; match SkillCueImportAuthoring without normalization.
                importer.loadInBackground = false;
                importer.ClearSampleSettingOverride("Android");
                importer.SaveAndReimport();
            }
        }

        private static void Sheet(string skillName, string path)
        {
            var importer = AssetImporter.GetAtPath(path) as TextureImporter ??
                throw new InvalidOperationException("Missing " + skillName + " atlas: " + path);
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Multiple;
            Common(importer, 2048);
            importer.SaveAndReimport();
        }

        private static void SingleSprite(string skillName, string path, int size)
        {
            var importer = AssetImporter.GetAtPath(path) as TextureImporter ??
                throw new InvalidOperationException("Missing " + skillName + " icon: " + path);
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.spritePixelsPerUnit = 100;
            Common(importer, size);
            importer.SaveAndReimport();
        }

        private static void Common(TextureImporter importer, int size)
        {
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            importer.filterMode = FilterMode.Bilinear;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.maxTextureSize = size;
            importer.SetPlatformTextureSettings(new TextureImporterPlatformSettings
            {
                name = "Android", overridden = true, maxTextureSize = size,
                format = TextureImporterFormat.ASTC_6x6, compressionQuality = 65
            });
        }

        /// <summary>Lets the caster keep following its own curves after the contact marker (see SkillAuthoredSequence.CasterAnimatesAfterContact).</summary>
        internal static void EnableCasterAfterContact(string prefabPath)
        {
            var root = PrefabUtility.LoadPrefabContents(prefabPath);
            try
            {
                var score = root.GetComponent<SkillAuthoredSequence>() ?? throw new InvalidOperationException(prefabPath + " has no authored sequence.");
                if (score.CasterAnimatesAfterContact) return;
                score.CasterAnimatesAfterContact = true;
                if (PrefabUtility.SaveAsPrefabAsset(root, prefabPath) == null) throw new InvalidOperationException("Could not save " + prefabPath + ".");
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        internal static void Register(string id, BattleSkillPresentation presentation, string iconPath) =>
            Register(new Dictionary<string, (BattleSkillPresentation presentation, string icon)> { [id] = (presentation, iconPath) });

        /// <summary>Registers several new presentations in one catalog pass (every catalogued skill must resolve).</summary>
        internal static void Register(IReadOnlyDictionary<string, (BattleSkillPresentation presentation, string icon)> added)
        {
            var catalog = AssetDatabase.LoadAssetAtPath<BattleSkillPresentationCatalog>(ElementalSkillAssetBuilder.CatalogPath) ??
                throw new InvalidOperationException("Missing the skill presentation catalog.");
            var prefabs = BattleSkills.All.Where(s => s.Readiness != SkillReadiness.ReadyForVisualProduction)
                .Select(s => added.TryGetValue(s.Id, out var entry) ? entry.presentation : catalog.Find(s.Id)).ToArray();
            if (prefabs.Any(p => p == null)) throw new InvalidOperationException("A catalogued skill is missing its presentation.");
            catalog.Configure(prefabs);
            EditorUtility.SetDirty(catalog);
            var runes = AssetDatabase.LoadAssetAtPath<SkillRuneLibrary>(Root + "Resources/Aevareth/SkillRunes.asset");
            if (runes != null) { runes.Configure(prefabs, preserveOtherRunes: true); EditorUtility.SetDirty(runes); }
            var theme = AssetDatabase.LoadAssetAtPath<AevarethUiTheme>(ThemePath);
            foreach (var pair in added)
            {
                string id = pair.Key;
                var icon = AssetDatabase.LoadAssetAtPath<Sprite>(pair.Value.icon);
                if (theme == null || theme.FindSprite("rune_" + id) != null) continue;
                var serialized = new SerializedObject(theme);
                var sprites = serialized.FindProperty("_sprites");
                sprites.arraySize++;
                var entry = sprites.GetArrayElementAtIndex(sprites.arraySize - 1);
                entry.FindPropertyRelative("Id").stringValue = "rune_" + id;
                entry.FindPropertyRelative("Sprite").objectReferenceValue = icon;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        /// <summary>
        /// Counts existing reviewed assignments. Producing visuals never adds a move to every monster automatically.
        /// </summary>
        internal static int AssignToMonsters(string id)
        {
            int assigned = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:MonsterDefinition", new[] { Root + "Data/Adventure/Monsters" }))
            {
                var monster = AssetDatabase.LoadAssetAtPath<MonsterDefinition>(AssetDatabase.GUIDToAssetPath(guid));
                if (monster == null || !monster.SkillProgression.Contains(id)) continue;
                if (!BattleSkills.IsAvailable(id))
                    throw new InvalidOperationException(monster.Id + " has an unavailable assignment: " + id);
                assigned++;
            }
            return assigned;
        }
    }
}

using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Collections.Generic;
using Aevareth.UI;
using UnityEditor;
using UnityEngine;

namespace Aevareth.Editor
{
    /// <summary>
    /// Replaces the retained Thornbind atlas from the
    /// minimal redesign Round 1 ZIP. Keeps all existing sprite subasset GUIDs
    /// and authored skill prefabs; never changes combat or normal save data.
    /// </summary>
    public static class CleanOriginalSkillAtlasImport
    {
        private const int HdAtlasSize=2048;

        public static readonly string[] SkillIds =
        {
            ThornbindAuthoring.Id
        };
        private static readonly string[] Sheets =
        {
            ThornbindAuthoring.Sheet
        };
        private static readonly string[] FramePrefixes =
        {
            "thorn"
        };

        [MenuItem("Tools/Aevareth/Skills/Import Original Thornbind Animation ZIP")]
        public static void ImportZip()
        {
            PlatformerWorldSceneAuthoring.RequireIdleCleanScenes();
            CommerceShellBuilder.Guard(allowScopedSession:true);

            var indices = Enumerable.Range(0, SkillIds.Length).ToArray();
            var names = string.Join(" and ", indices.Select(index => SkillIds[index]));
            var file=EditorUtility.OpenFilePanel(
                "Choose Clean Minimal Round 1 skill atlas ZIP",string.Empty,"zip");
            if(string.IsNullOrEmpty(file))return;

            // Validate every byte and canonical prefab before writing anything.
            var images=new Dictionary<string,byte[]>(StringComparer.Ordinal);
            using(var stream=File.OpenRead(file))
            using(var zip=new ZipArchive(stream,ZipArchiveMode.Read))
            {
                foreach(int index in indices)
                {
                    string skillId = SkillIds[index];
                    var entries=zip.Entries.Where(entry=>
                        string.Equals(entry.Name,skillId+".png",
                            StringComparison.Ordinal)).ToArray();
                    if(entries.Length!=1 || entries[0].Length<500 ||
                        entries[0].Length>25*1024*1024)
                        throw new InvalidOperationException(
                            "Missing or oversized 16-frame atlas for "+skillId);
                    byte[] bytes;
                    using(var input=entries[0].Open())
                    using(var memory=new MemoryStream())
                    { input.CopyTo(memory);bytes=memory.ToArray(); }
                    var preview=new Texture2D(2,2,TextureFormat.RGBA32,false);
                    try
                    {
                        if(!ImageConversion.LoadImage(preview,bytes,false) ||
                            preview.width!=HdAtlasSize || preview.height!=HdAtlasSize ||
                            preview.GetPixel(0,0).a>.12f)
                            throw new InvalidOperationException(
                                "Expected a transparent 2048px four-by-four atlas: "+skillId);
                    }
                    finally { UnityEngine.Object.DestroyImmediate(preview); }
                    images.Add(skillId,bytes);
                }
            }
            foreach(int index in indices)
            {
                var prefab=AssetDatabase.LoadAssetAtPath<BattleSkillPresentation>(
                    "Assets/_Aevareth_Monster_Realm/Prefabs/Skills/"+
                    SkillIds[index]+".prefab");
                if(prefab==null || prefab.SkillId!=SkillIds[index] ||
                    AssetImporter.GetAtPath(Sheets[index])==null)
                    throw new InvalidOperationException(
                        "Missing existing skill prefab or atlas: "+SkillIds[index]);
            }
            if(!EditorUtility.DisplayDialog("Import clean skill animations?",
                "Replace the archived atlas artwork for " + names + " from the ZIP. " +
                "Existing PNG meta GUIDs, prefab mechanics and normal saves are preserved.",
                "Import skills","Cancel"))return;
            foreach(int index in indices)
            {
                string sheet=Sheets[index];
                File.WriteAllBytes(sheet,images[SkillIds[index]]);
                AssetDatabase.ImportAsset(sheet,ImportAssetOptions.ForceSynchronousImport);
                var frames=CinematicAssetAuthoring.ImportFrames(
                    sheet,FramePrefixes[index]);
                if(frames.Length!=16 || frames.Any(sprite=>sprite==null ||
                    Mathf.Abs(sprite.rect.width-512)>1 ||
                    Mathf.Abs(sprite.rect.height-512)>1))
                    throw new InvalidOperationException(
                        "Failed to reslice HD animation for "+SkillIds[index]);
                var importer=AssetImporter.GetAtPath(sheet) as TextureImporter;
                if(importer==null)throw new InvalidOperationException(
                    "Missing texture importer for "+SkillIds[index]);
                importer.textureType=TextureImporterType.Sprite;
                importer.spriteImportMode=SpriteImportMode.Multiple;
                importer.alphaIsTransparency=true;
                importer.mipmapEnabled=false;
                importer.filterMode=FilterMode.Bilinear;
                importer.wrapMode=TextureWrapMode.Clamp;
                importer.maxTextureSize=2048;
                importer.SetPlatformTextureSettings(new TextureImporterPlatformSettings
                {
                    name="Android",overridden=true,maxTextureSize=2048,
                    format=TextureImporterFormat.ASTC_6x6,compressionQuality=65
                });
                importer.SaveAndReimport();
            }
            AssetDatabase.SaveAssets();
            Debug.Log("AEVARETH_CLEAN_BATCH01_IMPORT: archived sprite atlases refreshed for " + names);
            EditorUtility.DisplayDialog("Original Atlases Imported",
                names + " now use the supplied 16-frame atlas artwork.",
                "OK");
        }
    }
}

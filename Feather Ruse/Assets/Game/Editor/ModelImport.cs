using UnityEditor;
using UnityEngine;

/// <summary>Import rules for everything that comes out of the Blender scripts, so re-exporting just works.</summary>
public class ModelImport : AssetPostprocessor
{
    const string Market = "Assets/Art/Models/", Shooter = "Assets/Art/Shooter/";

    /// <summary>Raise this after changing a rule, and Unity imports everything again.</summary>
    public override uint GetVersion() => 5;

    void OnPreprocessModel()
    {
        bool shooter = assetPath.StartsWith(Shooter);
        if (!shooter && !assetPath.StartsWith(Market)) return;
        var m = (ModelImporter)assetImporter;
        m.importAnimation = false;
        bool rigged = assetPath.EndsWith("Pigeon.fbx"); // bones are moved in code, but they still have to be imported
        m.animationType = rigged ? ModelImporterAnimationType.Generic : ModelImporterAnimationType.None;
        m.avatarSetup = ModelImporterAvatarSetup.NoAvatar;
        m.importCameras = m.importLights = false;
        m.isReadable = false;
        // The shooter builder matches materials to the Blender ones by name.
        m.materialImportMode = shooter ? ModelImporterMaterialImportMode.ImportStandard : ModelImporterMaterialImportMode.None;
        m.meshCompression = shooter ? ModelImporterMeshCompression.Off : ModelImporterMeshCompression.Low;
        m.importBlendShapes = shooter;
        m.importBlendShapeNormals = ModelImporterNormals.None;
        m.generateSecondaryUV = assetPath.EndsWith("Rooftop.fbx"); // lightmaps
        m.secondaryUVMarginMethod = ModelImporterSecondaryUVMarginMethod.Calculate;
        m.secondaryUVMinLightmapResolution = 9f;
        m.secondaryUVMinObjectScale = 1f;
    }

    void OnPreprocessTexture()
    {
        var t = (TextureImporter)assetImporter;
        if (assetPath.StartsWith(Market))
        {
            t.filterMode = FilterMode.Point;
            t.mipmapEnabled = false;
            t.textureCompression = TextureImporterCompression.Uncompressed;
            t.wrapMode = TextureWrapMode.Clamp;
        }
        else if (assetPath.StartsWith(Shooter))
        {
            string file = System.IO.Path.GetFileName(assetPath);
            bool sky = file == "Sky.png", icon = file.StartsWith("Icon"), cutout = icon || file is "Feather.png" or "Smoke.png" or "Flash.png";
            if (icon)
            {
                t.textureType = TextureImporterType.Sprite;
                t.spriteImportMode = SpriteImportMode.Single;
            }
            t.alphaIsTransparency = cutout;
            t.mipmapEnabled = !sky;
            t.wrapMode = cutout ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
            t.anisoLevel = 2;
            t.maxTextureSize = sky ? 2048 : 1024;
            t.SetPlatformTextureSettings(new TextureImporterPlatformSettings
            {
                name = "Android", overridden = true, maxTextureSize = t.maxTextureSize,
                format = sky ? TextureImporterFormat.ASTC_5x5 : TextureImporterFormat.ASTC_6x6,
            });
        }
    }
}

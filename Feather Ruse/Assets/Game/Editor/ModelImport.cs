using UnityEditor;
using UnityEngine;

/// <summary>Import rules for everything that build_models.py exports, so re-exporting from Blender just works.</summary>
public class ModelImport : AssetPostprocessor
{
    const string Folder = "Assets/Art/Models/";

    void OnPreprocessModel()
    {
        if (!assetPath.StartsWith(Folder)) return;
        var m = (ModelImporter)assetImporter;
        m.importAnimation = false;
        m.animationType = ModelImporterAnimationType.None;
        m.importCameras = m.importLights = false;
        m.materialImportMode = ModelImporterMaterialImportMode.None;
        m.isReadable = false;
        m.meshCompression = ModelImporterMeshCompression.Low;
        m.generateSecondaryUV = false;
    }

    void OnPreprocessTexture()
    {
        if (!assetPath.StartsWith(Folder)) return;
        var t = (TextureImporter)assetImporter;
        t.filterMode = FilterMode.Point;
        t.mipmapEnabled = false;
        t.textureCompression = TextureImporterCompression.Uncompressed;
        t.wrapMode = TextureWrapMode.Clamp;
    }
}

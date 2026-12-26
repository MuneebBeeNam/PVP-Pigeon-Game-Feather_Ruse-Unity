using UnityEditor;
using UnityEngine;

/// <summary>Import rules for the recordings in Assets/Audio.</summary>
public class AudioImport : AssetPostprocessor
{
    public override uint GetVersion() => 1;

    void OnPreprocessAudio()
    {
        if (!assetPath.StartsWith("Assets/Audio/")) return;
        var a = (AudioImporter)assetImporter;
        string file = System.IO.Path.GetFileName(assetPath);
        bool music = file.StartsWith("Music"), stereo = music || file.StartsWith("CityWind");
        a.forceToMono = !stereo;
        a.loadInBackground = stereo;
        AudioImporterSampleSettings s = a.defaultSampleSettings;
        // Music plays from storage. Short sounds stay ready in memory, so a shot is never late.
        s.loadType = music ? AudioClipLoadType.Streaming : stereo ? AudioClipLoadType.CompressedInMemory : AudioClipLoadType.DecompressOnLoad;
        s.compressionFormat = stereo ? AudioCompressionFormat.Vorbis : AudioCompressionFormat.ADPCM;
        s.quality = 0.5f;
        a.defaultSampleSettings = s;
    }
}

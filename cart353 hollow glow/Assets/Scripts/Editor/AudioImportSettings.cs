using UnityEditor;
using UnityEngine;

namespace HollowGlow
{
    // the bat swarm recording is 10 min long, way too big to load all at once, so stream it from disk
    // (the other recordings stay fully loaded, the game reads their samples to cut/clean them)
    public class AudioImportSettings : AssetPostprocessor
    {
        private const string BatSwarm = "Assets/Resources/Audio/BatSwarm.mp3";

        private void OnPreprocessAudio()
        {
            if (assetPath == BatSwarm) Stream((AudioImporter)assetImporter);
        }

        // in case it got imported before this script existed
        [InitializeOnLoadMethod]
        private static void FixExisting()
        {
            var importer = AssetImporter.GetAtPath(BatSwarm) as AudioImporter;
            if (importer == null || importer.defaultSampleSettings.loadType == AudioClipLoadType.Streaming) return;
            Stream(importer);
            importer.SaveAndReimport();
        }

        private static void Stream(AudioImporter importer)
        {
            AudioImporterSampleSettings settings = importer.defaultSampleSettings;
            settings.loadType = AudioClipLoadType.Streaming;
            importer.defaultSampleSettings = settings;
        }
    }
}

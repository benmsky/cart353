using UnityEditor;
using UnityEngine;

namespace HollowGlow
{
    // long recordings (bat swarm 10 min, the two music tracks 15 min each) are way too big to load all at once, so stream them
    // (the other recordings stay fully loaded, the game reads their samples to cut/clean them)
    public class AudioImportSettings : AssetPostprocessor
    {
        private static readonly string[] Streamed =
        {
            "Assets/Resources/Audio/BatSwarm.mp3",
            "Assets/Resources/Audio/SpecialMusic.mp3",
            "Assets/Resources/Audio/SpawnMusic.mp3",
        };

        private void OnPreprocessAudio()
        {
            if (System.Array.IndexOf(Streamed, assetPath) >= 0) Stream((AudioImporter)assetImporter);
        }

        // in case they got imported before this script existed
        [InitializeOnLoadMethod]
        private static void FixExisting()
        {
            foreach (string path in Streamed)
            {
                var importer = AssetImporter.GetAtPath(path) as AudioImporter;
                if (importer == null || importer.defaultSampleSettings.loadType == AudioClipLoadType.Streaming) continue;
                Stream(importer);
                importer.SaveAndReimport();
            }
        }

        private static void Stream(AudioImporter importer)
        {
            AudioImporterSampleSettings settings = importer.defaultSampleSettings;
            settings.loadType = AudioClipLoadType.Streaming;
            importer.defaultSampleSettings = settings;
        }
    }
}

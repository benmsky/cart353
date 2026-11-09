using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace HollowGlow.Editor
{
    // Builds the cave scene from scratch. Runs once on its own the first time the project
    // compiles, and again any time from the menu: Hollow Glow > Rebuild Cave Scene.
    [InitializeOnLoad]
    public static class HollowGlowSetup
    {
        private const string ScenePath = "Assets/Scenes/Cave.unity";
        private const string RockPath = "Assets/Materials/Cave Rock.mat";
        private const string SkyPath = "Assets/Materials/Sky.mat";
        private const string GlowWormPath = "Assets/Materials/Glow Worm.mat";
        private const string PostPath = "Assets/Settings/Cave Glow.asset";

        static HollowGlowSetup()
        {
            EditorApplication.delayCall += () =>
            {
                if (!File.Exists(ScenePath)) BuildScene();
            };
        }

        [MenuItem("Hollow Glow/Rebuild Cave Scene")]
        public static void Rebuild()
        {
            if (File.Exists(ScenePath) && !EditorUtility.DisplayDialog("Rebuild Cave Scene",
                "This replaces Assets/Scenes/Cave.unity with a fresh copy. Anything added to that scene by hand is lost.",
                "Rebuild", "Cancel"))
                return;
            BuildScene();
        }

        [MenuItem("Hollow Glow/Open Cave Scene")]
        public static void Open()
        {
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                EditorSceneManager.OpenScene(ScenePath);
        }

        private static void BuildScene()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Near-black ambient and fog, with the player's lantern as the only light. The sky is only
            // seen through openings in the roof; flat ambient keeps it from brightening the rock.
            RenderSettings.skybox = SkyMaterial();
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.05f, 0.07f, 0.07f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = 0.035f;
            RenderSettings.fogColor = new Color(0.02f, 0.035f, 0.035f);

            var player = CreatePlayer();

            // Bloom spreads light off anything brighter than white, so glowing materials actually glow.
            var volume = new GameObject("Glow").AddComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = GlowProfile();

            var cave = new GameObject("Cave");
            var generator = cave.AddComponent<CaveGenerator>();
            var settings = new SerializedObject(generator);
            settings.FindProperty("_player").objectReferenceValue = player;
            settings.FindProperty("_rockMaterial").objectReferenceValue = RockMaterial();
            settings.FindProperty("_glowWormMaterial").objectReferenceValue = GlowWormMaterial();
            settings.ApplyModifiedPropertiesWithoutUndo();
            generator.Generate();

            Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
            EditorSceneManager.SaveScene(scene, ScenePath);

            // Make the cave the scene that plays first in a build.
            var scenes = EditorBuildSettings.scenes.Where(s => s.path != ScenePath).ToList();
            scenes.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();

            Debug.Log("Hollow Glow: cave scene built at " + ScenePath + ". Press Play to walk it.");
        }

        private static PlayerController CreatePlayer()
        {
            var player = new GameObject("Player");
            player.layer = 2; // Ignore Raycast, so the floor probes never hit the player.
            var capsule = player.AddComponent<CharacterController>();
            capsule.height = 1.8f;
            capsule.radius = 0.3f;
            capsule.center = new Vector3(0, 0.9f, 0);
            capsule.slopeLimit = 50;
            capsule.stepOffset = 0.4f;
            var controller = player.AddComponent<PlayerController>();

            var pivot = new GameObject("Camera Pivot").transform;
            pivot.SetParent(player.transform, false);
            pivot.localPosition = new Vector3(0, 1.6f, 0);

            var cameraObject = new GameObject("Player Camera");
            cameraObject.transform.SetParent(pivot, false);
            cameraObject.tag = "MainCamera";
            var camera = cameraObject.AddComponent<Camera>();
            camera.nearClipPlane = 0.05f;
            camera.farClipPlane = 300;
            camera.fieldOfView = 70;
            camera.clearFlags = CameraClearFlags.Skybox;
            camera.GetUniversalAdditionalCameraData().renderPostProcessing = true;
            cameraObject.AddComponent<AudioListener>();

            // Temporary warm lantern so the rock is readable until the glowing things arrive.
            var lantern = new GameObject("Lantern").AddComponent<Light>();
            lantern.transform.SetParent(cameraObject.transform, false);
            lantern.transform.localPosition = new Vector3(0.25f, -0.2f, 0.2f);
            lantern.type = LightType.Point;
            lantern.color = new Color(1f, 0.82f, 0.6f);
            lantern.intensity = 2.5f;
            lantern.range = 14f;

            var settings = new SerializedObject(controller);
            settings.FindProperty("_cameraPivot").objectReferenceValue = pivot;
            settings.ApplyModifiedPropertiesWithoutUndo();
            return controller;
        }

        private static Material SkyMaterial()
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(SkyPath);
            if (material != null) return material;
            Directory.CreateDirectory(Path.GetDirectoryName(SkyPath));
            material = new Material(Shader.Find("Skybox/Procedural"));
            material.SetFloat("_SunSize", 0.05f);
            material.SetFloat("_AtmosphereThickness", 1.1f);
            material.SetColor("_SkyTint", new Color(0.5f, 0.6f, 0.7f));
            material.SetFloat("_Exposure", 1.3f);
            AssetDatabase.CreateAsset(material, SkyPath);
            return material;
        }

        private static VolumeProfile GlowProfile()
        {
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(PostPath);
            if (profile != null) return profile;
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, PostPath);
            var bloom = profile.Add<Bloom>(true);
            bloom.threshold.Override(1f);
            bloom.intensity.Override(1.5f);
            bloom.scatter.Override(0.7f);
            AssetDatabase.AddObjectToAsset(bloom, profile);
            AssetDatabase.SaveAssets();
            return profile;
        }

        // Emission pushed well past white, so bloom picks it up.
        private static Material GlowWormMaterial()
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(GlowWormPath);
            if (material != null) return material;
            Directory.CreateDirectory(Path.GetDirectoryName(GlowWormPath));
            material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            material.SetColor("_BaseColor", new Color(0.05f, 0.2f, 0.18f));
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", new Color(0.3f, 1f, 0.85f) * 4f);
            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            AssetDatabase.CreateAsset(material, GlowWormPath);
            return material;
        }

        private static Material RockMaterial()
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(RockPath);
            if (material != null) return material;
            Directory.CreateDirectory(Path.GetDirectoryName(RockPath));
            material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            material.SetColor("_BaseColor", new Color(0.32f, 0.3f, 0.28f));
            material.SetFloat("_Smoothness", 0.15f);
            AssetDatabase.CreateAsset(material, RockPath);
            return material;
        }
    }
}

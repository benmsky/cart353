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
        private const string WaterPath = "Assets/Materials/Water.mat";
        private const string RipplePath = "Assets/Materials/Water Ripples.png";
        private const string DripRingPath = "Assets/Materials/Drip Ring.mat";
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
            settings.FindProperty("_waterMaterial").objectReferenceValue = WaterMaterial();
            settings.FindProperty("_dripRingMaterial").objectReferenceValue = DripRingMaterial();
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

        // Dark, see-through water. It doesn't mirror the sky (that turned every pool blue); it reads by
        // the glints its ripples catch from nearby lights, and by the rock showing through at the edges.
        // Set up again on every rebuild, so changes here reach the existing material.
        private static Material WaterMaterial()
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(WaterPath);
            if (material == null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(WaterPath));
                material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(material, WaterPath);
            }
            material.SetColor("_BaseColor", new Color(0.03f, 0.065f, 0.075f, 0.72f));
            material.SetFloat("_Smoothness", 0.97f);
            material.SetFloat("_Metallic", 0f);
            MakeTransparent(material);

            material.SetFloat("_EnvironmentReflections", 0f);
            material.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");

            // Two ripple layers: the main normal map and the detail normal map, which PoolLife slides
            // past each other at runtime.
            Texture2D ripples = RippleTexture();
            material.SetTexture("_BumpMap", ripples);
            material.SetFloat("_BumpScale", 0.55f);
            material.EnableKeyword("_NORMALMAP");
            material.SetTexture("_DetailNormalMap", ripples);
            material.SetFloat("_DetailNormalMapScale", 0.45f);
            material.EnableKeyword("_DETAIL_MULX2");
            EditorUtility.SetDirty(material);
            return material;
        }

        // A faint pale ring for drips to spread across the water.
        private static Material DripRingMaterial()
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(DripRingPath);
            if (material == null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(DripRingPath));
                material = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
                AssetDatabase.CreateAsset(material, DripRingPath);
            }
            material.SetColor("_BaseColor", new Color(0.75f, 0.9f, 0.95f, 0.45f));
            MakeTransparent(material);
            EditorUtility.SetDirty(material);
            return material;
        }

        // URP's own material editor normally does this when Surface Type is switched to Transparent.
        private static void MakeTransparent(Material material)
        {
            material.SetFloat("_Surface", 1f);
            material.SetFloat("_Blend", 0f);
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            material.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite", 0f);
            material.SetOverrideTag("RenderType", "Transparent");
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.renderQueue = (int)RenderQueue.Transparent;
        }

        // A tiling normal map of soft, overlapping ripples, drawn from a handful of sine waves whose
        // directions all repeat across the square, so the edges match up.
        private static Texture2D RippleTexture()
        {
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(RipplePath);
            if (texture != null) return texture;

            const int size = 256;
            var waves = new[] { (3, 1, 0.0f), (-2, 4, 1.3f), (5, -3, 2.1f), (1, -6, 0.7f), (7, 5, 4.0f), (-6, 2, 2.9f) };
            var heights = new float[size, size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float h = 0;
                foreach (var (kx, ky, phase) in waves)
                    h += Mathf.Sin(2f * Mathf.PI * (kx * x + ky * y) / size + phase) / Mathf.Sqrt(kx * kx + ky * ky);
                heights[x, y] = h;
            }

            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = heights[(x + 1) % size, y] - heights[(x + size - 1) % size, y];
                float dy = heights[x, (y + 1) % size] - heights[x, (y + size - 1) % size];
                Vector3 normal = new Vector3(-dx * 8f, -dy * 8f, 1f).normalized;
                pixels[y * size + x] = new Color(normal.x * 0.5f + 0.5f, normal.y * 0.5f + 0.5f, normal.z * 0.5f + 0.5f, 1f);
            }

            var image = new Texture2D(size, size, TextureFormat.RGBA32, false);
            image.SetPixels(pixels);
            File.WriteAllBytes(RipplePath, image.EncodeToPNG());
            Object.DestroyImmediate(image);
            AssetDatabase.ImportAsset(RipplePath);
            var importer = (TextureImporter)AssetImporter.GetAtPath(RipplePath);
            importer.textureType = TextureImporterType.NormalMap;
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(RipplePath);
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

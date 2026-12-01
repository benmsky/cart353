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
        private const string GlowMotePath = "Assets/Materials/Glow Mote.mat";
        private const string CrystalPath = "Assets/Materials/Crystal.mat";
        private const string RootPath = "Assets/Materials/Root.mat";
        private const string PetalPath = "Assets/Materials/Petals.mat";
        private const string PetalPalettePath = "Assets/Materials/Petal Palette.png";
        private const string LanternMetalPath = "Assets/Materials/Lantern Metal.mat";
        private const string LanternFlamePath = "Assets/Materials/Lantern Flame.mat";
        private const string SoftDotPath = "Assets/Materials/Soft Dot.png";
        private const string WaterPath = "Assets/Materials/Water.mat";
        private const string DropletPath = "Assets/Materials/Droplet.mat";
        private const string RipplePath = "Assets/Materials/Water Ripples.png";
        private const string GrassPath = "Assets/Materials/Grass.mat";
        private const string RockModelsPath = "Assets/Models/Cave Rocks";
        private const string RockWallPath = "Assets/Textures/Rock Wall 02/rock_wall_02_";
        private const string MarblePath = "Assets/Textures/Marble Rock 03/marble_rock_03_";
        private const string SandRocksPath = "Assets/Textures/Coast Sand Rocks 02/coast_sand_rocks_02_";
        private const string GroundMossPath = "Assets/Textures/Moss 001/Moss001_";
        private const string WallMossPath = "Assets/Textures/Moss 002/Moss002_";
        private const string GrassColourPath = "Assets/Materials/Grass Colour.png";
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

            // Almost no ambient light, so a room is only as bright as what glows in it: sunlight in the main
            // cave, and crystals, glow-worms and motes deeper in. Plain rooms are dark. The sky is only seen
            // through openings in the roof; flat ambient keeps it from brightening the rock.
            RenderSettings.skybox = SkyMaterial();
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.006f, 0.008f, 0.009f);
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
            settings.FindProperty("_glowMoteMaterial").objectReferenceValue = GlowMoteMaterial();
            settings.FindProperty("_crystalMaterial").objectReferenceValue = CrystalMaterial();
            settings.FindProperty("_rootMaterial").objectReferenceValue = RootMaterial();
            settings.FindProperty("_waterMaterial").objectReferenceValue = WaterMaterial();
            settings.FindProperty("_dropletMaterial").objectReferenceValue = DropletMaterial();
            settings.FindProperty("_grassMaterial").objectReferenceValue = GrassMaterial();
            settings.FindProperty("_petalMaterial").objectReferenceValue = PetalMaterial();
            settings.FindProperty("_lanternMetal").objectReferenceValue = LanternMetalMaterial();
            settings.FindProperty("_lanternFlame").objectReferenceValue = LanternFlameMaterial();
            settings.ApplyModifiedPropertiesWithoutUndo();
            generator.UseRockKit(BuildRockKit());
            EditorUtility.SetDirty(generator);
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

            var settings = new SerializedObject(controller);
            settings.FindProperty("_cameraPivot").objectReferenceValue = pivot;
            settings.ApplyModifiedPropertiesWithoutUndo();
            return controller;
        }

        // Blue sky, sun and clouds from the Hollow Glow sky shader. An older sky made with another shader
        // is replaced rather than switched over, since its leftover values (like a much bigger sun) would carry across.
        private static Material SkyMaterial()
        {
            var shader = Shader.Find("Hollow Glow/Sky");
            var material = AssetDatabase.LoadAssetAtPath<Material>(SkyPath);
            if (material != null && material.shader == shader)
            {
                // Back to the shader's defaults, so tuning the shader reaches the sky on the next rebuild.
                var defaults = new Material(shader);
                material.CopyPropertiesFromMaterial(defaults);
                Object.DestroyImmediate(defaults);
                EditorUtility.SetDirty(material);
                return material;
            }
            if (material != null) AssetDatabase.DeleteAsset(SkyPath);
            Directory.CreateDirectory(Path.GetDirectoryName(SkyPath));
            material = new Material(shader);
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
        // The glow-worm shader: unlit, brighter than white, swaying and twinkling. An older glow-worm
        // material made with another shader is replaced; this one is reset to the shader's defaults.
        private static Material GlowWormMaterial()
        {
            var shader = Shader.Find("Hollow Glow/Glow Worm");
            var material = AssetDatabase.LoadAssetAtPath<Material>(GlowWormPath);
            if (material != null && material.shader == shader)
            {
                var defaults = new Material(shader);
                material.CopyPropertiesFromMaterial(defaults);
                Object.DestroyImmediate(defaults);
                EditorUtility.SetDirty(material);
                return material;
            }
            if (material != null) AssetDatabase.DeleteAsset(GlowWormPath);
            Directory.CreateDirectory(Path.GetDirectoryName(GlowWormPath));
            material = new Material(shader);
            AssetDatabase.CreateAsset(material, GlowWormPath);
            return material;
        }

        // Glowing crystals from the Hollow Glow crystal shader, reset to its defaults on every rebuild.
        private static Material CrystalMaterial()
        {
            var shader = Shader.Find("Hollow Glow/Crystal");
            var material = AssetDatabase.LoadAssetAtPath<Material>(CrystalPath);
            if (material == null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(CrystalPath));
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, CrystalPath);
                return material;
            }
            var defaults = new Material(shader);
            material.shader = shader;
            material.CopyPropertiesFromMaterial(defaults);
            Object.DestroyImmediate(defaults);
            EditorUtility.SetDirty(material);
            return material;
        }

        // Dark, dry tree roots, drawn on both sides since the strands twist every which way.
        private static Material RootMaterial()
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(RootPath);
            if (material == null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(RootPath));
                material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(material, RootPath);
            }
            material.SetColor("_BaseColor", new Color(0.2f, 0.13f, 0.08f));
            material.SetFloat("_Cull", (float)CullMode.Off);
            MakeMatte(material);
            EditorUtility.SetDirty(material);
            return material;
        }

        // Drifting motes: URP's unlit particle shader, added on top so overlapping specks build up into a glow.
        private static Material GlowMoteMaterial()
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(GlowMotePath);
            if (material == null)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));
                AssetDatabase.CreateAsset(material, GlowMotePath);
            }
            material.SetTexture("_BaseMap", SoftDot());
            material.SetColor("_BaseColor", new Color(1.6f, 1.6f, 1.6f, 1f));
            material.SetFloat("_Surface", 1f);
            material.SetFloat("_Blend", 2f);
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)BlendMode.One);
            material.SetFloat("_ZWrite", 0f);
            material.SetOverrideTag("RenderType", "Transparent");
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.EnableKeyword("_BLENDMODE_ADD");
            material.renderQueue = (int)RenderQueue.Transparent;
            EditorUtility.SetDirty(material);
            return material;
        }

        // A round spot, solid in the middle and fading to nothing at the edge, for each mote.
        private static Texture2D SoftDot()
        {
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(SoftDotPath);
            if (texture != null) return texture;
            const int size = 64;
            var image = new Texture2D(size, size, TextureFormat.RGBA32, false);
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float distance = new Vector2(x - size / 2f + 0.5f, y - size / 2f + 0.5f).magnitude / (size / 2f);
                float alpha = Mathf.Pow(Mathf.Clamp01(1f - distance), 2f);
                image.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
            File.WriteAllBytes(SoftDotPath, image.EncodeToPNG());
            Object.DestroyImmediate(image);
            AssetDatabase.ImportAsset(SoftDotPath);
            var importer = (TextureImporter)AssetImporter.GetAtPath(SoftDotPath);
            importer.alphaIsTransparency = true;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(SoftDotPath);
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

        // Falling droplets: pale, unlit and slightly see-through.
        private static Material DropletMaterial()
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(DropletPath);
            if (material == null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(DropletPath));
                material = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
                AssetDatabase.CreateAsset(material, DropletPath);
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

        // Lit like the rock, drawn on both sides, and coloured by height up each blade.
        private static Material GrassMaterial()
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(GrassPath);
            if (material == null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(GrassPath));
                material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(material, GrassPath);
            }
            material.SetTexture("_BaseMap", GrassColour());
            material.SetColor("_BaseColor", Color.white);
            material.SetFloat("_Smoothness", 0.15f);
            material.SetFloat("_Cull", (float)CullMode.Off);
            EditorUtility.SetDirty(material);
            return material;
        }

        // A strip of colour from the root of a blade (bottom) to its tip (top): deep green in the shade
        // at the base, through fresh green, to sun-bleached yellow at the tips.
        private static Texture2D GrassColour()
        {
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(GrassColourPath);
            if (texture != null) return texture;

            const int height = 64;
            var root = new Color(0.07f, 0.2f, 0.05f);
            var middle = new Color(0.27f, 0.52f, 0.12f);
            var tip = new Color(0.78f, 0.8f, 0.32f);
            var image = new Texture2D(4, height, TextureFormat.RGBA32, false);
            for (int y = 0; y < height; y++)
            {
                float s = (float)y / (height - 1);
                Color colour = s < 0.55f ? Color.Lerp(root, middle, s / 0.55f) : Color.Lerp(middle, tip, (s - 0.55f) / 0.45f);
                for (int x = 0; x < 4; x++) image.SetPixel(x, y, colour);
            }
            File.WriteAllBytes(GrassColourPath, image.EncodeToPNG());
            Object.DestroyImmediate(image);
            AssetDatabase.ImportAsset(GrassColourPath);
            var importer = (TextureImporter)AssetImporter.GetAtPath(GrassColourPath);
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.mipmapEnabled = false;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(GrassColourPath);
        }

        // Stone from the Hollow Glow rock shader. Like the sky, it's reset to the shader's defaults on
        // every rebuild, and an older rock material made with another shader is replaced.
        // The Cave Rocks pack (Splanyic, CC-BY-4.0), sorted by what each piece is for.
        private static RockKit BuildRockKit()
        {
            Material ground = PackMaterial("T_CaveSetGround");
            Material top = PackMaterial("T_CaveSetTop");
            Material wall01 = PackMaterial("T_CaveSetWall01");
            Material wall02 = PackMaterial("T_CaveSetWall02");
            return new RockKit
            {
                Boulders = new[] { Piece("CaveRock01", ground), Piece("CaveRock02", ground), Piece("CaveRock03", ground) },
                Spikes = new[] { Piece("CaveRockSpear01", ground), Piece("CaveRockSpear03", ground), Piece("CaveRockSpear04", ground) },
                Columns = new[] { Piece("CaveRockColumn", ground) },
                Hanging = new[] { Piece("CaveTopSpears01", top), Piece("CaveTopSpears02", top) },
                WallSlabs = new[]
                {
                    Piece("CaveWall01", wall01), Piece("CaveWall02", wall01), Piece("CaveWall03", wall01),
                    Piece("CaveWallCorner01", wall02), Piece("CaveWallCorner02", wall02),
                },
            };
        }

        private static RockPiece Piece(string model, Material material)
        {
            string path = $"{RockModelsPath}/{model}.obj";
            Mesh mesh = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Mesh>().FirstOrDefault();
            if (mesh == null) Debug.LogWarning("Hollow Glow: missing rock model " + path);
            return new RockPiece { Mesh = mesh, Material = material };
        }

        // A lit material from one of the pack's texture sets: its colour map and its normal map.
        private static Material PackMaterial(string name)
        {
            string path = $"{RockModelsPath}/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(material, path);
            }
            material.SetTexture("_BaseMap", PackTexture($"{name}_baseColor.png", false));
            material.SetColor("_BaseColor", Color.white);
            material.SetTexture("_BumpMap", PackTexture($"{name}_normal.png", true));
            material.EnableKeyword("_NORMALMAP");
            MakeMatte(material);
            EditorUtility.SetDirty(material);
            return material;
        }

        // Wildflower petals: lit, matte and two-sided, coloured from a little palette strip.
        private static Material PetalMaterial()
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(PetalPath);
            if (material == null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(PetalPath));
                material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(material, PetalPath);
            }
            material.SetTexture("_BaseMap", PetalPalette());
            material.SetColor("_BaseColor", Color.white);
            material.SetFloat("_Cull", (float)CullMode.Off);
            MakeMatte(material);
            EditorUtility.SetDirty(material);
            return material;
        }

        // Four soft petal colours side by side (butter yellow, white, lilac, coral), then the flower centre.
        private static Texture2D PetalPalette()
        {
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(PetalPalettePath);
            if (texture != null) return texture;
            var colours = new[]
            {
                new Color(1f, 0.86f, 0.35f), new Color(0.96f, 0.95f, 0.9f), new Color(0.75f, 0.6f, 0.95f),
                new Color(1f, 0.55f, 0.42f), new Color(0.45f, 0.3f, 0.1f),
            };
            var image = new Texture2D(colours.Length, 1, TextureFormat.RGBA32, false);
            for (int x = 0; x < colours.Length; x++) image.SetPixel(x, 0, colours[x]);
            File.WriteAllBytes(PetalPalettePath, image.EncodeToPNG());
            Object.DestroyImmediate(image);
            AssetDatabase.ImportAsset(PetalPalettePath);
            var importer = (TextureImporter)AssetImporter.GetAtPath(PetalPalettePath);
            importer.filterMode = FilterMode.Point;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.mipmapEnabled = false;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(PetalPalettePath);
        }

        // Dark iron for the lantern's frame.
        private static Material LanternMetalMaterial()
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(LanternMetalPath);
            if (material == null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(LanternMetalPath));
                material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(material, LanternMetalPath);
            }
            material.SetColor("_BaseColor", new Color(0.09f, 0.08f, 0.07f));
            material.SetFloat("_Metallic", 0.6f);
            material.SetFloat("_Smoothness", 0.3f);
            EditorUtility.SetDirty(material);
            return material;
        }

        // The glowing glass: unlit and brighter than white, so it blooms like a flame behind glass.
        private static Material LanternFlameMaterial()
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(LanternFlamePath);
            if (material == null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(LanternFlamePath));
                material = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
                AssetDatabase.CreateAsset(material, LanternFlamePath);
            }
            material.SetColor("_BaseColor", new Color(2.6f, 1.7f, 0.8f));
            EditorUtility.SetDirty(material);
            return material;
        }

        // No highlights and no sky reflections, so rock never shines, only takes light.
        private static void MakeMatte(Material material)
        {
            material.SetFloat("_Smoothness", 0f);
            material.SetFloat("_SpecularHighlights", 0f);
            material.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
            material.SetFloat("_EnvironmentReflections", 0f);
            material.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
        }

        // The pack's textures are 4K; 2K is plenty at cave distances and keeps memory down.
        private static Texture2D PackTexture(string file, bool normalMap)
        {
            string path = $"{RockModelsPath}/Textures/{file}";
            if (AssetImporter.GetAtPath(path) is TextureImporter importer)
            {
                bool changed = false;
                if (normalMap && importer.textureType != TextureImporterType.NormalMap)
                {
                    importer.textureType = TextureImporterType.NormalMap;
                    changed = true;
                }
                if (importer.maxTextureSize != 2048)
                {
                    importer.maxTextureSize = 2048;
                    changed = true;
                }
                if (changed) importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        private static Material RockMaterial()
        {
            var shader = Shader.Find("Hollow Glow/Rock");
            var material = AssetDatabase.LoadAssetAtPath<Material>(RockPath);
            if (material != null && material.shader == shader)
            {
                var defaults = new Material(shader);
                material.CopyPropertiesFromMaterial(defaults);
                Object.DestroyImmediate(defaults);
            }
            else
            {
                if (material != null) AssetDatabase.DeleteAsset(RockPath);
                Directory.CreateDirectory(Path.GetDirectoryName(RockPath));
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, RockPath);
            }
            material.SetTexture("_BaseMap", RockTexture(RockWallPath + "diff_4k.jpg", TextureImporterType.Default, true));
            material.SetTexture("_NormalMap", RockTexture(RockWallPath + "nor_gl_4k.exr", TextureImporterType.NormalMap, false));
            material.SetTexture("_RoughnessMap", RockTexture(RockWallPath + "rough_4k.jpg", TextureImporterType.Default, false));
            material.SetTexture("_SecondMap", RockTexture(MarblePath + "diff_4k.jpg", TextureImporterType.Default, true));
            material.SetTexture("_SecondNormal", RockTexture(MarblePath + "nor_gl_4k.exr", TextureImporterType.NormalMap, false));
            material.SetTexture("_SecondRoughness", RockTexture(MarblePath + "rough_4k.exr", TextureImporterType.Default, false));
            material.SetTexture("_GroundMap", RockTexture(SandRocksPath + "diff_4k.jpg", TextureImporterType.Default, true));
            material.SetTexture("_GroundNormal", RockTexture(SandRocksPath + "nor_gl_4k.exr", TextureImporterType.NormalMap, false));
            material.SetTexture("_GroundRoughness", RockTexture(SandRocksPath + "rough_4k.exr", TextureImporterType.Default, false));
            material.SetTexture("_GroundMossMap", RockTexture(GroundMossPath + "Color.jpg", TextureImporterType.Default, true));
            material.SetTexture("_GroundMossNormal", RockTexture(GroundMossPath + "NormalGL.jpg", TextureImporterType.NormalMap, false));
            material.SetTexture("_GroundMossRoughness", RockTexture(GroundMossPath + "Roughness.jpg", TextureImporterType.Default, false));
            material.SetTexture("_WallMossMap", RockTexture(WallMossPath + "Color.jpg", TextureImporterType.Default, true));
            material.SetTexture("_WallMossNormal", RockTexture(WallMossPath + "NormalGL.jpg", TextureImporterType.NormalMap, false));
            material.SetTexture("_WallMossRoughness", RockTexture(WallMossPath + "Roughness.jpg", TextureImporterType.Default, false));
            EditorUtility.SetDirty(material);
            return material;
        }

        // One of the Poly Haven or ambientCG maps (all CC0), capped at 2K and with the right colour space:
        // only colour maps are sRGB.
        private static Texture2D RockTexture(string path, TextureImporterType type, bool colour)
        {
            if (AssetImporter.GetAtPath(path) is TextureImporter importer
                && (importer.textureType != type || importer.sRGBTexture != colour || importer.maxTextureSize != 2048))
            {
                importer.textureType = type;
                importer.sRGBTexture = colour;
                importer.maxTextureSize = 2048;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
    }
}

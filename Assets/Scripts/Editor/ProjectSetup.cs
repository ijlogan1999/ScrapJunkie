using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using ScrapCircuit.Game;

namespace ScrapCircuit.EditorTools
{
    /// <summary>
    /// First-open setup. Creates everything that must exist as an asset (scene, URP assets, audio mixer)
    /// through editor APIs so no hand-written asset files or GUIDs are needed in the repository.
    /// </summary>
    [InitializeOnLoad]
    public static class ProjectSetup
    {
        public const string ScenePath = "Assets/Scenes/Main.unity";
        public const string SettingsDir = "Assets/Settings";
        public const string RendererPath = SettingsDir + "/SC_Renderer.asset";
        public const string PipelinePath = SettingsDir + "/SC_URP.asset";
        public const string MixerPath = "Assets/Resources/Audio/MainMixer.mixer";

        static ProjectSetup()
        {
            EditorApplication.delayCall += AutoSetup;
        }

        static void AutoSetup()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                EditorApplication.delayCall += AutoSetup;
                return;
            }
            bool needScene = !File.Exists(ScenePath);
            bool needPipeline = !File.Exists(PipelinePath) || GraphicsSettings.defaultRenderPipeline == null;
            if (needScene || needPipeline) RunSetup(needScene);
        }

        [MenuItem("Scrap Circuit/Setup Project", priority = 0)]
        public static void SetupMenu()
        {
            RunSetup(true);
            EditorUtility.DisplayDialog("Scrap Circuit", "Setup finished. Open Assets/Scenes/Main.unity and press Play.", "OK");
        }

        public static void RunSetup(bool openScene)
        {
            Step("player settings", SetupPlayerSettings);
            Step("model import", AssetImport.EnsureModelSettings);
            Step("render pipeline", SetupPipeline);
            Step("audio mixer", SetupMixer);
            Step("scene", () => SetupScene(openScene));
            AssetDatabase.SaveAssets();
            Debug.Log("[Scrap Circuit] Project setup complete.");
        }

        static void Step(string name, Action action)
        {
            try { action(); }
            catch (Exception e) { Debug.LogWarning("[Scrap Circuit] Setup step '" + name + "' had a problem: " + e.Message); }
        }

        static void EnsureDir(string dir)
        {
            if (!Directory.Exists(dir)) { Directory.CreateDirectory(dir); AssetDatabase.Refresh(); }
        }

        // ------------------------------------------------------------ player settings

        static void SetupPlayerSettings()
        {
            PlayerSettings.companyName = "Scrap Junkie";
            PlayerSettings.productName = "Scrap Circuit";
            if (PlayerSettings.colorSpace != ColorSpace.Linear) PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.defaultScreenWidth = 1920;
            PlayerSettings.defaultScreenHeight = 1080;
            PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
            PlayerSettings.runInBackground = true;
            QualitySettings.vSyncCount = 1;
        }

        // ------------------------------------------------------------ URP

        static void SetupPipeline()
        {
            EnsureDir(SettingsDir);
            var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PipelinePath);
            if (pipeline == null)
            {
                ScriptableRendererData renderer = AssetDatabase.LoadAssetAtPath<ScriptableRendererData>(RendererPath);
                if (renderer == null) renderer = CreateRenderer();
                pipeline = UniversalRenderPipelineAsset.Create(renderer);
                pipeline.supportsHDR = true;
                pipeline.msaaSampleCount = 4;
                pipeline.shadowDistance = 40f;
                AssetDatabase.CreateAsset(pipeline, PipelinePath);
            }
            GraphicsSettings.defaultRenderPipeline = pipeline;
            int current = QualitySettings.GetQualityLevel();
            string[] names = QualitySettings.names;
            for (int i = 0; i < names.Length; i++)
            {
                QualitySettings.SetQualityLevel(i, false);
                QualitySettings.renderPipeline = pipeline;
            }
            QualitySettings.SetQualityLevel(current, false);
            EditorUtility.SetDirty(pipeline);
        }

        static ScriptableRendererData CreateRenderer()
        {
            // Preferred: URP's own factory (internal), which fills in default resources.
            try
            {
                MethodInfo m = typeof(UniversalRenderPipelineAsset).GetMethod("CreateRendererAsset",
                    BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
                if (m != null)
                {
                    ParameterInfo[] ps = m.GetParameters();
                    object[] args = new object[ps.Length];
                    for (int i = 0; i < ps.Length; i++)
                    {
                        if (ps[i].ParameterType == typeof(string)) args[i] = RendererPath;
                        else if (ps[i].ParameterType.IsEnum) args[i] = Enum.ToObject(ps[i].ParameterType, 0); // UniversalRenderer
                        else if (ps[i].ParameterType == typeof(bool)) args[i] = false;
                        else args[i] = ps[i].HasDefaultValue ? ps[i].DefaultValue : null;
                    }
                    var made = m.Invoke(null, args) as ScriptableRendererData;
                    if (made != null)
                    {
                        if (string.IsNullOrEmpty(AssetDatabase.GetAssetPath(made))) AssetDatabase.CreateAsset(made, RendererPath);
                        return made;
                    }
                }
            }
            catch (Exception e) { Debug.Log("[Scrap Circuit] Using fallback renderer creation (" + e.Message + ")"); }

            var data = ScriptableObject.CreateInstance<UniversalRendererData>();
            data.postProcessData = AssetDatabase.LoadAssetAtPath<PostProcessData>(
                "Packages/com.unity.render-pipelines.universal/Runtime/Data/PostProcessData.asset");
            AssetDatabase.CreateAsset(data, RendererPath);
            return data;
        }

        // ------------------------------------------------------------ audio mixer

        /// <summary>
        /// Builds Master > SFX, UI, Ambience, Music with exposed volume parameters. Unity has no public API for
        /// authoring mixers, so this uses the editor's internal controller through reflection. If that fails the
        /// game still runs: AudioSystem falls back to per-source volumes.
        /// </summary>
        static void SetupMixer()
        {
            if (File.Exists(MixerPath)) return;
            EnsureDir("Assets/Resources/Audio");
            Assembly asm = typeof(Editor).Assembly;
            Type ctlType = asm.GetType("UnityEditor.Audio.AudioMixerController");
            Type grpType = asm.GetType("UnityEditor.Audio.AudioMixerGroupController");
            Type pathType = asm.GetType("UnityEditor.Audio.AudioGroupParameterPath");
            Type expType = asm.GetType("UnityEditor.Audio.ExposedAudioParameter");
            if (ctlType == null || grpType == null) throw new Exception("AudioMixerController type not found");
            const BindingFlags F = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

            object ctl = ctlType.GetMethod("CreateMixerControllerAtPath", F).Invoke(null, new object[] { MixerPath });
            object master = ctlType.GetProperty("masterGroup", F).GetValue(ctl, null);
            string[] groups = { "SFX", "UI", "Ambience", "Music" };
            string[] exposed = { "SfxVol", "UiVol", "AmbVol", "MusicVol" };
            object[] made = new object[groups.Length];
            MethodInfo createGroup = ctlType.GetMethod("CreateNewGroup", F);
            MethodInfo addChild = ctlType.GetMethod("AddChildToParent", F);
            MethodInfo addToView = ctlType.GetMethod("AddGroupToCurrentView", F);
            for (int i = 0; i < groups.Length; i++)
            {
                made[i] = createGroup.Invoke(ctl, new object[] { groups[i], false });
                addChild.Invoke(ctl, new object[] { made[i], master });
                if (addToView != null) addToView.Invoke(ctl, new object[] { made[i] });
            }
            try
            {
                MethodInfo volGuid = grpType.GetMethod("GetGUIDForVolume", F);
                MethodInfo addExposed = ctlType.GetMethod("AddExposedParameter", F);
                if (volGuid != null && addExposed != null && pathType != null)
                {
                    object[] all = new object[groups.Length + 1];
                    string[] names = new string[groups.Length + 1];
                    all[0] = master; names[0] = "MasterVol";
                    for (int i = 0; i < groups.Length; i++) { all[i + 1] = made[i]; names[i + 1] = exposed[i]; }
                    for (int i = 0; i < all.Length; i++)
                    {
                        object guid = volGuid.Invoke(all[i], null);
                        object path = Activator.CreateInstance(pathType, new object[] { all[i], guid });
                        addExposed.Invoke(ctl, new object[] { path });
                    }
                    // Rename the exposed parameters (they are created as "MyExposedParam", "MyExposedParam 1", ...).
                    PropertyInfo expProp = ctlType.GetProperty("exposedParameters", F);
                    if (expProp != null && expType != null)
                    {
                        Array arr = expProp.GetValue(ctl, null) as Array;
                        FieldInfo nameField = expType.GetField("name", F);
                        FieldInfo guidField = expType.GetField("guid", F);
                        if (arr != null && nameField != null && guidField != null)
                        {
                            for (int i = 0; i < arr.Length; i++)
                            {
                                object e = arr.GetValue(i);
                                object g = guidField.GetValue(e);
                                for (int k = 0; k < all.Length; k++)
                                    if (Equals(volGuid.Invoke(all[k], null), g)) nameField.SetValue(e, names[k]);
                                arr.SetValue(e, i);
                            }
                            expProp.SetValue(ctl, arr, null);
                        }
                    }
                }
            }
            catch (Exception e) { Debug.Log("[Scrap Circuit] Mixer created without exposed volumes (" + e.Message + "); volume sliders use the fallback."); }
            EditorUtility.SetDirty((UnityEngine.Object)ctl);
            AssetDatabase.SaveAssets();
        }

        // ------------------------------------------------------------ scene

        static void SetupScene(bool open)
        {
            EnsureDir("Assets/Scenes");
            if (!File.Exists(ScenePath))
            {
                if (!open) return;
                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                var camGo = new GameObject("Main Camera");
                camGo.tag = "MainCamera";
                var cam = camGo.AddComponent<Camera>();
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0.35f, 0.7f, 1f);
                cam.fieldOfView = 30f;
                camGo.transform.position = new Vector3(0f, 1.6f, -9f);
                camGo.AddComponent<AudioListener>();
                var lightGo = new GameObject("Sun");
                var light = lightGo.AddComponent<Light>();
                light.type = LightType.Directional;
                light.intensity = 1.2f;
                lightGo.transform.rotation = Quaternion.Euler(45f, -35f, 0f);
                new GameObject("GameBootstrap").AddComponent<GameBootstrap>();
                EditorSceneManager.SaveScene(scene, ScenePath);
            }
            else if (open && EditorSceneManager.GetActiveScene().path != ScenePath
                     && EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            }
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        }
    }
}

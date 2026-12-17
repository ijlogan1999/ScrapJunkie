// Harness self-test (not game code): editor-side API of the kind the project setup script uses.
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace UccSample
{
    [InitializeOnLoad]
    public static class SampleEditor
    {
        static SampleEditor() { EditorApplication.delayCall += () => { }; }

        [MenuItem("Ucc Sample/Setup")]
        public static void Setup()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            new GameObject("Boot").AddComponent<SampleBehaviour>();
            EditorSceneManager.SaveScene(scene, "Assets/Scenes/Sample.unity");
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene("Assets/Scenes/Sample.unity", true) };

            var rendererData = ScriptableObject.CreateInstance<UniversalRendererData>();
            AssetDatabase.CreateAsset(rendererData, "Assets/Settings/Renderer.asset");
            var asset = UniversalRenderPipelineAsset.Create(rendererData);
            AssetDatabase.CreateAsset(asset, "Assets/Settings/URP.asset");
            GraphicsSettings.defaultRenderPipeline = asset;
            QualitySettings.renderPipeline = asset;
            PlayerSettings.colorSpace = ColorSpace.Linear;
            AssetDatabase.SaveAssets();

            var opts = new BuildPlayerOptions { scenes = new[] { "Assets/Scenes/Sample.unity" }, locationPathName = "Builds/Windows/Sample.exe", target = BuildTarget.StandaloneWindows64, options = BuildOptions.None };
            var report = BuildPipeline.BuildPlayer(opts);
            Debug.Log(report.summary.result == UnityEditor.Build.Reporting.BuildResult.Succeeded);
            if (BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.WebGL, BuildTarget.WebGL)) Debug.Log("webgl");
        }
    }

    public class SampleImport : AssetPostprocessor
    {
        void OnPreprocessModel()
        {
            var mi = (ModelImporter)assetImporter;
            mi.globalScale = 1f;
            mi.importAnimation = false;
            mi.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
        }

        void OnPreprocessAudio()
        {
            var ai = (AudioImporter)assetImporter;
            var s = ai.defaultSampleSettings;
            s.loadType = AudioClipLoadType.Streaming;
            ai.defaultSampleSettings = s;
        }
    }
}

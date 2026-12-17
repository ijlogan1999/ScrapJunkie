using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace ScrapCircuit.EditorTools
{
    public static class BuildTools
    {
        [MenuItem("Scrap Circuit/Build All", priority = 20)]
        public static void BuildAll()
        {
            ProjectSetup.RunSetup(false);
            bool win = Build(BuildTarget.StandaloneWindows64, "Builds/Windows/ScrapCircuit.exe");
            bool web = false;
            if (BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.WebGL, BuildTarget.WebGL))
                web = Build(BuildTarget.WebGL, "Builds/WebGL");
            string msg = "Windows build: " + (win ? "OK (Builds/Windows/ScrapCircuit.exe)" : "FAILED, see Console")
                         + "\nWebGL build: " + (web ? "OK (Builds/WebGL)" : "skipped or failed (module not installed?)");
            Debug.Log("[Scrap Circuit] " + msg);
            if (!Application.isBatchMode) EditorUtility.DisplayDialog("Scrap Circuit > Build All", msg, "OK");
        }

        [MenuItem("Scrap Circuit/Build Windows Only", priority = 21)]
        public static void BuildWindows()
        {
            ProjectSetup.RunSetup(false);
            Build(BuildTarget.StandaloneWindows64, "Builds/Windows/ScrapCircuit.exe");
        }

        static bool Build(BuildTarget target, string path)
        {
            if (!File.Exists(ProjectSetup.ScenePath))
            {
                Debug.LogError("[Scrap Circuit] " + ProjectSetup.ScenePath + " is missing. Run Scrap Circuit > Setup Project first.");
                return false;
            }
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            var opts = new BuildPlayerOptions
            {
                scenes = new[] { ProjectSetup.ScenePath },
                locationPathName = path,
                target = target,
                options = BuildOptions.None
            };
            BuildReport report = BuildPipeline.BuildPlayer(opts);
            return report != null && report.summary.result == BuildResult.Succeeded;
        }

        /// <summary>Optional: bake robot prefabs (model + toon materials) into Resources/Prefabs. The game loads the
        /// FBX directly when a prefab does not exist, so this is only a convenience for inspecting robots in the editor.</summary>
        [MenuItem("Scrap Circuit/Rebuild Prefabs", priority = 40)]
        public static void RebuildPrefabs()
        {
            const string dir = "Assets/Resources/Prefabs";
            if (!Directory.Exists(dir)) { Directory.CreateDirectory(dir); AssetDatabase.Refresh(); }
            string[] names = { "Volt", "Crusher", "Signal", "Hive", "Bulwark", "Glitch" };
            int made = 0;
            for (int i = 0; i < names.Length; i++)
            {
                var model = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Resources/Models/" + names[i] + ".fbx");
                if (model == null) continue;
                var inst = (GameObject)PrefabUtility.InstantiatePrefab(model);
                inst.name = names[i];
                PrefabUtility.SaveAsPrefabAsset(inst, dir + "/" + names[i] + ".prefab");
                Object.DestroyImmediate(inst);
                made++;
            }
            AssetDatabase.SaveAssets();
            Debug.Log("[Scrap Circuit] Rebuilt " + made + " robot prefabs in " + dir + ".");
        }
    }
}

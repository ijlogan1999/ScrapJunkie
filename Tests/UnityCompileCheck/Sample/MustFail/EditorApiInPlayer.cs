// FLAVOR: player
// EXPECT: CS0103
// EXPECT: CS0117
// UnityEditor and editor-only package members do not exist in player builds: "Build All" would fail.
using UnityEngine;
using UnityEngine.Rendering.Universal;
public class EditorApiInPlayer : MonoBehaviour
{
    void Start()
    {
        var a = UniversalRenderPipelineAsset.Create();          // declared inside #if UNITY_EDITOR in URP
        AssetDatabase.SaveAssets();
    }
}

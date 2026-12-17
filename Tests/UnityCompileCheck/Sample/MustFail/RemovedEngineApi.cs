// EXPECT: UCC1001
// APIs that exist in the 2021 reference assemblies but not in Unity 6000.3 must be caught by the source index check.
using UnityEngine;
public class RemovedEngineApi : MonoBehaviour
{
    void Start()
    {
        // UnityEngine.Experimental.Rendering.RayTracingAccelerationStructure moved to UnityEngine.Rendering in 2023.1
        UnityEngine.Experimental.Rendering.RayTracingAccelerationStructure rt = null;
        Debug.Log(rt);
    }
}

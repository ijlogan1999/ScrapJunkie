// EXPECT: CS0117
// The NuGet engine modules are publicized builds; the harness restores real accessibility, so engine
// internals must be rejected exactly as Unity would reject them.
using UnityEngine;
public class EngineInternals : MonoBehaviour
{
    void Start() { Debug.Log(Object.GetOffsetOfInstanceIDInCPlusPlusObject()); }
}

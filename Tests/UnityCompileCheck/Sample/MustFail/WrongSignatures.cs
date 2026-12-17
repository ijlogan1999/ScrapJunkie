// EXPECT: CS1061
// EXPECT: CS0117
// EXPECT: CS1503
// Misremembered package APIs must not slip through.
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
public class WrongSignatures : MonoBehaviour
{
    void Start()
    {
        var a = new InputAction("x");
        a.AddBinding(42);                                  // CS1503
        bool p = a.IsHeldDown();                           // CS1061: no such member
        var bloom = ScriptableObject.CreateInstance<Bloom>();
        bloom.strength.Override(1f);                       // CS1061: it is "intensity"
        var t = gameObject.AddComponent<Text>();
        t.alignment = TextAnchor.Centre;                   // CS0117
    }
}

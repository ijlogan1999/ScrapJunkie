// Harness self-test (not game code): a small MonoBehaviour using the same kinds of API as the game layer.
// It must compile clean on every run in the editor, Windows player and WebGL player configurations.
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace UccSample
{
    public class SampleBehaviour : MonoBehaviour
    {
        [SerializeField] float speed = 2f;
        InputActionMap map;
        InputAction light, move;
        Volume volume;
        Text label;
        readonly List<string> log = new List<string>();

        void Awake()
        {
            // Input System, built in code
            map = new InputActionMap("P1");
            light = map.AddAction("L", InputActionType.Button, "<Keyboard>/u");
            light.AddBinding("<Gamepad>/buttonWest");
            move = map.AddAction("Move", InputActionType.Value);
            move.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/w").With("Down", "<Keyboard>/s")
                .With("Left", "<Keyboard>/a").With("Right", "<Keyboard>/d");
            move.AddBinding("<Gamepad>/leftStick");
            map.devices = new InputDevice[] { Keyboard.current };
            map.Enable();
            light.performed += OnLight;
            string json = map.SaveBindingOverridesAsJson();
            map.LoadBindingOverridesFromJson(json);
            InputSystem.onDeviceChange += (device, change) => { if (change == InputDeviceChange.Added) log.Add(device.displayName); };
            foreach (var pad in Gamepad.all) log.Add(pad.name + pad.buttonSouth.isPressed);

            // URP volume made in code
            var go = new GameObject("PostFx");
            volume = go.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 10f;
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            var bloom = profile.Add<Bloom>(true);
            bloom.intensity.Override(1.2f);
            bloom.threshold.Override(0.9f);
            bloom.scatter.value = 0.6f;
            var vig = profile.Add<Vignette>();
            vig.intensity.Override(0.25f);
            vig.color.Override(Color.black);
            var grade = profile.Add<ColorAdjustments>();
            grade.saturation.Override(20f);
            grade.contrast.Override(10f);
            grade.postExposure.overrideState = true;
            volume.sharedProfile = profile;
            if (profile.TryGet<Bloom>(out var b2)) b2.active = true;

            // camera
            var cam = new GameObject("Cam").AddComponent<Camera>();
            var data = cam.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.FastApproximateAntialiasing;
            data.renderShadows = false;
            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (urp != null) { urp.renderScale = 1f; urp.msaaSampleCount = 4; log.Add(urp.supportsHDR.ToString()); }

            // uGUI built in code
            var canvasGo = new GameObject("Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            label = new GameObject("Label").AddComponent<Text>();
            label.transform.SetParent(canvas.transform, false);
            label.font = Resources.Load<Font>("Fonts/Sample");
            label.alignment = TextAnchor.MiddleCenter;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            var img = new GameObject("Bar").AddComponent<Image>();
            img.type = Image.Type.Filled;
            img.fillMethod = Image.FillMethod.Horizontal;
            img.fillAmount = 0.5f;
            img.raycastTarget = false;
            img.rectTransform.anchorMin = Vector2.zero;
            var outline = label.gameObject.AddComponent<Outline>();
            outline.effectDistance = new Vector2(2, -2);

            // Unity 6 spellings
            var any = Object.FindFirstObjectByType<Camera>();
            var all = Object.FindObjectsByType<Light>(FindObjectsSortMode.None);
            log.Add(any.name + all.Length);
            var mat = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            mat.SetColor("_BaseColor", Color.red);
            mat.EnableKeyword("_EMISSION");
            StartCoroutine(Tick());
        }

        void OnLight(InputAction.CallbackContext ctx) { log.Add(ctx.control.path + ctx.ReadValueAsButton()); }

        IEnumerator Tick()
        {
            while (true)
            {
                Vector2 v = move.ReadValue<Vector2>();
                transform.position += new Vector3(v.x, v.y, 0f) * speed * Time.unscaledDeltaTime;
                if (light.WasPressedThisFrame() && label != null) label.text = "L";
                yield return null;
            }
        }

        public void Rebind(System.Action done)
        {
            light.Disable();
            var op = light.PerformInteractiveRebinding(0)
                .WithControlsExcluding("<Mouse>")
                .WithCancelingThrough("<Keyboard>/escape")
                .OnMatchWaitForAnother(0.1f)
                .OnComplete(o => { o.Dispose(); light.Enable(); done(); })
                .OnCancel(o => { o.Dispose(); light.Enable(); });
            op.Start();
            log.Add(light.GetBindingDisplayString(0));
        }

        void OnDestroy() { map?.Dispose(); }
    }

    /// <summary>A renderer feature, to prove ScriptableRendererFeature/ScriptableRenderPass survive in the references.</summary>
    public class SampleFeature : ScriptableRendererFeature
    {
        class Pass : ScriptableRenderPass { }
        Pass pass;
        public override void Create() { pass = new Pass { renderPassEvent = RenderPassEvent.AfterRenderingTransparents }; }
        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData) { renderer.EnqueuePass(pass); }
    }
}

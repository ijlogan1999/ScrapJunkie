using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UI;
using ScrapCircuit.Sim;

namespace ScrapCircuit.Game
{
    /// <summary>User settings, saved as JSON in Application.persistentDataPath/settings.json.</summary>
    [Serializable]
    public sealed class GameSettings
    {
        public float MasterVolume = 0.9f, SfxVolume = 1f, UiVolume = 0.9f, AmbienceVolume = 0.7f, MusicVolume = 0.8f;
        public bool Fullscreen = true;
        public int ResolutionWidth = 0, ResolutionHeight = 0;     // 0 = native
        public bool InputDisplay = false;
        public bool ScreenShake = true;
        public string LastOnlineAddress = "";
        public int CpuDifficulty = 1;                              // 0 easy, 1 novice, 2 intermediate, 3 hard, 4 expert

        static string FilePath { get { return Path.Combine(Application.persistentDataPath, "settings.json"); } }

        public static GameSettings Load()
        {
            try
            {
                if (File.Exists(FilePath))
                {
                    var s = JsonUtility.FromJson<GameSettings>(File.ReadAllText(FilePath));
                    if (s != null) return s;
                }
            }
            catch (Exception e) { Debug.LogWarning("Could not load settings: " + e.Message); }
            return new GameSettings();
        }

        public void Save()
        {
            try { File.WriteAllText(FilePath, JsonUtility.ToJson(this, true)); }
            catch (Exception e) { Debug.LogWarning("Could not save settings: " + e.Message); }
        }

        /// <summary>Applies resolution/fullscreen. Audio volumes are applied by AudioSystem.ApplyVolumes.</summary>
        public void ApplyVideo()
        {
            if (Application.isEditor || Application.platform == RuntimePlatform.WebGLPlayer) return;
            int w = ResolutionWidth > 0 ? ResolutionWidth : Display.main.systemWidth;
            int h = ResolutionHeight > 0 ? ResolutionHeight : Display.main.systemHeight;
            Screen.SetResolution(w, h, Fullscreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed);
        }
    }

    /// <summary>Loads the sim's JSON data from Resources/Data.</summary>
    public static class GameDataLoader
    {
        /// <summary>The one playable robot first, then the six kits that supply each path's specials, super and chassis.</summary>
        public static readonly string[] RosterOrder = { "scrap", "volt", "crusher", "signal", "hive", "bulwark", "glitch" };

        public static GameData Load()
        {
            TextAsset universal = Resources.Load<TextAsset>("Data/universal");
            if (universal == null) throw new Exception("Resources/Data/universal.json is missing");
            var robots = new List<string>();
            for (int i = 0; i < RosterOrder.Length; i++)
            {
                TextAsset t = Resources.Load<TextAsset>("Data/" + RosterOrder[i]);
                if (t != null) robots.Add(t.text);
            }
            if (robots.Count == 0) throw new Exception("No robot data files found in Resources/Data");
            return GameData.Load(universal.text, robots);
        }
    }

    /// <summary>A screen in the UI stack (menus, the match, overlays). Build your UI under Root in OnEnter.</summary>
    public abstract class UIScreen
    {
        public GameApp App;
        public RectTransform Root;          // full-screen rect on the UI canvas, created before OnEnter
        public bool IsTop;                  // true while this is the top-most screen
        /// <summary>Overlays (pause, card picker) return true so the screen below keeps being drawn.</summary>
        public virtual bool IsOverlay { get { return false; } }
        public virtual void OnEnter() { }
        public virtual void OnExit() { }
        /// <summary>Called every frame while this screen is on top.</summary>
        public virtual void OnUpdate(float dt) { }
        /// <summary>Called every frame while another screen covers this one (only if that one is an overlay).</summary>
        public virtual void OnBackgroundUpdate(float dt) { }
        /// <summary>Called when the screen above was popped and this one is on top again.</summary>
        public virtual void OnResume() { }
    }

    /// <summary>
    /// Application singleton: owns data, settings, input, audio, the UI canvas and the screen stack.
    /// </summary>
    public sealed class GameApp : MonoBehaviour
    {
        public static GameApp Instance { get; private set; }

        public GameData Data { get; private set; }
        public GameSettings Settings { get; private set; }
        public InputManager Input { get; private set; }
        public AudioSystem Audio { get; private set; }
        public Canvas UiCanvas { get; private set; }
        public Camera MainCamera { get; private set; }
        public string LoadError { get; private set; }

        readonly List<UIScreen> stack = new List<UIScreen>();
        Image fade;
        float fadeAlpha, fadeTarget;
        Action fadeAction;

        /// <summary>Factory for the first screen. Fork B2 / the menu code can replace this before Start runs,
        /// or call SetRoot later. Defaults to the built-in TitleScreen.</summary>
        public static Func<UIScreen> FirstScreenFactory;

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            DontDestroyOnLoad(gameObject);
            Application.targetFrameRate = 60;
            QualitySettings.vSyncCount = 1;

            Settings = GameSettings.Load();
            Settings.ApplyVideo();
            try { Data = GameDataLoader.Load(); }
            catch (Exception e) { LoadError = e.Message; Debug.LogError("[Scrap Circuit] Data load failed: " + e); }

            Input = new InputManager();
            MainCamera = FindOrCreateCamera();
            PostFx.EnableOn(MainCamera);
            PostFx.Create(transform);
            Mats.SetLight(new Vector3(-0.45f, 0.75f, -0.5f), new Color(1.0f, 0.97f, 0.9f), new Color(0.45f, 0.5f, 0.7f));

            var audioGo = new GameObject("Audio");
            audioGo.transform.SetParent(transform, false);
            Audio = audioGo.AddComponent<AudioSystem>();
            Audio.Init(Settings);

            UiCanvas = UiKit.CreateCanvas("UI", transform, 10);
            var fadeCanvas = UiKit.CreateCanvas("Fade", transform, 100);
            fade = UiKit.AddImage(UiKit.Fill("FadeImage", fadeCanvas.transform), new Color(0.06f, 0.05f, 0.1f, 0f));
        }

        void Start()
        {
            if (Instance != this) return;
            UIScreen first = FirstScreenFactory != null ? FirstScreenFactory() : new TitleScreen();
            SetRoot(first);
        }

        void OnDestroy()
        {
            if (Instance == this)
            {
                if (Input != null) Input.Dispose();
                Instance = null;
            }
        }

        Camera FindOrCreateCamera()
        {
            Camera cam = Camera.main;
            if (cam == null)
            {
                var go = new GameObject("Main Camera");
                go.tag = "MainCamera";
                cam = go.AddComponent<Camera>();
                go.AddComponent<AudioListener>();
            }
            if (FindFirstObjectByType<AudioListener>() == null) cam.gameObject.AddComponent<AudioListener>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.10f, 0.09f, 0.16f);
            cam.fieldOfView = 30f;
            cam.nearClipPlane = 0.3f;
            cam.farClipPlane = 400f;
            return cam;
        }

        // ------------------------------------------------------------ screen stack

        public UIScreen Top { get { return stack.Count > 0 ? stack[stack.Count - 1] : null; } }
        public int StackCount { get { return stack.Count; } }

        /// <summary>Pushes a screen on top of the stack.</summary>
        public void Push(UIScreen screen)
        {
            if (Top != null) Top.IsTop = false;
            screen.App = this;
            screen.Root = UiKit.Fill(screen.GetType().Name, UiCanvas.transform);
            stack.Add(screen);
            screen.IsTop = true;
            RefreshVisibility();
            screen.OnEnter();
        }

        /// <summary>Removes the top screen and resumes the one below.</summary>
        public void Pop()
        {
            if (stack.Count == 0) return;
            UIScreen s = stack[stack.Count - 1];
            stack.RemoveAt(stack.Count - 1);
            Remove(s);
            if (Top != null) { Top.IsTop = true; RefreshVisibility(); Top.OnResume(); }
        }

        /// <summary>Replaces the top screen.</summary>
        public void Replace(UIScreen screen)
        {
            if (stack.Count > 0)
            {
                UIScreen s = stack[stack.Count - 1];
                stack.RemoveAt(stack.Count - 1);
                Remove(s);
            }
            Push(screen);
        }

        /// <summary>Clears the whole stack and starts over with one screen.</summary>
        public void SetRoot(UIScreen screen)
        {
            for (int i = stack.Count - 1; i >= 0; i--) Remove(stack[i]);
            stack.Clear();
            Push(screen);
        }

        /// <summary>Fades to black, runs the action (usually SetRoot/Replace/Push), fades back in.</summary>
        public void Transition(Action action, float speed = 5f)
        {
            if (fadeAction != null) return;
            fadeAction = action;
            fadeTarget = 1f;
            fadeSpeed = speed;
        }

        public bool InTransition { get { return fadeAction != null || fadeAlpha > 0.5f; } }
        float fadeSpeed = 5f;

        void Remove(UIScreen s)
        {
            s.IsTop = false;
            try { s.OnExit(); } catch (Exception e) { Debug.LogException(e); }
            if (s.Root != null) Destroy(s.Root.gameObject);
        }

        void RefreshVisibility()
        {
            // A screen is visible if it is the top or every screen above it is an overlay.
            bool visible = true;
            for (int i = stack.Count - 1; i >= 0; i--)
            {
                if (stack[i].Root != null) stack[i].Root.gameObject.SetActive(visible);
                if (!stack[i].IsOverlay) visible = false;
            }
        }

        void Update()
        {
            if (Instance != this) return;
            float dt = Time.unscaledDeltaTime;
            Input.Poll();

            fadeAlpha = Mathf.MoveTowards(fadeAlpha, fadeTarget, dt * fadeSpeed);
            if (fadeAction != null && fadeAlpha >= 1f)
            {
                Action a = fadeAction;
                fadeAction = null;
                fadeTarget = 0f;
                try { a(); } catch (Exception e) { Debug.LogException(e); }
            }
            UiKit.SetAlpha(fade, fadeAlpha);

            UIScreen top = Top;
            if (top == null) return;
            // Screens below an overlay keep updating in the background (the match keeps rendering while paused).
            if (top.IsOverlay)
            {
                for (int i = stack.Count - 2; i >= 0; i--)
                {
                    UIScreen below = stack[i];
                    below.OnBackgroundUpdate(dt);
                    if (!below.IsOverlay) break;
                }
            }
            if (Top == top && fadeAction == null) top.OnUpdate(dt);
        }
    }

    /// <summary>
    /// Entry point. Lives in Main.unity, and is also created automatically after scene load when missing, so
    /// pressing Play in any scene (even an empty one) starts the game.
    /// </summary>
    public sealed class GameBootstrap : MonoBehaviour
    {
        void Awake() { Ensure(); }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void AutoStart() { Ensure(); }

        static void Ensure()
        {
            if (GameApp.Instance != null) return;
            var go = new GameObject("GameApp");
            go.AddComponent<GameApp>();
        }
    }
}

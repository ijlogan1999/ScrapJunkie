using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace ScrapCircuit.Game
{
    /// <summary>Shader lookup, toon material factory and the global light the toon shader reads.</summary>
    public static class Mats
    {
        static Shader toon, sprite, spriteAdd;
        static readonly Dictionary<long, Material> toonCache = new Dictionary<long, Material>();
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
        static readonly int OutlineWidthId = Shader.PropertyToID("_OutlineWidth");
        public static readonly int FlashId = Shader.PropertyToID("_Flash");
        public static readonly int ColorId = Shader.PropertyToID("_Color");

        static Shader Find(string name, string resource)
        {
            Shader s = Resources.Load<Shader>("Shaders/" + resource);
            if (s == null) s = Shader.Find(name);
            if (s == null) s = Shader.Find("Universal Render Pipeline/Unlit");
            if (s == null) s = Shader.Find("Sprites/Default");
            return s;
        }

        public static Shader Toon { get { if (toon == null) toon = Find("ScrapCircuit/Toon", "Toon"); return toon; } }
        public static Shader Sprite { get { if (sprite == null) sprite = Find("ScrapCircuit/Sprite", "Sprite"); return sprite; } }
        public static Shader SpriteAdd { get { if (spriteAdd == null) spriteAdd = Find("ScrapCircuit/SpriteAdd", "SpriteAdd"); return spriteAdd; } }

        /// <summary>A new toon material. emissive > 0 makes it glow (HDR, picked up by bloom).</summary>
        static List<Material> scope;
        /// <summary>Starts tracking every material created from here on, so a match can free them all when it ends
        /// (materials are not destroyed with their GameObjects).</summary>
        public static void BeginScope() { EndScope(); scope = new List<Material>(256); }
        public static void EndScope()
        {
            if (scope == null) return;
            for (int i = 0; i < scope.Count; i++) if (scope[i] != null) UnityEngine.Object.Destroy(scope[i]);
            scope = null;
        }

        public static Material NewToon(Color color, float emissive = 0f, float outline = 0.02f)
        {
            var m = new Material(Toon);
            if (scope != null) scope.Add(m);
            m.SetColor(BaseColorId, color);
            if (m.HasProperty("_Color")) m.SetColor("_Color", color);
            m.SetColor(EmissionId, emissive > 0f ? color * emissive : Color.black);
            m.SetFloat(OutlineWidthId, outline);
            return m;
        }

        /// <summary>Shared (cached) toon material for static scenery.</summary>
        public static Material SharedToon(Color color, float emissive = 0f, float outline = 0.02f)
        {
            Color32 c = color;
            long key = ((long)c.r << 40) | ((long)c.g << 32) | ((long)c.b << 24) | ((long)Mathf.RoundToInt(emissive * 10f) << 12) | (long)Mathf.RoundToInt(outline * 1000f);
            Material m;
            if (!toonCache.TryGetValue(key, out m) || m == null) { m = NewToon(color, emissive, outline); toonCache[key] = m; }
            return m;
        }

        public static Material NewSprite(Texture tex, bool additive, int queue = 3000)
        {
            var m = new Material(additive ? SpriteAdd : Sprite);
            if (scope != null) scope.Add(m);
            if (tex != null) m.mainTexture = tex;
            m.renderQueue = queue;
            return m;
        }

        public static Color ReadColor(Material m, Color fallback)
        {
            if (m == null) return fallback;
            if (m.HasProperty("_BaseColor")) return m.GetColor("_BaseColor");
            if (m.HasProperty("_Color")) return m.GetColor("_Color");
            return fallback;
        }

        public static void SetLight(Vector3 towardLight, Color lightColor, Color ambient)
        {
            Shader.SetGlobalVector("_SCLightDir", towardLight.normalized);
            Shader.SetGlobalColor("_SCLightColor", lightColor);
            Shader.SetGlobalColor("_SCAmbient", ambient);
        }

        /// <summary>
        /// Replaces every material under root with toon materials. Material names containing "Emissive" glow,
        /// "Accent"/"Body" pick palette entries when a palette is given (otherwise the imported colors are kept).
        /// Returns the created materials (index 0 body, 1 accent, 2 emissive when present).
        /// </summary>
        public static List<Material> Toonify(GameObject root, Color[] palette, float outline, bool shared)
        {
            var made = new Dictionary<string, Material>();
            var list = new List<Material>();
            var renderers = root.GetComponentsInChildren<Renderer>(true);
            for (int r = 0; r < renderers.Length; r++)
            {
                var rend = renderers[r];
                var src = rend.sharedMaterials;
                var dst = new Material[src.Length];
                for (int i = 0; i < src.Length; i++)
                {
                    string name = src[i] != null ? src[i].name : "Body";
                    int slot = name.IndexOf("Emissive", StringComparison.OrdinalIgnoreCase) >= 0 ? 2
                             : name.IndexOf("Accent", StringComparison.OrdinalIgnoreCase) >= 0 ? 1 : 0;
                    Color c = ReadColor(src[i], slot == 2 ? Color.cyan : slot == 1 ? Color.gray : Color.white);
                    if (palette != null && slot < palette.Length) c = palette[slot];
                    c.a = 1f;
                    string key = slot + "_" + ColorUtility.ToHtmlStringRGB(c);
                    Material m;
                    if (!made.TryGetValue(key, out m))
                    {
                        float em = slot == 2 ? 2.6f : 0f;
                        m = shared ? SharedToon(c, em, outline) : NewToon(c, em, outline);
                        m.name = slot == 2 ? "Emissive" : slot == 1 ? "Accent" : "Body";
                        made[key] = m;
                        list.Add(m);
                    }
                    dst[i] = m;
                }
                rend.sharedMaterials = dst;
                rend.shadowCastingMode = ShadowCastingMode.Off;
                rend.receiveShadows = false;
                var mf = rend.GetComponent<MeshFilter>();
                if (mf != null) MeshUtil.BakeOutlineNormals(mf.sharedMesh);
            }
            return list;
        }
    }

    public static class MeshUtil
    {
        static readonly HashSet<int> baked = new HashSet<int>();

        /// <summary>
        /// Flat-shaded meshes have split normals at every edge, which tears an inverted-hull outline apart.
        /// This stores position-averaged normals in UV channel 3 for the outline pass. Needs a readable mesh;
        /// silently does nothing otherwise (the shader then falls back to the regular normals).
        /// </summary>
        public static void BakeOutlineNormals(Mesh mesh)
        {
            if (mesh == null || baked.Contains(mesh.GetInstanceID())) return;
            baked.Add(mesh.GetInstanceID());
            if (!mesh.isReadable) return;
            try
            {
                Vector3[] verts = mesh.vertices;
                Vector3[] normals = mesh.normals;
                if (normals == null || normals.Length != verts.Length) return;
                var sums = new Dictionary<Vector3Int, Vector3>(verts.Length);
                var keys = new Vector3Int[verts.Length];
                for (int i = 0; i < verts.Length; i++)
                {
                    var k = new Vector3Int(Mathf.RoundToInt(verts[i].x * 2000f), Mathf.RoundToInt(verts[i].y * 2000f), Mathf.RoundToInt(verts[i].z * 2000f));
                    keys[i] = k;
                    Vector3 s;
                    sums.TryGetValue(k, out s);
                    sums[k] = s + normals[i];
                }
                var smooth = new List<Vector3>(verts.Length);
                for (int i = 0; i < verts.Length; i++)
                {
                    Vector3 n = sums[keys[i]];
                    smooth.Add(n.sqrMagnitude > 1e-8f ? n.normalized : normals[i]);
                }
                mesh.SetUVs(3, smooth);
            }
            catch (Exception) { /* non-readable or unusual mesh: keep regular normals */ }
        }

        public static Mesh Quad(float w, float h, Color top, Color bottom)
        {
            var m = new Mesh();
            m.vertices = new[] { new Vector3(-w / 2, 0, 0), new Vector3(w / 2, 0, 0), new Vector3(w / 2, h, 0), new Vector3(-w / 2, h, 0) };
            m.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
            m.colors = new[] { bottom, bottom, top, top };
            m.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            m.RecalculateBounds();
            return m;
        }

        public static GameObject QuadObject(string name, Transform parent, float w, float h, Color top, Color bottom, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = Quad(w, h, top, bottom);
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return go;
        }

        public static GameObject Primitive(PrimitiveType type, string name, Transform parent, Vector3 pos, Vector3 scale, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            var col = go.GetComponent<Collider>();
            if (col != null) UnityEngine.Object.Destroy(col);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            return go;
        }

        public static Transform FindDeep(Transform root, string name)
        {
            if (root.name == name) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                Transform t = FindDeep(root.GetChild(i), name);
                if (t != null) return t;
            }
            return null;
        }
    }

    /// <summary>Procedurally generated textures and UI sprites (no image assets in the project).</summary>
    public static class ProcTex
    {
        static readonly Dictionary<string, Texture2D> texCache = new Dictionary<string, Texture2D>();
        static readonly Dictionary<string, Sprite> spriteCache = new Dictionary<string, Sprite>();

        public delegate Color PixelFunc(float u, float v);

        public static Texture2D Make(string key, int w, int h, PixelFunc f, bool repeat = false)
        {
            Texture2D t;
            if (texCache.TryGetValue(key, out t) && t != null) return t;
            t = new Texture2D(w, h, TextureFormat.RGBA32, false);
            t.name = key;
            t.wrapMode = repeat ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
            t.filterMode = FilterMode.Bilinear;
            var px = new Color[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    px[y * w + x] = f((x + 0.5f) / w, (y + 0.5f) / h);
            t.SetPixels(px);
            t.Apply(false, false);
            texCache[key] = t;
            return t;
        }

        public static Sprite AsSprite(Texture2D t, Vector4 border = default(Vector4))
        {
            Sprite s;
            if (spriteCache.TryGetValue(t.name, out s) && s != null) return s;
            s = Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, border);
            s.name = t.name;
            spriteCache[t.name] = s;
            return s;
        }

        static float Smooth(float edge0, float edge1, float x) { return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(edge0, edge1, x)); }
        static Color W(float a) { return new Color(1f, 1f, 1f, Mathf.Clamp01(a)); }

        public static Texture2D White { get { return Make("white", 4, 4, (u, v) => Color.white); } }

        public static Texture2D SoftCircle { get { return Make("soft", 64, 64, (u, v) => W(1f - Smooth(0.0f, 0.5f, Vector2.Distance(new Vector2(u, v), new Vector2(0.5f, 0.5f))))); } }

        public static Texture2D Disc { get { return Make("disc", 64, 64, (u, v) => W(1f - Smooth(0.44f, 0.48f, Vector2.Distance(new Vector2(u, v), new Vector2(0.5f, 0.5f))))); } }

        public static Texture2D Ring
        {
            get
            {
                return Make("ring", 128, 128, (u, v) =>
                {
                    float d = Vector2.Distance(new Vector2(u, v), new Vector2(0.5f, 0.5f));
                    return W(Smooth(0.36f, 0.40f, d) * (1f - Smooth(0.45f, 0.49f, d)));
                });
            }
        }

        /// <summary>Spiky comic impact burst.</summary>
        public static Texture2D Burst(int spikes, float inner, string key)
        {
            return Make(key, 256, 256, (u, v) =>
            {
                float x = u - 0.5f, y = v - 0.5f;
                float d = Mathf.Sqrt(x * x + y * y) * 2f;
                float a = Mathf.Atan2(y, x);
                float saw = Mathf.Abs(Mathf.Repeat(a / (2f * Mathf.PI) * spikes, 1f) - 0.5f) * 2f;
                float jitter = 0.08f * Mathf.Sin(a * 3f + 1.3f) + 0.05f * Mathf.Sin(a * 7f);
                float radius = Mathf.Lerp(0.96f, inner, saw) + jitter * 0.5f;
                return W(1f - Smooth(radius - 0.03f, radius, d));
            });
        }

        public static Texture2D Star { get { return Burst(8, 0.35f, "star8"); } }
        public static Texture2D BigBurst { get { return Burst(14, 0.62f, "burst14"); } }

        /// <summary>Elongated spark streak (horizontal).</summary>
        public static Texture2D Streak
        {
            get
            {
                return Make("streak", 128, 32, (u, v) =>
                {
                    float a = (1f - Mathf.Abs(v - 0.5f) * 2f) * Mathf.Sin(u * Mathf.PI);
                    return W(a * a * 1.5f);
                });
            }
        }

        public static Texture2D Puff
        {
            get
            {
                return Make("puff", 64, 64, (u, v) =>
                {
                    float x = u - 0.5f, y = v - 0.5f;
                    float a = Mathf.Atan2(y, x);
                    float d = Mathf.Sqrt(x * x + y * y);
                    float r = 0.40f + 0.06f * Mathf.Sin(a * 5f);
                    return W(1f - Smooth(r - 0.04f, r, d));
                });
            }
        }

        /// <summary>Zig-zag lightning bolt (horizontal).</summary>
        public static Texture2D Bolt
        {
            get
            {
                return Make("bolt", 128, 64, (u, v) =>
                {
                    float zig = 0.5f + 0.28f * (Mathf.PingPong(u * 4f, 1f) - 0.5f) * 2f;
                    float d = Mathf.Abs(v - zig);
                    return W((1f - Smooth(0.06f, 0.12f, d)) * Mathf.Sin(u * Mathf.PI));
                });
            }
        }

        /// <summary>Radial speed lines with a clear center, for full-screen flashes.</summary>
        public static Texture2D SpeedLines
        {
            get
            {
                return Make("speedlines", 512, 512, (u, v) =>
                {
                    float x = u - 0.5f, y = v - 0.5f;
                    float d = Mathf.Sqrt(x * x + y * y) * 2f;
                    float a = Mathf.Atan2(y, x) / (2f * Mathf.PI) + 0.5f;
                    float n = Hash(Mathf.Floor(a * 90f));
                    float line = Mathf.Abs(Mathf.Repeat(a * 90f, 1f) - 0.5f) * 2f;
                    float width = 0.25f + 0.6f * n;
                    float start = 0.45f + 0.35f * Hash(Mathf.Floor(a * 90f) + 31f);
                    return W((1f - Smooth(width - 0.1f, width, line)) * Smooth(start, start + 0.25f, d));
                });
            }
        }

        /// <summary>Horizontal speed lines for dashes and the super panel.</summary>
        public static Texture2D HLines
        {
            get
            {
                return Make("hlines", 256, 256, (u, v) =>
                {
                    float row = Mathf.Floor(v * 40f);
                    float n = Hash(row);
                    float len = 0.3f + 0.7f * Hash(row + 17f);
                    float pos = Mathf.Repeat(u + n, 1f);
                    float inRow = Mathf.Abs(Mathf.Repeat(v * 40f, 1f) - 0.5f) * 2f;
                    return W(pos < len ? (1f - Smooth(0.3f + 0.5f * n, 0.9f, inRow)) * (pos / len) : 0f);
                }, true);
            }
        }

        /// <summary>Tileable halftone dot pattern (white dots on transparent).</summary>
        public static Texture2D Halftone
        {
            get
            {
                return Make("halftone", 32, 32, (u, v) =>
                {
                    float d1 = Vector2.Distance(new Vector2(u, v), new Vector2(0.25f, 0.25f));
                    float d2 = Vector2.Distance(new Vector2(u, v), new Vector2(0.75f, 0.75f));
                    return W(1f - Smooth(0.14f, 0.18f, Mathf.Min(d1, d2)));
                }, true);
            }
        }

        /// <summary>Vertical gradient whose dots fade out toward the top (for panel shading).</summary>
        public static Texture2D HalftoneFade
        {
            get
            {
                return Make("halftonefade", 128, 128, (u, v) =>
                {
                    float cu = Mathf.Repeat(u * 8f, 1f) - 0.5f, cv = Mathf.Repeat(v * 8f + (Mathf.Floor(u * 8f) % 2f) * 0.5f, 1f) - 0.5f;
                    float r = 0.48f * (1f - v);
                    return W(1f - Smooth(r - 0.06f, r, Mathf.Sqrt(cu * cu + cv * cv)));
                });
            }
        }

        /// <summary>Rounded rectangle with a thick dark border, 9-sliced for comic panels and buttons.</summary>
        public static Sprite PanelSprite
        {
            get
            {
                Texture2D t = Make("panel", 64, 64, (u, v) =>
                {
                    float x = Mathf.Abs(u - 0.5f) * 64f, y = Mathf.Abs(v - 0.5f) * 64f;
                    float dx = Mathf.Max(x - 22f, 0f), dy = Mathf.Max(y - 22f, 0f);
                    float d = Mathf.Sqrt(dx * dx + dy * dy);      // distance outside the inner square, corner radius 10
                    float alpha = 1f - Smooth(9f, 10f, d);
                    float border = Smooth(4.5f, 5.5f, d);          // outer 5 px are ink
                    Color c = Color.Lerp(Color.white, new Color(0.06f, 0.05f, 0.1f, 1f), border);
                    c.a = alpha;
                    return c;
                });
                return AsSprite(t, new Vector4(16, 16, 16, 16));
            }
        }

        /// <summary>Solid rounded rectangle (white), 9-sliced.</summary>
        public static Sprite RoundSprite
        {
            get
            {
                Texture2D t = Make("round", 32, 32, (u, v) =>
                {
                    float x = Mathf.Abs(u - 0.5f) * 32f, y = Mathf.Abs(v - 0.5f) * 32f;
                    float dx = Mathf.Max(x - 10f, 0f), dy = Mathf.Max(y - 10f, 0f);
                    return W(1f - Smooth(5f, 6f, Mathf.Sqrt(dx * dx + dy * dy)));
                });
                return AsSprite(t, new Vector4(8, 8, 8, 8));
            }
        }

        public static Sprite WhiteSprite { get { return AsSprite(White); } }
        public static Sprite DiscSprite { get { return AsSprite(Disc); } }
        public static Sprite StarSprite { get { return AsSprite(Star); } }
        public static Sprite BurstSprite { get { return AsSprite(BigBurst); } }
        public static Sprite SpeedLinesSprite { get { return AsSprite(SpeedLines); } }
        public static Sprite HLinesSprite { get { return AsSprite(HLines); } }
        public static Sprite HalftoneFadeSprite { get { return AsSprite(HalftoneFade); } }

        /// <summary>Hexagon badge used for upgrade icons.</summary>
        public static Sprite HexSprite
        {
            get
            {
                Texture2D t = Make("hex", 96, 96, (u, v) =>
                {
                    float x = Mathf.Abs(u - 0.5f) * 2f, y = Mathf.Abs(v - 0.5f) * 2f;
                    float d = Mathf.Max(x * 0.866f + y * 0.5f, y);
                    float alpha = 1f - Smooth(0.90f, 0.94f, d);
                    float border = Smooth(0.74f, 0.78f, d);
                    Color c = Color.Lerp(Color.white, new Color(0.06f, 0.05f, 0.1f, 1f), border);
                    c.a = alpha;
                    return c;
                });
                return AsSprite(t);
            }
        }

        public static float Hash(float n) { return Mathf.Repeat(Mathf.Sin(n * 12.9898f + 4.1414f) * 43758.5453f, 1f); }
    }

    /// <summary>Camera post-processing built in code: bloom, color grading, vignette.</summary>
    public static class PostFx
    {
        public static Volume Create(Transform parent)
        {
            var go = new GameObject("PostFx Volume");
            go.transform.SetParent(parent, false);
            var vol = go.AddComponent<Volume>();
            vol.isGlobal = true;
            vol.priority = 10f;
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            profile.name = "SC_PostFx";

            var bloom = profile.Add<Bloom>(true);
            bloom.threshold.Override(1.05f);
            bloom.intensity.Override(0.9f);
            bloom.scatter.Override(0.65f);

            var color = profile.Add<ColorAdjustments>(true);
            color.saturation.Override(18f);
            color.contrast.Override(12f);
            color.postExposure.Override(0.1f);

            var vig = profile.Add<Vignette>(true);
            vig.intensity.Override(0.24f);
            vig.smoothness.Override(0.45f);

            var tone = profile.Add<Tonemapping>(true);
            tone.mode.Override(TonemappingMode.Neutral);

            vol.sharedProfile = profile;
            return vol;
        }

        public static void EnableOn(Camera cam)
        {
            var data = cam.GetUniversalAdditionalCameraData();
            if (data != null)
            {
                data.renderPostProcessing = true;
                data.antialiasing = AntialiasingMode.FastApproximateAntialiasing;
            }
            cam.allowHDR = true;
        }
    }
}

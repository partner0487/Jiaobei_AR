using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// 用專案裡真正的筊杯模型產生 App icon：兩片一正一反（左紅漆凸面、右原木平面），
/// 從正上方渲染，再合成到朱紅漸層底與金色圓環上。
/// 選單：Jiaobei > Generate App Icon
/// </summary>
public static class JiaobeiIconMaker
{
    const string IconPath = "Assets/Jiaobei/Icon/AppIcon.png";

    static readonly Color BgCenter = new Color(0.42f, 0.07f, 0.06f);
    static readonly Color BgEdge = new Color(0.13f, 0.02f, 0.03f);
    static readonly Color Gold = new Color(0.97f, 0.77f, 0.32f);

    [MenuItem("Jiaobei/Generate App Icon")]
    static void Menu() => Debug.Log(Generate());

    public static string Generate(int size = 1024, bool setAsAppIcon = true)
    {
        var cfg = Object.FindAnyObjectByType<ThrowCup>();
        if (cfg == null) return "找不到 ThrowCup";

        Texture2D cups = RenderCups(cfg, size);
        Texture2D icon = Compose(cups, size);
        Object.DestroyImmediate(cups);

        Directory.CreateDirectory(Path.GetDirectoryName(IconPath));
        File.WriteAllBytes(IconPath, icon.EncodeToPNG());
        Object.DestroyImmediate(icon);
        AssetDatabase.ImportAsset(IconPath, ImportAssetOptions.ForceSynchronousImport);
        var imp = (TextureImporter)AssetImporter.GetAtPath(IconPath);
        imp.textureType = TextureImporterType.Default;
        imp.mipmapEnabled = false;
        imp.npotScale = TextureImporterNPOTScale.None;
        imp.maxTextureSize = 1024;
        imp.textureCompression = TextureImporterCompression.Uncompressed;
        imp.SaveAndReimport();

        if (setAsAppIcon)
        {
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(IconPath);
            PlayerSettings.SetIcons(UnityEditor.Build.NamedBuildTarget.Unknown, new[] { tex }, IconKind.Any);
            AssetDatabase.SaveAssets();
        }
        return $"已產生 {IconPath}（{size}x{size}）" + (setAsAppIcon ? "，並設為預設 App icon" : "");
    }

    /// <summary>在獨立預覽場景用正交相機從上往下拍兩片筊，背景透明。</summary>
    static Texture2D RenderCups(ThrowCup cfg, int size)
    {
        Scene scene = EditorSceneManager.NewPreviewScene();
        var rt = new RenderTexture(size, size, 24, RenderTextureFormat.ARGB32) { antiAliasing = 8 };
        Vector2 prevTilt = cfg.reachTiltJitter;
        try
        {
            var a = Spawn(cfg.rb1, scene);
            var b = Spawn(cfg.rb2, scene);
            // 用遊戲裡伸手後的姿勢（平放並排、一正一反），關掉隨機傾斜
            cfg.reachTiltJitter = Vector2.zero;
            cfg.GetDropPoses(Vector3.zero, Vector3.forward, out Pose pa, out Pose pb);
            a.transform.SetPositionAndRotation(pa.position, pa.rotation);
            b.transform.SetPositionAndRotation(pb.position, pb.rotation);
            // 兩片稍微靠近一點，構圖更緊湊
            Vector3 mid = (a.GetComponent<Renderer>().bounds.center + b.GetComponent<Renderer>().bounds.center) * 0.5f;
            a.transform.position -= mid; b.transform.position -= mid;

            Bounds bounds = a.GetComponent<Renderer>().bounds;
            bounds.Encapsulate(b.GetComponent<Renderer>().bounds);

            AddLight(scene, Quaternion.Euler(55f, -35f, 0f), 1.1f, new Color(1f, 0.96f, 0.9f));
            AddLight(scene, Quaternion.Euler(35f, 80f, 0f), 0.35f, new Color(1f, 0.9f, 0.8f));
            AddLight(scene, Quaternion.Euler(70f, 140f, 0f), 0.5f, new Color(0.9f, 0.92f, 1f));

            var camGo = new GameObject("IconCamera");
            SceneManager.MoveGameObjectToScene(camGo, scene);
            var cam = camGo.AddComponent<Camera>();
            cam.scene = scene;
            cam.orthographic = true;
            cam.orthographicSize = Mathf.Max(bounds.extents.x, bounds.extents.z) / 0.60f;
            cam.transform.SetPositionAndRotation(bounds.center + Vector3.up * 2f,
                                                 Quaternion.LookRotation(Vector3.down, Vector3.forward));
            cam.nearClipPlane = 0.01f; cam.farClipPlane = 5f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
            cam.allowHDR = false;
            cam.targetTexture = rt;
            cam.Render();

            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, size, size), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            cam.targetTexture = null;
            return tex;
        }
        finally
        {
            cfg.reachTiltJitter = prevTilt;
            EditorSceneManager.ClosePreviewScene(scene);
            rt.Release();
            Object.DestroyImmediate(rt);
        }
    }

    static GameObject Spawn(Rigidbody src, Scene scene)
    {
        var go = Object.Instantiate(src.gameObject);
        SceneManager.MoveGameObjectToScene(go, scene);
        go.transform.localScale = src.transform.lossyScale;
        return go;
    }

    static void AddLight(Scene scene, Quaternion rot, float intensity, Color color)
    {
        var go = new GameObject("IconLight");
        SceneManager.MoveGameObjectToScene(go, scene);
        go.transform.rotation = rot;
        var l = go.AddComponent<Light>();
        l.type = LightType.Directional;
        l.intensity = intensity;
        l.color = color;
        l.shadows = LightShadows.None;
    }

    /// <summary>背景：朱紅放射漸層 + 金色圓環 + 筊杯陰影，再疊上筊杯。</summary>
    static Texture2D Compose(Texture2D cups, int size)
    {
        Color[] src = cups.GetPixels();
        var alpha = new float[src.Length];
        for (int i = 0; i < src.Length; i++) alpha[i] = src[i].a;

        // 柔和陰影：模糊後往右下偏移
        float[] shadow = BoxBlur(BoxBlur(alpha, size, size / 64), size, size / 64);
        int sx = size / 90, sy = -size / 60;

        var outPx = new Color[size * size];
        float c = (size - 1) * 0.5f;
        float ringR = size * 0.415f, ringW = size * 0.016f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                int i = y * size + x;
                float dx = x - c, dy = y - c;
                float r = Mathf.Sqrt(dx * dx + dy * dy) / (size * 0.72f);
                Color col = Color.Lerp(BgCenter, BgEdge, Mathf.SmoothStep(0f, 1f, r));

                // 金色圓環（反鋸齒）
                float ringDist = Mathf.Abs(Mathf.Sqrt(dx * dx + dy * dy) - ringR);
                float ring = Mathf.Clamp01(ringW * 0.5f - ringDist + 0.5f);
                col = Color.Lerp(col, Gold, ring * 0.9f);

                int shx = x - sx, shy = y - sy;
                if (shx >= 0 && shx < size && shy >= 0 && shy < size)
                    col = Color.Lerp(col, Color.black, shadow[shy * size + shx] * 0.45f);

                Color s = src[i];
                if (s.a > 0f)
                {
                    // 相機輸出是預乘 alpha
                    Color straight = new Color(s.r / s.a, s.g / s.a, s.b / s.a);
                    col = Color.Lerp(col, Clamp(straight), s.a);
                }
                col.a = 1f;
                outPx[i] = col;
            }
        }
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.SetPixels(outPx);
        tex.Apply();
        return tex;
    }

    static Color Clamp(Color c) => new Color(Mathf.Clamp01(c.r), Mathf.Clamp01(c.g), Mathf.Clamp01(c.b), 1f);

    static float[] BoxBlur(float[] a, int size, int radius)
    {
        var tmp = new float[a.Length];
        var res = new float[a.Length];
        float norm = 1f / (radius * 2 + 1);
        for (int y = 0; y < size; y++)
        {
            float acc = 0f;
            for (int x = -radius; x <= radius; x++) acc += a[y * size + Mathf.Clamp(x, 0, size - 1)];
            for (int x = 0; x < size; x++)
            {
                tmp[y * size + x] = acc * norm;
                acc += a[y * size + Mathf.Min(x + radius + 1, size - 1)] - a[y * size + Mathf.Max(x - radius, 0)];
            }
        }
        for (int x = 0; x < size; x++)
        {
            float acc = 0f;
            for (int y = -radius; y <= radius; y++) acc += tmp[Mathf.Clamp(y, 0, size - 1) * size + x];
            for (int y = 0; y < size; y++)
            {
                res[y * size + x] = acc * norm;
                acc += tmp[Mathf.Min(y + radius + 1, size - 1) * size + x] - tmp[Mathf.Max(y - radius, 0) * size + x];
            }
        }
        return res;
    }
}

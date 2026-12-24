using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 一次性產生筊杯材質與擲筊 UI。可重複執行（會覆蓋自己產生的資產與 UI）。
/// 選單：Jiaobei > Setup Cup Materials / Build UI
/// </summary>
public static class JiaobeiSetup
{
    const string Root = "Assets/Jiaobei";
    const string TexDir = Root + "/Textures";
    const string MatDir = Root + "/Materials";
    const string MeshDir = Root + "/Meshes";
    const string UIDir = Root + "/UI";

    // ==================== 筊杯材質 ====================

    [MenuItem("Jiaobei/Setup Cup Materials")]
    public static string SetupCupMaterials()
    {
        var cup = Object.FindAnyObjectByType<ThrowCup>();
        if (cup == null) return "找不到 ThrowCup";
        EnsureDir(TexDir); EnsureDir(MatDir); EnsureDir(MeshDir);

        Texture2D grain = WriteTexture(TexDir + "/WoodGrain.png", GenerateWoodGrain(512), isSprite: false, border: Vector4.zero);

        Shader lit = Shader.Find("Universal Render Pipeline/Lit");
        Material lacquer = CreateOrLoadMaterial(MatDir + "/CupLacquer.mat", lit);
        lacquer.SetTexture("_BaseMap", grain);
        lacquer.SetTextureScale("_BaseMap", new Vector2(1f, 1f));
        lacquer.SetColor("_BaseColor", new Color(0.60f, 0.05f, 0.05f)); // 朱紅漆
        lacquer.SetFloat("_Smoothness", 0.82f);
        lacquer.SetFloat("_Metallic", 0f);
        EditorUtility.SetDirty(lacquer);

        Material wood = CreateOrLoadMaterial(MatDir + "/CupWood.mat", lit);
        wood.SetTexture("_BaseMap", grain);
        wood.SetColor("_BaseColor", new Color(0.86f, 0.62f, 0.40f)); // 原木
        wood.SetFloat("_Smoothness", 0.30f);
        wood.SetFloat("_Metallic", 0f);
        EditorUtility.SetDirty(wood);

        var sb = new System.Text.StringBuilder();
        var done = new Dictionary<Mesh, Mesh>();
        foreach (var rb in new[] { cup.rb1, cup.rb2 })
        {
            var mf = rb.GetComponent<MeshFilter>();
            var mr = rb.GetComponent<MeshRenderer>();
            Mesh src = mf.sharedMesh;
            if (src.name.StartsWith("JiaobeiCup")) src = FindSourceMesh(src);
            if (!done.TryGetValue(src, out Mesh processed))
            {
                processed = BuildCupMesh(src, cup.flatFaceLocalNormal, MeshDir + "/JiaobeiCup.asset", out int flatTris, out int otherTris);
                done[src] = processed;
                sb.AppendLine($"mesh {processed.name}: 平面 {flatTris} 三角形，凸面 {otherTris} 三角形");
            }
            Undo.RecordObject(mf, "Jiaobei cup mesh");
            mf.sharedMesh = processed;
            Undo.RecordObject(mr, "Jiaobei cup materials");
            mr.sharedMaterials = new[] { lacquer, wood };
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            PrefabUtility.RecordPrefabInstancePropertyModifications(mf);
            PrefabUtility.RecordPrefabInstancePropertyModifications(mr);
        }

        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(cup.gameObject.scene);
        EditorSceneManager.SaveScene(cup.gameObject.scene);
        sb.AppendLine("已套用朱紅漆（凸面）與原木（平面）材質並存檔場景");
        return sb.ToString();
    }

    static Mesh FindSourceMesh(Mesh current)
    {
        foreach (var o in AssetDatabase.LoadAllAssetsAtPath("Assets/擲筊.fbx"))
            if (o is Mesh m) return m;
        return current;
    }

    /// <summary>複製模型網格，依面朝向拆成兩個子網格（0 = 凸面、1 = 平面），並產生 UV。</summary>
    static Mesh BuildCupMesh(Mesh src, Vector3 flatNormal, string path, out int flatTris, out int otherTris)
    {
        Vector3[] v = src.vertices;
        Vector3[] n = src.normals;
        int[] tris = src.triangles;
        flatNormal.Normalize();

        var flat = new List<int>();
        var other = new List<int>();
        for (int i = 0; i < tris.Length; i += 3)
        {
            Vector3 a = v[tris[i]], b = v[tris[i + 1]], c = v[tris[i + 2]];
            Vector3 fn = Vector3.Cross(b - a, c - a).normalized;
            (Vector3.Dot(fn, flatNormal) > 0.9f ? flat : other).AddRange(new[] { tris[i], tris[i + 1], tris[i + 2] });
        }
        flatTris = flat.Count / 3;
        otherTris = other.Count / 3;

        // UV：沿筊杯長邊（Z）當木紋方向，用最長邊統一比例，避免拉伸
        Bounds bounds = src.bounds;
        float scale = Mathf.Max(bounds.size.x, bounds.size.z);
        var uv = new Vector2[v.Length];
        for (int i = 0; i < v.Length; i++)
            uv[i] = new Vector2((v[i].x - bounds.min.x) / scale, (v[i].z - bounds.min.z) / scale);

        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        bool isNew = mesh == null;
        if (isNew) mesh = new Mesh();
        mesh.Clear();
        mesh.name = "JiaobeiCup";
        mesh.indexFormat = src.indexFormat;
        mesh.vertices = v;
        mesh.normals = n;
        mesh.uv = uv;
        mesh.subMeshCount = 2;
        mesh.SetTriangles(other, 0);
        mesh.SetTriangles(flat, 1);
        mesh.RecalculateTangents();
        mesh.RecalculateBounds();
        if (isNew) AssetDatabase.CreateAsset(mesh, path);
        else EditorUtility.SetDirty(mesh);
        return mesh;
    }

    /// <summary>沿 V 方向延伸的木紋（灰階，給材質顏色相乘）。</summary>
    static Texture2D GenerateWoodGrain(int size)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, true);
        var px = new Color[size * size];
        for (int y = 0; y < size; y++)
        {
            float fy = (float)y / size;
            for (int x = 0; x < size; x++)
            {
                float fx = (float)x / size;
                // 用低頻雜訊扭曲年輪位置，再加細紋
                float warp = (Mathf.PerlinNoise(fx * 3f, fy * 1.2f) - 0.5f) * 0.25f;
                float rings = Mathf.Sin((fx + warp) * Mathf.PI * 2f * 9f) * 0.5f + 0.5f;
                rings = Mathf.Pow(rings, 3f);
                float fine = Mathf.PerlinNoise(fx * 90f, fy * 6f);
                float v = 0.82f + 0.14f * (1f - rings) + 0.06f * (fine - 0.5f);
                v = Mathf.Clamp01(v);
                px[y * size + x] = new Color(v, v * 0.97f, v * 0.94f, 1f);
            }
        }
        tex.SetPixels(px);
        tex.Apply();
        return tex;
    }

    static Material CreateOrLoadMaterial(string path, Shader shader)
    {
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(shader);
            AssetDatabase.CreateAsset(mat, path);
        }
        else if (mat.shader != shader) mat.shader = shader;
        return mat;
    }

    // ==================== UI ====================

    static readonly Color Red = new Color(0.69f, 0.09f, 0.09f);
    static readonly Color RedDark = new Color(0.45f, 0.04f, 0.04f);
    static readonly Color Gold = new Color(0.96f, 0.76f, 0.30f);
    static readonly Color Panel = new Color(0.10f, 0.05f, 0.05f, 0.82f);
    static readonly Color Cream = new Color(1f, 0.96f, 0.88f);

    [MenuItem("Jiaobei/Build UI")]
    public static string BuildUI()
    {
        var cup = Object.FindAnyObjectByType<ThrowCup>();
        var oldThrow = GameObject.Find("ThrowButton");
        var oldReset = GameObject.Find("ResetButton");
        if (cup == null || oldThrow == null || oldReset == null) return "找不到 ThrowCup / ThrowButton / ResetButton";
        Canvas canvas = oldThrow.GetComponentInParent<Canvas>().rootCanvas;
        TMP_FontAsset font = oldThrow.GetComponentInChildren<TMP_Text>(true).font;

        EnsureDir(UIDir);
        Sprite circle = (Sprite)AssetDatabase.LoadAssetAtPath<Sprite>(
            WriteSpritePath(UIDir + "/Circle.png", GenerateRoundedRect(256, 128), Vector4.zero));
        Sprite rounded = (Sprite)AssetDatabase.LoadAssetAtPath<Sprite>(
            WriteSpritePath(UIDir + "/Rounded.png", GenerateRoundedRect(128, 40), new Vector4(48, 48, 48, 48)));
        Sprite ring = (Sprite)AssetDatabase.LoadAssetAtPath<Sprite>(
            WriteSpritePath(UIDir + "/RoundedRing.png", GenerateRoundedRect(128, 40, stroke: 4f), new Vector4(48, 48, 48, 48)));

        // Canvas 改成直式手機比例
        var scaler = canvas.GetComponent<CanvasScaler>();
        Undo.RecordObject(scaler, "Jiaobei UI");
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1080, 1920);
        scaler.matchWidthOrHeight = 0.5f;

        // 舊的執行時結果面板（如果有）與上次產生的 UI
        DestroyIfExists(canvas.transform, "ResultPanel");
        var existingSafe = canvas.transform.Find("SafeArea");

        // 先把按鈕移出來，避免跟著舊 SafeArea 一起被刪
        oldThrow.transform.SetParent(canvas.transform, false);
        oldReset.transform.SetParent(canvas.transform, false);
        if (existingSafe != null) Undo.DestroyObjectImmediate(existingSafe.gameObject);

        var safe = NewUI("SafeArea", canvas.transform);
        Stretch(safe);
        safe.gameObject.AddComponent<SafeAreaFitter>();

        // ---- 頂部狀態提示 ----
        var pill = NewUI("StatusPill", safe);
        Anchor(pill, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -40f), new Vector2(860f, 110f));
        pill.pivot = new Vector2(0.5f, 1f);
        AddImage(pill, rounded, Panel, sliced: true);
        var pillGroup = pill.gameObject.AddComponent<CanvasGroup>();
        pillGroup.blocksRaycasts = false;
        var statusText = AddText(NewUI("StatusText", pill), font, "鏡頭朝向地面，左右慢慢移動手機", 40f, Cream, FontStyles.Normal);
        Stretch(statusText.rectTransform, new Vector2(32f, 8f));

        // ---- 結果卡 ----
        var card = NewUI("ResultCard", safe);
        Anchor(card, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -40f), new Vector2(900f, 340f));
        card.pivot = new Vector2(0.5f, 1f);
        AddImage(card, rounded, Panel, sliced: true);
        var cardGroup = card.gameObject.AddComponent<CanvasGroup>();
        cardGroup.blocksRaycasts = false;
        // 金色細框（用描邊圖，不用 Outline 效果：Outline 會在半透明底下疊出整片金色）
        var border = NewUI("Border", card);
        Stretch(border);
        AddImage(border, ring, new Color(Gold.r, Gold.g, Gold.b, 0.85f), sliced: true);

        var title = AddText(NewUI("Title", card), font, "聖筊", 150f, Gold, FontStyles.Bold);
        Anchor(title.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -30f), new Vector2(-40f, 190f));
        title.rectTransform.pivot = new Vector2(0.5f, 1f);
        title.characterSpacing = 20f;

        var subtitle = AddText(NewUI("Subtitle", card), font, "一平一凸・神明應允", 46f, Cream, FontStyles.Normal);
        Anchor(subtitle.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -230f), new Vector2(-60f, 80f));
        subtitle.rectTransform.pivot = new Vector2(0.5f, 1f);


        // ---- 底部按鈕 ----
        var bottom = NewUI("BottomBar", safe);
        Anchor(bottom, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 0f), new Vector2(0f, 460f));
        bottom.pivot = new Vector2(0.5f, 0f);

        var throwBtn = StyleRoundButton(oldThrow, bottom, circle, font);
        var resetBtn = StylePillButton(oldReset, bottom, rounded, font);
        var relocateBtn = CreateRelocateButton(bottom, rounded, font);

        // 清掉按鈕原本在場景裡綁的 OnClick（改由 JiaobeiUI 綁，避免呼叫兩次）
        ClearPersistent(throwBtn);
        ClearPersistent(resetBtn);

        // ---- 控制器 ----
        var ui = canvas.GetComponent<JiaobeiUI>();
        if (ui == null) ui = Undo.AddComponent<JiaobeiUI>(canvas.gameObject);
        ui.cup = cup;
        ui.throwButton = throwBtn;
        ui.resetButton = resetBtn;
        ui.relocateButton = relocateBtn;
        ui.statusPill = pillGroup;
        ui.statusText = statusText;
        ui.resultCard = cardGroup;
        ui.resultTitle = title;
        ui.resultSubtitle = subtitle;
        EditorUtility.SetDirty(ui);

        EditorSceneManager.MarkSceneDirty(canvas.gameObject.scene);
        EditorSceneManager.SaveScene(canvas.gameObject.scene);
        return "UI 已建立並存檔場景";
    }

    /// <summary>擲筊按鈕右邊的小按鈕：重新找地面。</summary>
    static Button CreateRelocateButton(RectTransform parent, Sprite rounded, TMP_FontAsset font)
    {
        var rt = NewUI("RelocateButton", parent);
        Anchor(rt, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-40f, 185f), new Vector2(270f, 110f));
        rt.pivot = new Vector2(1f, 0f);
        var img = AddImage(rt, rounded, Panel, sliced: true);
        img.raycastTarget = true;
        var label = AddText(NewUI("Label", rt), font, "重新定位", 42f, Cream, FontStyles.Normal);
        Stretch(label.rectTransform);
        var btn = rt.gameObject.AddComponent<Button>();
        btn.targetGraphic = img;
        return btn;
    }

    // ==================== 地面 ====================

    /// <summary>建立 FloorFinder、特徵點管理員與影子材質，並拿掉平面的白點與遮擋層。</summary>
    [MenuItem("Jiaobei/Setup Floor Finder")]
    public static string SetupFloor()
    {
        var cup = Object.FindAnyObjectByType<ThrowCup>();
        var planes = Object.FindAnyObjectByType<UnityEngine.XR.ARFoundation.ARPlaneManager>();
        if (cup == null || planes == null) return "找不到 ThrowCup / ARPlaneManager";

        // 不指定 prefab：平面只當資料用，不畫白點，也不會有遮住筊杯的遮擋層和會變動的碰撞體
        Undo.RecordObject(planes, "Jiaobei floor");
        planes.planePrefab = null;
        planes.requestedDetectionMode = UnityEngine.XR.ARSubsystems.PlaneDetectionMode.Horizontal;
        PrefabUtility.RecordPrefabInstancePropertyModifications(planes);

        var points = planes.GetComponent<UnityEngine.XR.ARFoundation.ARPointCloudManager>();
        if (points == null) points = Undo.AddComponent<UnityEngine.XR.ARFoundation.ARPointCloudManager>(planes.gameObject);

        EnsureDir(MatDir);
        Material shadow = CreateOrLoadMaterial(MatDir + "/ShadowOnly.mat", Shader.Find("Jiaobei/Shadow Only"));

        var finder = Object.FindAnyObjectByType<FloorFinder>();
        if (finder == null)
        {
            var go = new GameObject("FloorFinder");
            Undo.RegisterCreatedObjectUndo(go, "Jiaobei floor");
            finder = go.AddComponent<FloorFinder>();
        }
        finder.cam = cup.cam.GetComponent<Camera>();
        finder.session = Object.FindAnyObjectByType<UnityEngine.XR.ARFoundation.ARSession>();
        finder.planeManager = planes;
        finder.pointCloudManager = points;
        finder.raycastManager = Object.FindAnyObjectByType<UnityEngine.XR.ARFoundation.ARRaycastManager>();
        finder.shadowMaterial = shadow;
        cup.floorFinder = finder;
        EditorUtility.SetDirty(finder);
        EditorUtility.SetDirty(cup);

        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(cup.gameObject.scene);
        EditorSceneManager.SaveScene(cup.gameObject.scene);
        return "FloorFinder 已建立並存檔場景";
    }

    static Button StyleRoundButton(GameObject go, RectTransform parent, Sprite circle, TMP_FontAsset font)
    {
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        Anchor(rt, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 90f), new Vector2(300f, 300f));
        rt.pivot = new Vector2(0.5f, 0f);

        // 外圈：金色
        var ring = go.GetComponent<Image>();
        ring.sprite = circle; ring.type = Image.Type.Simple; ring.color = Gold; ring.preserveAspect = true;

        // 內圈：朱紅（按鈕狀態顏色作用在這層）
        var face = FindOrCreate(rt, "Face");
        Stretch(face, new Vector2(14f, 14f));
        var faceImg = face.GetComponent<Image>();
        if (faceImg == null) faceImg = face.gameObject.AddComponent<Image>(); // Unity 物件不能用 ??
        faceImg.sprite = circle; faceImg.color = Color.white; faceImg.preserveAspect = true;
        faceImg.raycastTarget = false;

        var label = go.GetComponentInChildren<TextMeshProUGUI>(true);
        label.transform.SetParent(face, false);
        label.transform.SetAsLastSibling();
        Stretch(label.rectTransform);
        StyleText(label, font, "擲筊", 88f, Cream, FontStyles.Bold);
        label.characterSpacing = 12f;

        var btn = go.GetComponent<Button>();
        btn.targetGraphic = faceImg;
        var colors = btn.colors;
        colors.normalColor = Red;
        colors.highlightedColor = new Color(0.78f, 0.13f, 0.12f);
        colors.pressedColor = RedDark;
        colors.selectedColor = Red;
        colors.disabledColor = new Color(0.35f, 0.30f, 0.30f, 0.85f);
        colors.colorMultiplier = 1f;
        colors.fadeDuration = 0.08f;
        btn.colors = colors;
        return btn;
    }

    static Button StylePillButton(GameObject go, RectTransform parent, Sprite rounded, TMP_FontAsset font)
    {
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        Anchor(rt, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 140f), new Vector2(560f, 150f));
        rt.pivot = new Vector2(0.5f, 0f);

        var img = go.GetComponent<Image>();
        img.sprite = rounded; img.type = Image.Type.Sliced; img.color = Color.white;

        var label = go.GetComponentInChildren<TextMeshProUGUI>(true);
        Stretch(label.rectTransform);
        StyleText(label, font, "再擲一次", 56f, RedDark, FontStyles.Bold);

        var btn = go.GetComponent<Button>();
        btn.targetGraphic = img;
        var colors = btn.colors;
        colors.normalColor = Gold;
        colors.highlightedColor = new Color(1f, 0.83f, 0.42f);
        colors.pressedColor = new Color(0.80f, 0.60f, 0.20f);
        colors.selectedColor = Gold;
        colors.colorMultiplier = 1f;
        colors.fadeDuration = 0.08f;
        btn.colors = colors;
        return btn;
    }

    static void ClearPersistent(Button btn)
    {
        for (int i = btn.onClick.GetPersistentEventCount() - 1; i >= 0; i--)
            UnityEventTools.RemovePersistentListener(btn.onClick, i);
    }

    // ==================== helpers ====================

    static RectTransform NewUI(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        Undo.RegisterCreatedObjectUndo(go, "Jiaobei UI");
        go.layer = LayerMask.NameToLayer("UI");
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        return rt;
    }

    static RectTransform FindOrCreate(Transform parent, string name)
    {
        var t = parent.Find(name);
        return t != null ? (RectTransform)t : NewUI(name, parent);
    }

    static void DestroyIfExists(Transform parent, string name)
    {
        var t = parent.Find(name);
        if (t != null) Undo.DestroyObjectImmediate(t.gameObject);
    }

    static void Stretch(RectTransform rt, Vector2 padding = default)
    {
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.offsetMin = padding; rt.offsetMax = -padding;
    }

    static void Anchor(RectTransform rt, Vector2 min, Vector2 max, Vector2 pos, Vector2 size)
    {
        rt.anchorMin = min; rt.anchorMax = max;
        rt.anchoredPosition = pos; rt.sizeDelta = size;
    }

    static Image AddImage(RectTransform rt, Sprite sprite, Color color, bool sliced)
    {
        var img = rt.gameObject.AddComponent<Image>();
        img.sprite = sprite; img.color = color;
        img.type = sliced ? Image.Type.Sliced : Image.Type.Simple;
        img.raycastTarget = false;
        return img;
    }

    static TextMeshProUGUI AddText(RectTransform rt, TMP_FontAsset font, string text, float size, Color color, FontStyles style)
    {
        var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
        StyleText(t, font, text, size, color, style);
        return t;
    }

    static void StyleText(TextMeshProUGUI t, TMP_FontAsset font, string text, float size, Color color, FontStyles style)
    {
        t.font = font;
        t.text = text;
        t.fontSize = size;
        t.enableAutoSizing = false;
        t.color = color;
        t.fontStyle = style;
        t.alignment = TextAlignmentOptions.Center;
        t.raycastTarget = false;
        EditorUtility.SetDirty(t);
    }

    /// <param name="stroke">大於 0 時只畫外框（寬度 px）</param>
    static Texture2D GenerateRoundedRect(int size, float radius, float stroke = 0f)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        var px = new Color[size * size];
        float half = size / 2f;
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                // 圓角矩形的 SDF，邊緣做 1px 反鋸齒
                float dx = Mathf.Max(Mathf.Abs(x + 0.5f - half) - (half - radius), 0f);
                float dy = Mathf.Max(Mathf.Abs(y + 0.5f - half) - (half - radius), 0f);
                float d = Mathf.Sqrt(dx * dx + dy * dy) - radius;
                float a = Mathf.Clamp01(0.5f - d);
                if (stroke > 0f) a *= Mathf.Clamp01(d + stroke + 0.5f); // 挖空內部
                px[y * size + x] = new Color(1f, 1f, 1f, a);
            }
        tex.SetPixels(px);
        tex.Apply();
        return tex;
    }

    static string WriteSpritePath(string path, Texture2D tex, Vector4 border)
    {
        WriteTexture(path, tex, isSprite: true, border: border);
        return path;
    }

    static Texture2D WriteTexture(string path, Texture2D tex, bool isSprite, Vector4 border)
    {
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
        var imp = (TextureImporter)AssetImporter.GetAtPath(path);
        if (isSprite)
        {
            imp.textureType = TextureImporterType.Sprite;
            imp.spriteImportMode = SpriteImportMode.Single;
            imp.spriteBorder = border;
            imp.alphaIsTransparency = true;
            imp.mipmapEnabled = false;
        }
        else
        {
            imp.textureType = TextureImporterType.Default;
            imp.wrapMode = TextureWrapMode.Repeat;
            imp.mipmapEnabled = true;
            imp.sRGBTexture = true;
        }
        imp.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    static void EnsureDir(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureDir(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }
}

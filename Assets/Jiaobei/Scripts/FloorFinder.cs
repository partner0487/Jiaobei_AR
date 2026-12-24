using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

public enum FloorStatus
{
    Searching, // 還在找
    Estimated, // 找太久，先用估計高度讓人擲，背景繼續找
    Locked     // 找到了，高度固定，停止偵測
}

/// <summary>
/// 找地面高度，找到一次就鎖定。
/// 同時看 AR 平面與特徵點，誰先給出穩定的高度就用誰；鎖定後關掉偵測，
/// 平面之後怎麼擴張、合併都不會影響已經落地的筊杯。
/// </summary>
public class FloorFinder : MonoBehaviour
{
    [Header("References（留空會自動尋找）")]
    public Camera cam;
    public ARSession session;
    public ARPlaneManager planeManager;
    public ARPointCloudManager pointCloudManager;
    public ARRaycastManager raycastManager;

    [Header("估計高度")]
    [Tooltip("開始追蹤後幾秒還找不到地面，就先用估計高度")]
    public float estimateAfterSeconds = 3f;
    [Tooltip("估計高度：假設地面在手機下方多少公尺")]
    public float estimatedDepth = 1.2f;

    [Header("判定")]
    [Tooltip("地面要在手機下方多少公尺的範圍內才合理")]
    public Vector2 depthRange = new Vector2(0.2f, 2.2f);
    [Tooltip("只採用這個距離（公尺）內的特徵點，遠的點誤差大")]
    public float maxPointDistance = 4f;
    [Tooltip("連續幾次取樣高度都差不多才鎖定（平面）")]
    public int planeStableSamples = 4;
    [Tooltip("連續幾次取樣高度都差不多才鎖定（特徵點）")]
    public int pointStableSamples = 5;
    [Tooltip("「差不多」是差幾公尺以內")]
    public float stableTolerance = 0.02f;
    [Tooltip("取樣間隔（秒）")]
    public float sampleInterval = 0.1f;

    [Header("影子")]
    [Tooltip("只顯示影子的材質")]
    public Material shadowMaterial;
    [Tooltip("影子地板邊長（公尺）")]
    public float shadowSize = 6f;

    public FloorStatus Status { get; private set; } = FloorStatus.Searching;
    /// <summary>狀態或追蹤情況改變時通知 UI</summary>
    public event System.Action OnChanged;
    /// <summary>目前能不能知道手機的位置與方向（鏡頭被遮住、太暗時會是 false）</summary>
    public bool IsTracking { get; private set; }
    /// <summary>從開始追蹤到鎖定花了幾秒（除錯、實機調整用）</summary>
    public float LockSeconds { get; private set; }
    /// <summary>用哪種資料鎖定的（除錯、實機調整用）</summary>
    public string LockSource { get; private set; } = "";

    /// <summary>可以擲了嗎：找到地面或已改用估計高度，而且手機追蹤正常。</summary>
    public bool IsReady => Status != FloorStatus.Searching && IsTracking;

    /// <summary>地面高度。還沒鎖定時是估計值，會跟著手機高度走。</summary>
    public float FloorY => Status == FloorStatus.Locked ? lockedY : cam.transform.position.y - estimatedDepth;

    readonly FloorHeightEstimator estimator = new FloorHeightEstimator();
    readonly List<ARRaycastHit> hits = new List<ARRaycastHit>();
    readonly List<float> planeHeights = new List<float>();

    struct Stable { public float reference; public int count; }
    Stable planeStable, pointStable;

    float lockedY, searchTime, nextSample, lostTime, implausibleTime;
    Transform shadowFloor;

    // 畫面上取樣平面的位置（viewport 座標）：筊會落在畫面中間偏下
    static readonly float[] GridX = { 0.3f, 0.5f, 0.7f };
    static readonly float[] GridY = { 0.3f, 0.45f, 0.6f };

    void Awake()
    {
        if (session == null) session = FindAnyObjectByType<ARSession>();
        if (planeManager == null) planeManager = FindAnyObjectByType<ARPlaneManager>();
        if (pointCloudManager == null) pointCloudManager = FindAnyObjectByType<ARPointCloudManager>();
        if (raycastManager == null) raycastManager = FindAnyObjectByType<ARRaycastManager>();
        if (cam == null) cam = Camera.main;
    }

    void Update()
    {
        UpdateTracking();
        if (!IsTracking) return;

        if (Status == FloorStatus.Locked)
        {
            CheckPlausible();
            return;
        }

        searchTime += Time.deltaTime;
        if (Time.time >= nextSample)
        {
            nextSample = Time.time + sampleInterval;
            Sample();
        }
        if (Status == FloorStatus.Searching && searchTime >= estimateAfterSeconds)
            SetStatus(FloorStatus.Estimated);
    }

    void UpdateTracking()
    {
        // 短暫的追蹤中斷（< 0.5 秒）不算，避免按鈕閃爍
        bool now = ARSession.state == ARSessionState.SessionTracking;
        lostTime = now ? 0f : lostTime + Time.deltaTime;
        bool tracking = now || (IsTracking && lostTime < 0.5f);
        if (tracking == IsTracking) return;
        IsTracking = tracking;
        OnChanged?.Invoke();
    }

    void Sample()
    {
        if (TrySamplePlane(out float planeY))
        {
            if (Accumulate(ref planeStable, planeY) >= planeStableSamples) { Lock(planeY, "plane"); return; }
        }
        else planeStable.count = 0;

        SamplePoints();
        if (estimator.TryEstimate(Time.time, out float pointY) && IsPlausible(pointY))
        {
            if (Accumulate(ref pointStable, pointY) >= pointStableSamples) Lock(pointY, "points");
        }
        else pointStable.count = 0;
    }

    /// <summary>高度和這一輪的基準差不多就累加，差太多就以新的高度重新開始。</summary>
    int Accumulate(ref Stable s, float y)
    {
        if (s.count > 0 && Mathf.Abs(y - s.reference) <= stableTolerance) s.count++;
        else { s.reference = y; s.count = 1; }
        return s.count;
    }

    bool TrySamplePlane(out float y)
    {
        y = 0f;
        if (raycastManager == null || raycastManager.subsystem == null) return false;
        planeHeights.Clear();
        foreach (float vx in GridX)
            foreach (float vy in GridY)
            {
                Vector2 screen = cam.ViewportToScreenPoint(new Vector3(vx, vy, 0f));
                if (!raycastManager.Raycast(screen, hits, TrackableType.PlaneWithinPolygon)) continue;
                foreach (var hit in hits) // 由近到遠，取第一個朝上的
                {
                    if (hit.pose.up.y < 0.9f || !IsPlausible(hit.pose.position.y)) continue;
                    planeHeights.Add(hit.pose.position.y);
                    break;
                }
            }
        if (planeHeights.Count == 0) return false;
        planeHeights.Sort();
        y = planeHeights[planeHeights.Count / 2];
        return true;
    }

    void SamplePoints()
    {
        if (pointCloudManager == null) return;
        foreach (var cloud in pointCloudManager.trackables)
        {
            if (!cloud.positions.HasValue || !cloud.identifiers.HasValue) continue;
            var positions = cloud.positions.Value;
            var ids = cloud.identifiers.Value;
            int n = Mathf.Min(positions.Length, ids.Length);
            for (int i = 0; i < n; i++)
            {
                Vector3 world = cloud.transform.TransformPoint(positions[i]);
                if (!IsPlausible(world.y)) continue;
                Vector3 v = cam.WorldToViewportPoint(world);
                if (v.z <= 0f || v.z > maxPointDistance) continue;
                if (v.x < 0.1f || v.x > 0.9f || v.y < 0.05f || v.y > 0.85f) continue;
                estimator.Add(ids[i], world, Time.time);
            }
        }
    }

    bool IsPlausible(float y)
    {
        float depth = cam.transform.position.y - y;
        return depth >= depthRange.x && depth <= depthRange.y;
    }

    void Lock(float y, string source)
    {
        lockedY = y;
        LockSeconds = searchTime;
        LockSource = source;
        implausibleTime = 0f;
        SetDetection(false);
        SetStatus(FloorStatus.Locked);
        Debug.Log($"[FloorFinder] 鎖定地面 y={y:F3}（{source}，{LockSeconds:F1} 秒，特徵點 {estimator.Count}）");
    }

    /// <summary>鎖定後手機跑到地面以下或離地太高，代表高度已經不對（例如 AR 座標整個跳掉），自動重找。</summary>
    void CheckPlausible()
    {
        float depth = cam.transform.position.y - lockedY;
        implausibleTime = depth < 0.05f || depth > depthRange.y + 0.8f ? implausibleTime + Time.deltaTime : 0f;
        if (implausibleTime > 1f) BeginSearch();
    }

    /// <summary>
    /// 使用者按「重新定位」。整個 AR session 重來：
    /// 不清掉的話，從地板換到桌面時會馬上又打到桌子底下的舊地板平面。
    /// </summary>
    public void Rescan()
    {
        if (session != null) session.Reset();
        BeginSearch();
    }

    void BeginSearch()
    {
        estimator.Clear();
        planeStable = pointStable = default;
        searchTime = implausibleTime = 0f;
        SetDetection(true);
        if (Status == FloorStatus.Searching) OnChanged?.Invoke();
        else SetStatus(FloorStatus.Searching);
    }

    void SetDetection(bool on)
    {
        if (planeManager != null) planeManager.enabled = on;
        if (pointCloudManager != null) pointCloudManager.enabled = on;
    }

    void SetStatus(FloorStatus status)
    {
        if (Status == status) return;
        Status = status;
        OnChanged?.Invoke();
    }

    // ---------- 影子 ----------

    /// <summary>在落點放一塊只看得到影子的地板。</summary>
    public void ShowShadow(Vector3 at, float floorY)
    {
        if (shadowMaterial == null) return;
        if (shadowFloor == null)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = "ShadowFloor";
            Destroy(go.GetComponent<Collider>()); // 碰撞由 ThrowCup 的隱形地板負責
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = shadowMaterial;
            r.shadowCastingMode = ShadowCastingMode.Off;
            shadowFloor = go.transform;
        }
        shadowFloor.SetPositionAndRotation(new Vector3(at.x, floorY, at.z), Quaternion.Euler(90f, 0f, 0f));
        shadowFloor.localScale = Vector3.one * shadowSize;
        shadowFloor.gameObject.SetActive(true);
    }

    public void HideShadow()
    {
        if (shadowFloor != null) shadowFloor.gameObject.SetActive(false);
    }
}

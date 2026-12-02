using System.Collections;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

public enum JiaobeiResult
{
    None,
    Sheng,   // 聖筊：一平一凸
    Xiao,    // 笑筊：兩平面朝上
    Yin,     // 陰筊：兩凸面朝上
    Standing,   // 立筊：筊杯立著，需重擲
    OutOfBounds // 筊杯掉出去了，需重擲
}

public enum ThrowState
{
    Scanning, // 還沒偵測到水平面
    Ready,    // 筊杯在手上，可以擲
    Flying,   // 擲出去了，等筊杯停下
    Result    // 已有結果，等使用者收筊
}

public class ThrowCup : MonoBehaviour
{
    public Rigidbody rb1;
    public Rigidbody rb2;
    public Transform cam;

    [Header("Hold（雙手捧筊：兩片平放在掌心，左右並排、凹側相對、一正一反）")]
    [Tooltip("關掉就用場景裡擺好的位置")]
    public bool useHoldPose = true;
    [Tooltip("兩筊中心在相機座標的位置（右、上、前，公尺）")]
    public Vector3 holdOffset = new Vector3(0f, -0.06f, 0.42f);
    [Tooltip("兩片之間的縫隙（公尺）")]
    public float holdGap = 0.01f;
    [Tooltip("掌心朝鏡頭傾斜的角度（度），讓捧著時看得到筊面")]
    public float holdFaceTilt = 45f;
    [Tooltip("哪一片平面朝上（0 = 左手、1 = 右手），另一片凸面朝上")]
    [Range(0, 1)] public int flatUpCupIndex = 1;

    [Header("Reach（按下擲筊後，雙手捧筊往鏡頭正前方伸出去）")]
    [Tooltip("關掉就在手上（相機前方）直接鬆手")]
    public bool reachOverTarget = true;
    [Tooltip("沿鏡頭正前方伸出去的距離（公尺），鬆手點會在畫面中央")]
    public float reachDistance = 0.85f;
    [Tooltip("鬆手點離地面的高度限制（公尺）：看太平時往下壓、太低時往上抬")]
    public Vector2 releaseHeightRange = new Vector2(0.4f, 1.0f);
    [Tooltip("伸手的時間（秒）")]
    public float reachDuration = 0.5f;
    [Tooltip("伸手時雙手隨機傾斜的角度（度）：前後俯仰與左右翻轉，兩片一起轉、不會互相卡住")]
    public Vector2 reachTiltJitter = new Vector2(8f, 8f);
    [Tooltip("偵測不到地面時，假設地面在相機下方多少公尺")]
    public float fallbackFloorDepth = 1.2f;

    [Header("Floor（接住筊杯的隱形地板）")]
    [Tooltip("AR 剛偵測到的平面常常只有一小塊，筊落在範圍外會直接穿下去。擲筊時在地面高度放一塊看不見的大地板接住。")]
    public bool useFloorCatcher = true;
    [Tooltip("隱形地板邊長（公尺）")]
    public float floorCatcherSize = 20f;

    [Header("Release（自然鬆手，速度單位 m/s、rad/s，與質量無關）")]
    [Tooltip("鬆手時順勢往前的速度")]
    public Vector2 dropForwardSpeed = new Vector2(0.1f, 0.3f);
    [Tooltip("鬆手時微微上抬的速度")]
    public Vector2 dropUpSpeed = new Vector2(0f, 0.1f);
    [Tooltip("雙手張開時兩筊各自往凸面方向分開的速度")]
    public Vector2 separationSpeed = new Vector2(0.05f, 0.2f);
    [Tooltip("左右隨機偏移速度")]
    public float dropSideJitter = 0.08f;
    [Tooltip("離手時自然翻滾的轉速範圍（繞筊杯長軸 / 短軸）")]
    public Vector2 tumbleSpinRange = new Vector2(4f, 12f);
    [Tooltip("水平旋轉（不會翻面）的隨機轉速")]
    public float yawSpinJitter = 1.5f;
    [Tooltip("兩筊離手的時間差（秒），雙手不會完全同步")]
    public Vector2 releaseDelayRange = new Vector2(0f, 0.03f);
    // Rigidbody 預設 maxAngularVelocity = 7 rad/s，會把轉速截斷
    public float maxAngularVelocity = 50f;

    [Header("Physics")]
    [Tooltip("額外重心偏移（本地座標）。0 = 由碰撞形狀自然計算，結果才會公平")]
    public Vector3 extraCenterOfMassOffset = Vector3.zero;
    public float cupMass = 0.05f;
    public float linearDamping = 0.05f;
    [Tooltip("模擬木頭在地上滾動摩擦，讓搖晃自然停下")]
    public float angularDamping = 0.3f;
    public float dynamicFriction = 0.6f;
    public float staticFriction = 0.7f;
    [Range(0f, 1f)] public float bounciness = 0.25f;
    [Tooltip("低於這個撞擊速度就不反彈（Unity 預設 2 m/s，太高會讓筊直接黏地）")]
    public float bounceThreshold = 0.3f;
    [Tooltip("小物件需要較小的接觸距離（Unity 預設 0.01 m，筊只有約 2 cm 厚）")]
    public float contactOffset = 0.002f;
    [Tooltip("物理更新頻率（Hz），小又快的物件需要較高頻率")]
    public int physicsRate = 120;

    [Header("AR Plane")]
    [Tooltip("偵測到水平面之前，不能擲筊")]
    public bool requirePlaneBeforeThrow = true;
    [Tooltip("留空會自動在場景中尋找")]
    public ARPlaneManager planeManager;

    [Header("Result")]
    [Tooltip("筊杯平面的法向量（模型本地座標）。此模型平面在 y=0、朝 -Y")]
    public Vector3 flatFaceLocalNormal = Vector3.down;
    [Tooltip("平面法向量與世界 up 的夾角 cos 值，低於此值視為立筊")]
    [Range(0f, 1f)] public float faceUpThreshold = 0.5f;
    public float minSettleDelay = 0.5f;
    public float settleDuration = 0.4f;
    public float maxWaitTime = 8f;
    [Tooltip("筊杯低於擲出時相機高度多少公尺，視為掉出去")]
    public float fallDistance = 5f;

    public JiaobeiResult LastResult { get; private set; } = JiaobeiResult.None;
    public ThrowState State { get; private set; } = ThrowState.Scanning;
    public event System.Action<JiaobeiResult> OnResult;
    public event System.Action<ThrowState> OnStateChanged;

    bool isThrown = false;
    PhysicsMaterial cupMaterial;

    // 初始位置（Awake 時從場景讀取，不再寫死）
    Vector3 rootLocalPos;
    Quaternion rootLocalRot;
    Pose cupPose1, cupPose2;
    Vector3 cupScale1, cupScale2;

    void Awake()
    {
        rootLocalPos = transform.localPosition;
        rootLocalRot = transform.localRotation;

        cupPose1 = new Pose(rb1.transform.localPosition, rb1.transform.localRotation);
        cupPose2 = new Pose(rb2.transform.localPosition, rb2.transform.localRotation);
        cupScale1 = rb1.transform.localScale;
        cupScale2 = rb2.transform.localScale;

        if (planeManager == null)
            planeManager = FindAnyObjectByType<ARPlaneManager>();
        foreach (var rb in new[] { rb1, rb2 })
            if (rb.GetComponent<CupImpactSound>() == null) rb.gameObject.AddComponent<CupImpactSound>();
        if (useHoldPose)
            PlaceInHands();
    }

    /// <summary>雙手捧筊的姿勢（相機座標）：掌心朝鏡頭微傾。index 0 = 左手，1 = 右手。</summary>
    public Pose GetHoldPose(int index, Rigidbody rb, Vector3 lossyScale)
    {
        return PairPose(index, rb, lossyScale, Quaternion.identity, holdOffset, holdFaceTilt);
    }

    /// <summary>
    /// 兩片平放、左右並排的姿勢。frame 決定「前方 / 上方」，faceTilt 讓整組往鏡頭傾斜。
    /// 每片的長軸朝前、彎月凹側朝向另一片；flatUpCupIndex 那片平面朝上，另一片凸面朝上。
    /// </summary>
    Pose PairPose(int index, Rigidbody rb, Vector3 lossyScale, Quaternion frame, Vector3 center, float faceTilt)
    {
        bool left = index == 0;
        bool flatUp = index == flatUpCupIndex;
        Quaternion tilt = Quaternion.Euler(-faceTilt, 0f, 0f);
        Vector3 up = tilt * Vector3.up;        // 掌心朝向
        Vector3 fwd = tilt * Vector3.forward;  // 指尖方向（長軸）
        Vector3 right = tilt * Vector3.right;

        // 本模型平面朝本地 -Y、彎月外弧在本地 +X。LookRotation 讓本地 X = up × forward。
        // 凸面朝上：本地 +Y → up；平面朝上：本地 +Y → -up，同時長軸反向，外弧才維持在同一側。
        Vector3 n = flatFaceLocalNormal.normalized;
        Vector3 convexUp = n.y < 0f ? up : -up;
        Vector3 localY = flatUp ? -convexUp : convexUp;
        // 右手那片外弧朝右、左手那片外弧朝左 → 兩片凹側相對
        bool outerRight = !left;
        // 本地 X = cross(localY, localZ)；依需要的外弧方向選長軸正反
        Vector3 localZ = Vector3.Dot(Vector3.Cross(localY, fwd), right) > 0f == outerRight ? fwd : -fwd;
        Quaternion rot = frame * Quaternion.LookRotation(localZ, localY);

        // 以模型包圍盒中心對位（模型原點在角落）
        Bounds b = rb.GetComponent<MeshFilter>().sharedMesh.bounds;
        float halfSpacing = (b.size.x * lossyScale.x + holdGap) * 0.5f;
        Vector3 cupCenter = center + frame * right * (left ? -halfSpacing : halfSpacing);
        Vector3 pos = cupCenter - rot * Vector3.Scale(lossyScale, b.center);
        return new Pose(pos, rot);
    }

    /// <summary>把兩片筊放回手上（相機前方）。編輯器裡也能用右鍵選單預覽。</summary>
    [ContextMenu("Place Cups In Hands")]
    public void PlaceInHands()
    {
        if (cam == null || rb1 == null || rb2 == null) return;
        PlaceCup(rb1, GetHoldPose(0, rb1, rb1.transform.lossyScale));
        PlaceCup(rb2, GetHoldPose(1, rb2, rb2.transform.lossyScale));
    }

    void PlaceCup(Rigidbody rb, Pose camLocal)
    {
        rb.transform.SetPositionAndRotation(cam.TransformPoint(camLocal.position), cam.rotation * camLocal.rotation);
    }

    void Start()
    {
        ApplyGlobalPhysics();
        ConfigureBody(rb1);
        ConfigureBody(rb2);
        SetState(ThrowState.Scanning);
    }

    void Update()
    {
        if (isThrown) return;
        SetState(IsSurfaceReady() ? ThrowState.Ready : ThrowState.Scanning);
    }

    void SetState(ThrowState state)
    {
        if (State == state) return;
        State = state;
        OnStateChanged?.Invoke(state);
    }

    public bool IsSurfaceReady() => !requirePlaneBeforeThrow || HasHorizontalPlane();

    public void ApplyGlobalPhysics()
    {
        Physics.bounceThreshold = bounceThreshold;
        if (physicsRate > 0)
            Time.fixedDeltaTime = 1f / physicsRate;
    }

    public void ConfigureBody(Rigidbody rb)
    {
        rb.mass = cupMass;
        rb.linearDamping = linearDamping;
        rb.angularDamping = angularDamping;
        rb.maxAngularVelocity = maxAngularVelocity;
        SetHeld(rb, true);
        rb.solverIterations = 12;
        rb.solverVelocityIterations = 8;

        // Kinematic 剛體不會計算質心與慣性（會停在 (0,0,0) 與 (1,1,1)），
        // 所以先暫時切成動態算出來，再明確寫回，之後切回 kinematic 也會保留。
        bool wasKinematic = rb.isKinematic;
        rb.isKinematic = false;
        rb.ResetCenterOfMass();
        rb.ResetInertiaTensor();
        Vector3 com = rb.centerOfMass + extraCenterOfMassOffset;
        Vector3 inertia = rb.inertiaTensor;
        Quaternion inertiaRot = rb.inertiaTensorRotation;
        rb.centerOfMass = com;
        rb.inertiaTensor = inertia;
        rb.inertiaTensorRotation = inertiaRot;
        rb.isKinematic = wasKinematic;

        // 執行時建立材質，避免在 Play 模式改到專案裡的 WoodMaterial 資產
        if (cupMaterial == null)
            cupMaterial = new PhysicsMaterial("CupWood_Runtime");
        cupMaterial.dynamicFriction = dynamicFriction;
        cupMaterial.staticFriction = staticFriction;
        cupMaterial.bounciness = bounciness;
        cupMaterial.frictionCombine = PhysicsMaterialCombine.Average;
        cupMaterial.bounceCombine = PhysicsMaterialCombine.Maximum;
        foreach (var col in rb.GetComponentsInChildren<Collider>())
        {
            col.sharedMaterial = cupMaterial;
            col.contactOffset = contactOffset;
        }
    }

    bool HasHorizontalPlane()
    {
        if (planeManager == null) return true; // 沒有 AR 平面系統時不阻擋
        foreach (var plane in planeManager.trackables)
        {
            if (plane.alignment == PlaneAlignment.HorizontalUp &&
                plane.trackingState == TrackingState.Tracking)
                return true;
        }
        return false;
    }

    public void Throw()
    {
        if (isThrown || !IsSurfaceReady()) return;

        isThrown = true;
        LastResult = JiaobeiResult.None;
        transform.SetParent(null, true);
        SetState(ThrowState.Flying);

        StartCoroutine(ThrowSequence());
    }

    IEnumerator ThrowSequence()
    {
        float throwHeight = cam.position.y;

        if (reachOverTarget)
        {
            // 雙手捧筊往鏡頭正前方伸出去
            Vector3 release = FindReleasePoint(out float floorY);
            PlaceFloorCatcher(release, floorY);
            GetDropPoses(release, cam.forward, out Pose to1, out Pose to2);
            Pose from1 = new Pose(rb1.position, rb1.rotation);
            Pose from2 = new Pose(rb2.position, rb2.rotation);
            for (float t = 0f; t < reachDuration; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0f, 1f, t / reachDuration);
                MoveHeld(rb1, from1, to1, k);
                MoveHeld(rb2, from2, to2, k);
                yield return null;
            }
            MoveHeld(rb1, from1, to1, 1f);
            MoveHeld(rb2, from2, to2, 1f);
            yield return new WaitForFixedUpdate();
        }
        else
        {
            PlaceFloorCatcher(cam.position, FindFloorY(cam.position));
        }

        yield return ReleaseCups();
        yield return WaitForResult(throwHeight);
    }

    static void MoveHeld(Rigidbody rb, Pose from, Pose to, float k)
    {
        rb.transform.SetPositionAndRotation(Vector3.Lerp(from.position, to.position, k),
                                            Quaternion.Slerp(from.rotation, to.rotation, k));
    }

    /// <summary>鬆手點：鏡頭正前方 reachDistance 處；地面高度先往下打 AR 平面，打不到用假設值。</summary>
    public Vector3 FindReleasePoint() => FindReleasePoint(out _);

    public Vector3 FindReleasePoint(out float floorY)
    {
        Vector3 ahead = cam.position + cam.forward * reachDistance;
        floorY = FindFloorY(ahead);
        return ReleasePoint(cam.position, cam.forward, floorY);
    }

    /// <summary>
    /// 某個位置下方的地面高度：先往下打 AR 平面；正下方沒有平面時，
    /// 用目前偵測到最大的水平面（通常是地板）；都沒有就假設在相機下方 fallbackFloorDepth。
    /// </summary>
    public float FindFloorY(Vector3 at)
    {
        float best = float.MaxValue, y = float.NaN;
        var down = new Ray(new Vector3(at.x, cam.position.y, at.z), Vector3.down);
        foreach (var hit in Physics.RaycastAll(down, 4f, ~0, QueryTriggerInteraction.Ignore))
        {
            if (hit.rigidbody == rb1 || hit.rigidbody == rb2) continue;
            if (floorCatcher != null && hit.collider == floorCatcher) continue;
            if (hit.normal.y < 0.7f) continue; // 只要水平面
            if (hit.distance < best) { best = hit.distance; y = hit.point.y; }
        }
        if (!float.IsNaN(y)) return y;

        if (planeManager != null)
        {
            float bestArea = 0f;
            foreach (var plane in planeManager.trackables)
            {
                if (plane.alignment != PlaneAlignment.HorizontalUp || plane.trackingState != TrackingState.Tracking) continue;
                if (plane.center.y > cam.position.y) continue;
                float area = plane.size.x * plane.size.y;
                if (area > bestArea) { bestArea = area; y = plane.center.y; }
            }
            if (!float.IsNaN(y)) return y;
        }
        return cam.position.y - fallbackFloorDepth;
    }

    BoxCollider floorCatcher;

    void PlaceFloorCatcher(Vector3 at, float floorY)
    {
        if (!useFloorCatcher) return;
        if (floorCatcher == null)
        {
            var go = new GameObject("FloorCatcher");
            floorCatcher = go.AddComponent<BoxCollider>();
        }
        floorCatcher.size = new Vector3(floorCatcherSize, 1f, floorCatcherSize);
        floorCatcher.center = new Vector3(0f, -0.5f, 0f); // 上表面就在 floorY
        floorCatcher.transform.SetPositionAndRotation(new Vector3(at.x, floorY, at.z), Quaternion.identity);
        floorCatcher.gameObject.SetActive(true);
    }

    /// <summary>鏡頭正前方 reachDistance 的點，高度限制在地面（floorY）上方 releaseHeightRange 內。</summary>
    public Vector3 ReleasePoint(Vector3 camPos, Vector3 camForward, float floorY)
    {
        Vector3 p = camPos + camForward.normalized * reachDistance;
        p.y = Mathf.Clamp(p.y, floorY + releaseHeightRange.x, floorY + releaseHeightRange.y);
        return p;
    }

    static Vector3 FlatForward(Vector3 camForward, Vector3 camUp)
    {
        Vector3 f = Vector3.ProjectOnPlane(camForward, Vector3.up);
        if (f.sqrMagnitude < 1e-4f) f = Vector3.ProjectOnPlane(camUp, Vector3.up); // 手機正朝下
        return f.normalized;
    }

    /// <summary>伸手後的姿勢：雙手放平，兩片一樣平放並排（一正一反），停在鬆手點。</summary>
    public void GetDropPoses(Vector3 releaseCenter, Vector3 camForward, out Pose pose1, out Pose pose2)
    {
        Quaternion level = Quaternion.LookRotation(FlatForward(camForward, Vector3.up), Vector3.up);
        // 雙手不會完全水平：整組小幅隨機傾斜
        level *= Quaternion.Euler(Random.Range(-reachTiltJitter.x, reachTiltJitter.x), 0f,
                                  Random.Range(-reachTiltJitter.y, reachTiltJitter.y));
        Vector3 center = releaseCenter;
        pose1 = PairPose(0, rb1, rb1.transform.lossyScale, level, center, 0f);
        pose2 = PairPose(1, rb2, rb2.transform.lossyScale, level, center, 0f);
    }

    // 雙手張開：兩片幾乎同時離手，哪片先離手是隨機的
    IEnumerator ReleaseCups()
    {
        bool rb1First = Random.value < 0.5f;
        Rigidbody first = rb1First ? rb1 : rb2;
        Rigidbody second = rb1First ? rb2 : rb1;

        Launch(first, cam.forward, cam.up, second.worldCenterOfMass);
        float delay = RandomReleaseDelay();
        if (delay > 0f)
            yield return new WaitForSeconds(delay);
        Launch(second, cam.forward, cam.up, first.worldCenterOfMass);
    }

    // 拿在手上：kinematic、跟著相機，不開插值與 CCD（kinematic 不支援 CCD，插值會讓筊落後相機）
    // 丟出去：動態剛體，開插值讓畫面順，開 ContinuousDynamic 避免高速穿透地面或另一個筊
    public static void SetHeld(Rigidbody rb, bool held)
    {
        if (held)
        {
            if (!rb.isKinematic)
            {
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
            }
            rb.interpolation = RigidbodyInterpolation.None;
            rb.collisionDetectionMode = CollisionDetectionMode.Discrete;
            rb.isKinematic = true;
            rb.useGravity = false;
        }
        else
        {
            rb.isKinematic = false;
            rb.useGravity = true;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
        }
    }

    public float RandomReleaseDelay() => Random.Range(releaseDelayRange.x, releaseDelayRange.y);

    /// <param name="partnerPosition">另一片的位置：雙手張開時兩片往彼此反方向分開</param>
    public void Launch(Rigidbody rb, Vector3 camForward, Vector3 camUp, Vector3 partnerPosition)
    {
        SetHeld(rb, false);

        // 相機前方攤平成水平方向，手機朝下時才不會把筊砸進地板
        Vector3 forward = Vector3.ProjectOnPlane(camForward, Vector3.up);
        if (forward.sqrMagnitude < 1e-4f)
            forward = Vector3.ProjectOnPlane(camUp, Vector3.up); // 手機正朝下
        forward.Normalize();
        Vector3 right = Vector3.Cross(Vector3.up, forward);

        // 鬆手不是摔：只有順勢往前、微微上抬，加上雙手張開時兩片往左右分開
        Vector3 apart = Vector3.ProjectOnPlane(rb.worldCenterOfMass - partnerPosition, Vector3.up);
        apart = apart.sqrMagnitude > 1e-6f ? apart.normalized : right;
        Vector3 velocity =
            forward * Random.Range(dropForwardSpeed.x, dropForwardSpeed.y) +
            Vector3.up * Random.Range(dropUpSpeed.x, dropUpSpeed.y) +
            right * Random.Range(-dropSideJitter, dropSideJitter) +
            apart * Random.Range(separationSpeed.x, separationSpeed.y);
        rb.linearVelocity = velocity;

        // 離手時的自然翻滾：主要繞筊杯本地 X（短軸）與 Z（長軸），這兩軸才會讓筊翻面；
        // 繞 Y 只是在平面上打轉，給小一點
        float flip = Random.Range(tumbleSpinRange.x, tumbleSpinRange.y);
        Vector2 dir = Random.insideUnitCircle.normalized;
        if (dir == Vector2.zero) dir = Vector2.right;
        Vector3 localSpin = new Vector3(dir.x * flip,
                                        Random.Range(-yawSpinJitter, yawSpinJitter),
                                        dir.y * flip);
        rb.angularVelocity = rb.transform.TransformDirection(localSpin);
    }

    IEnumerator WaitForResult(float throwHeight)
    {
        yield return new WaitForSeconds(minSettleDelay);

        float elapsed = minSettleDelay;
        float stillTime = 0f;
        float killY = throwHeight - fallDistance;

        while (true)
        {
            if (rb1.position.y < killY || rb2.position.y < killY)
            {
                Finish(JiaobeiResult.OutOfBounds);
                yield break;
            }

            stillTime = (IsStill(rb1) && IsStill(rb2)) ? stillTime + Time.deltaTime : 0f;
            if (stillTime >= settleDuration || elapsed >= maxWaitTime)
                break;

            elapsed += Time.deltaTime;
            yield return null;
        }

        int f1 = FaceUp(rb1);
        int f2 = FaceUp(rb2);

        if (f1 == 0 || f2 == 0)
            Finish(JiaobeiResult.Standing);
        else if (f1 != f2)
            Finish(JiaobeiResult.Sheng);
        else if (f1 > 0)
            Finish(JiaobeiResult.Xiao);
        else
            Finish(JiaobeiResult.Yin);
    }

    public static bool IsStill(Rigidbody rb)
    {
        return rb.IsSleeping() ||
               (rb.linearVelocity.sqrMagnitude < 0.0025f && rb.angularVelocity.sqrMagnitude < 0.04f);
    }

    // +1 = 平面朝上，-1 = 凸面朝上，0 = 立著
    public int FaceUp(Rigidbody rb)
    {
        Vector3 flatNormal = rb.transform.TransformDirection(flatFaceLocalNormal).normalized;
        float d = Vector3.Dot(flatNormal, Vector3.up);
        if (d > faceUpThreshold) return 1;
        if (d < -faceUpThreshold) return -1;
        return 0;
    }

    void Finish(JiaobeiResult result)
    {
        LastResult = result;
        SetState(ThrowState.Result);
        OnResult?.Invoke(result);
    }

    public void ResetCup()
    {
        StopAllCoroutines();
        isThrown = false;
        LastResult = JiaobeiResult.None;
        if (floorCatcher != null) floorCatcher.gameObject.SetActive(false);

        // 重新掛回 Camera，並還原相對位置（worldPositionStays = false）
        transform.SetParent(cam, false);
        transform.localPosition = rootLocalPos;
        transform.localRotation = rootLocalRot;

        ResetBody(rb1, cupPose1, cupScale1);
        ResetBody(rb2, cupPose2, cupScale2);
        if (useHoldPose)
            PlaceInHands();

        SetState(IsSurfaceReady() ? ThrowState.Ready : ThrowState.Scanning);
    }

    void ResetBody(Rigidbody rb, Pose pose, Vector3 scale)
    {
        SetHeld(rb, true);

        rb.transform.localPosition = pose.position;
        rb.transform.localRotation = pose.rotation;
        rb.transform.localScale = scale;
    }
}

using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

public enum JiaobeiResult
{
    None,
    Sheng,   // 聖筊：一平一凸
    Xiao,    // 笑筊：兩平面朝上
    Yin,     // 陰筊：兩凸面朝上
    Invalid  // 立筊 / 掉出去，需重擲
}

public class ThrowCup : MonoBehaviour
{
    public Rigidbody rb1;
    public Rigidbody rb2;
    public Transform cam;

    public GameObject throwButton;

    [Header("Throw（速度單位 m/s、rad/s，與質量無關）")]
    [Tooltip("往相機前方（水平）的出手速度範圍")]
    public Vector2 forwardSpeedRange = new Vector2(0.8f, 1.4f);
    [Tooltip("往上拋的出手速度範圍")]
    public Vector2 upSpeedRange = new Vector2(0.6f, 1.2f);
    [Tooltip("左右隨機偏移速度")]
    public float sideSpeedJitter = 0.25f;
    [Tooltip("翻轉轉速範圍（繞筊杯長軸 / 短軸，讓筊會翻面）")]
    public Vector2 flipSpinRange = new Vector2(10f, 22f);
    [Tooltip("水平旋轉（不會翻面）的隨機轉速")]
    public float yawSpinJitter = 4f;
    [Tooltip("第二個筊比第一個晚多久出手（秒），模擬雙手不同步")]
    public Vector2 releaseDelayRange = new Vector2(0f, 0.06f);
    // Rigidbody 預設 maxAngularVelocity = 7 rad/s，會把轉速截斷
    public float maxAngularVelocity = 50f;

    [Header("Physics")]
    [Tooltip("額外重心偏移（本地座標）。0 = 由碰撞形狀自然計算，結果才會公平")]
    public Vector3 extraCenterOfMassOffset = Vector3.zero;
    public float cupMass = 0.05f;
    public float linearDamping = 0.05f;
    [Tooltip("模擬木頭在地上滾動摩擦，讓搖晃自然停下")]
    public float angularDamping = 0.6f;
    public float dynamicFriction = 0.45f;
    public float staticFriction = 0.55f;
    [Range(0f, 1f)] public float bounciness = 0.3f;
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
    [Tooltip("留空會在執行時自動建立")]
    public TMP_Text resultText;

    public JiaobeiResult LastResult { get; private set; } = JiaobeiResult.None;
    public event System.Action<JiaobeiResult> OnResult;

    bool isThrown = false;
    PhysicsMaterial cupMaterial;
    Button throwButtonComponent;
    GameObject resultPanel;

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

        throwButtonComponent = throwButton.GetComponent<Button>();
        if (planeManager == null)
            planeManager = FindAnyObjectByType<ARPlaneManager>();
        if (resultText == null)
            CreateResultText();
        else
            resultPanel = resultText.gameObject;
    }

    void Start()
    {
        ApplyGlobalPhysics();
        ConfigureBody(rb1);
        ConfigureBody(rb2);
        HideMessage();
    }

    void Update()
    {
        if (isThrown) return;

        bool ready = !requirePlaneBeforeThrow || HasHorizontalPlane();
        if (throwButtonComponent != null)
            throwButtonComponent.interactable = ready;

        if (!ready)
            ShowMessage("請慢慢移動手機\n掃描地面或桌面");
        else if (LastResult == JiaobeiResult.None)
            HideMessage();
    }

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
        {
            cupMaterial = new PhysicsMaterial("CupWood_Runtime")
            {
                dynamicFriction = dynamicFriction,
                staticFriction = staticFriction,
                bounciness = bounciness,
                frictionCombine = PhysicsMaterialCombine.Average,
                bounceCombine = PhysicsMaterialCombine.Maximum
            };
        }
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
        if (isThrown) return;

        isThrown = true;
        LastResult = JiaobeiResult.None;
        HideMessage();
        transform.SetParent(null, true);

        StartCoroutine(ReleaseCups());

        throwButton.SetActive(false);
        StartCoroutine(WaitForResult(cam.position.y));
    }

    // 兩個筊各自隨機，第二個稍晚出手
    IEnumerator ReleaseCups()
    {
        // 前面（離相機遠）的先出手，後面的才不會撞上還沒放開的那個
        Vector3 fwd = cam.forward;
        bool rb1InFront = Vector3.Dot(rb1.position - cam.position, fwd) >=
                          Vector3.Dot(rb2.position - cam.position, fwd);
        Rigidbody first = rb1InFront ? rb1 : rb2;
        Rigidbody second = rb1InFront ? rb2 : rb1;

        Launch(first, cam.forward, cam.up);
        float delay = RandomReleaseDelay();
        if (delay > 0f)
            yield return new WaitForSeconds(delay);
        Launch(second, cam.forward, cam.up);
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

    public void Launch(Rigidbody rb, Vector3 camForward, Vector3 camUp)
    {
        SetHeld(rb, false);

        // 相機前方攤平成水平方向，手機朝下時才不會把筊砸進地板
        Vector3 forward = Vector3.ProjectOnPlane(camForward, Vector3.up);
        if (forward.sqrMagnitude < 1e-4f)
            forward = Vector3.ProjectOnPlane(camUp, Vector3.up); // 手機正朝下
        forward.Normalize();
        Vector3 right = Vector3.Cross(Vector3.up, forward);

        Vector3 velocity =
            forward * Random.Range(forwardSpeedRange.x, forwardSpeedRange.y) +
            Vector3.up * Random.Range(upSpeedRange.x, upSpeedRange.y) +
            right * Random.Range(-sideSpeedJitter, sideSpeedJitter);
        rb.linearVelocity = velocity;

        // 翻轉主要繞筊杯本地 X（短軸）與 Z（長軸），這兩軸才會讓筊翻面；
        // 繞 Y 只是在平面上打轉，給小一點
        float flip = Random.Range(flipSpinRange.x, flipSpinRange.y);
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
                Finish(JiaobeiResult.Invalid, "筊杯掉出去了\n請按重擲");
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
            Finish(JiaobeiResult.Invalid, "立筊！\n請按重擲");
        else if (f1 != f2)
            Finish(JiaobeiResult.Sheng, "聖筊\n神明應允");
        else if (f1 > 0)
            Finish(JiaobeiResult.Xiao, "笑筊\n神明笑而不答，請再擲");
        else
            Finish(JiaobeiResult.Yin, "陰筊\n神明不同意");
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

    void Finish(JiaobeiResult result, string message)
    {
        LastResult = result;
        ShowMessage(message);
        OnResult?.Invoke(result);
    }

    public void ResetCup()
    {
        StopAllCoroutines();
        isThrown = false;
        LastResult = JiaobeiResult.None;
        HideMessage();

        // 重新掛回 Camera，並還原相對位置（worldPositionStays = false）
        transform.SetParent(cam, false);
        transform.localPosition = rootLocalPos;
        transform.localRotation = rootLocalRot;

        ResetBody(rb1, cupPose1, cupScale1);
        ResetBody(rb2, cupPose2, cupScale2);

        throwButton.SetActive(true);
    }

    void ResetBody(Rigidbody rb, Pose pose, Vector3 scale)
    {
        SetHeld(rb, true);

        rb.transform.localPosition = pose.position;
        rb.transform.localRotation = pose.rotation;
        rb.transform.localScale = scale;
    }

    // ---------- UI ----------

    void ShowMessage(string message)
    {
        if (resultText == null) return;
        resultText.text = message;
        resultPanel.SetActive(true);
    }

    void HideMessage()
    {
        if (resultPanel != null) resultPanel.SetActive(false);
    }

    void CreateResultText()
    {
        Canvas canvas = throwButton.GetComponentInParent<Canvas>();
        if (canvas == null) return;
        canvas = canvas.rootCanvas;

        // 半透明底板，讓文字在相機畫面上看得清楚
        resultPanel = new GameObject("ResultPanel", typeof(RectTransform), typeof(Image));
        var panelRect = (RectTransform)resultPanel.transform;
        panelRect.SetParent(canvas.transform, false);
        panelRect.anchorMin = new Vector2(0.1f, 1f);
        panelRect.anchorMax = new Vector2(0.9f, 1f);
        panelRect.pivot = new Vector2(0.5f, 1f);
        panelRect.anchoredPosition = new Vector2(0f, -80f);
        panelRect.sizeDelta = new Vector2(0f, 220f);
        var bg = resultPanel.GetComponent<Image>();
        bg.color = new Color(0f, 0f, 0f, 0.55f);
        bg.raycastTarget = false;

        var textGo = new GameObject("ResultText", typeof(RectTransform));
        var textRect = (RectTransform)textGo.transform;
        textRect.SetParent(panelRect, false);
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = new Vector2(16f, 8f);
        textRect.offsetMax = new Vector2(-16f, -8f);

        var text = textGo.AddComponent<TextMeshProUGUI>();
        var label = throwButton.GetComponentInChildren<TMP_Text>(true);
        if (label != null) text.font = label.font; // 沿用按鈕的中文字型
        text.alignment = TextAlignmentOptions.Center;
        text.enableAutoSizing = true;
        text.fontSizeMin = 24f;
        text.fontSizeMax = 72f;
        text.color = Color.white;
        text.raycastTarget = false;
        resultText = text;
    }
}

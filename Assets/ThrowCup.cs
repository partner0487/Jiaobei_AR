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

    [Header("Throw")]
    public float forwardImpulse = 1.8f;
    public float upImpulse = 0.5f;
    public float torqueImpulse = 15f;
    // Rigidbody 預設 maxAngularVelocity = 7 rad/s，會把扭力效果截斷
    public float maxAngularVelocity = 50f;
    public Vector3 centerOfMassOffset = new Vector3(0, -0.02f, 0);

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
        SetupBody(rb1);
        SetupBody(rb2);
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

    void SetupBody(Rigidbody rb)
    {
        rb.ResetCenterOfMass();
        rb.centerOfMass += centerOfMassOffset; // 微調重心
        rb.maxAngularVelocity = maxAngularVelocity;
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

        ApplyThrowPhysics(rb1);
        ApplyThrowPhysics(rb2);

        throwButton.SetActive(false);
        StartCoroutine(WaitForResult(cam.position.y));
    }

    void ApplyThrowPhysics(Rigidbody rb)
    {
        rb.isKinematic = false;
        rb.useGravity = true;

        // 1. 給予一個向前的衝力 + 一個向上的微力（拋物線）
        Vector3 forceVec = (cam.forward * forwardImpulse) + (Vector3.up * upImpulse);
        rb.AddForce(forceVec, ForceMode.Impulse);

        // 2. 隨機旋轉力，只有旋轉夠快，才能打破重心的「自動校正」
        rb.AddTorque(Random.insideUnitSphere * torqueImpulse, ForceMode.Impulse);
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

    static bool IsStill(Rigidbody rb)
    {
        return rb.IsSleeping() ||
               (rb.linearVelocity.sqrMagnitude < 0.0025f && rb.angularVelocity.sqrMagnitude < 0.04f);
    }

    // +1 = 平面朝上，-1 = 凸面朝上，0 = 立著
    int FaceUp(Rigidbody rb)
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
        if (!rb.isKinematic)
        {
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
        }
        rb.isKinematic = true;
        rb.useGravity = false;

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

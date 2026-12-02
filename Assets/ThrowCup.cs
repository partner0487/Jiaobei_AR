using UnityEngine;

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

    bool isThrown = false;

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
    }

    void Start()
    {
        SetupBody(rb1);
        SetupBody(rb2);
    }

    void SetupBody(Rigidbody rb)
    {
        rb.ResetCenterOfMass();
        rb.centerOfMass += new Vector3(0, -0.02f, 0); // 微調重心靠近平底
        rb.maxAngularVelocity = maxAngularVelocity;
    }

    public void Throw()
    {
        if (isThrown) return;

        isThrown = true;
        transform.SetParent(null, true);

        ApplyThrowPhysics(rb1);
        ApplyThrowPhysics(rb2);

        throwButton.SetActive(false);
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

    public void ResetCup()
    {
        isThrown = false;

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
}

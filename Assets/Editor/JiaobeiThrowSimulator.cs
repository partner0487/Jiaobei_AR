using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// 在獨立的物理場景裡重複擲筊，統計聖筊 / 笑筊 / 陰筊的機率。
/// 使用場景中 ThrowCup 的參數與同一套出手、判定邏輯，不會改動目前開啟的場景。
/// 選單：Jiaobei > Simulate Throws，或用程式呼叫 JiaobeiThrowSimulator.Run(500)。
/// </summary>
public static class JiaobeiThrowSimulator
{
    [MenuItem("Jiaobei/Simulate Throws (500)")]
    static void Menu() => Debug.Log(Run(500));

    public static string Run(int trials = 500, int seed = 12345, float pitchMin = 35f, float pitchMax = 65f)
    {
        var cfg = Object.FindAnyObjectByType<ThrowCup>();
        if (cfg == null) return "找不到場景中的 ThrowCup";

        float prevBounce = Physics.bounceThreshold;
        Random.State prevRandom = Random.state;
        Scene sim = EditorSceneManager.NewPreviewScene();

        try
        {
            Physics.bounceThreshold = cfg.bounceThreshold;
            Random.InitState(seed);
            PhysicsScene physics = sim.GetPhysicsScene();
            float dt = 1f / Mathf.Max(30, cfg.physicsRate);

            // 地面：上表面在 y = 0，預設材質（AR 平面也沒有指定材質）
            var ground = new GameObject("SimGround");
            SceneManager.MoveGameObjectToScene(ground, sim);
            var box = ground.AddComponent<BoxCollider>();
            box.size = new Vector3(40f, 1f, 40f);
            box.center = new Vector3(0f, -0.5f, 0f);

            Transform cam = cfg.cam;
            Rigidbody a = CloneCup(cfg.rb1, sim, cfg);
            Rigidbody b = CloneCup(cfg.rb2, sim, cfg);
            // 筊相對於相機的初始位置：雙手捧筊姿勢，或沿用場景裡擺好的位置
            Vector3 aPos, bPos;
            Quaternion aRot, bRot;
            if (cfg.useHoldPose)
            {
                Pose pa = cfg.GetHoldPose(0, cfg.rb1, a.transform.localScale);
                Pose pb = cfg.GetHoldPose(1, cfg.rb2, b.transform.localScale);
                aPos = pa.position; aRot = pa.rotation;
                bPos = pb.position; bRot = pb.rotation;
            }
            else
            {
                aPos = cam.InverseTransformPoint(cfg.rb1.position);
                aRot = Quaternion.Inverse(cam.rotation) * cfg.rb1.rotation;
                bPos = cam.InverseTransformPoint(cfg.rb2.position);
                bRot = Quaternion.Inverse(cam.rotation) * cfg.rb2.rotation;
            }

            int sheng = 0, xiao = 0, yin = 0, standing = 0, fell = 0, timeouts = 0, bothVisible = 0;
            float settleSum = 0f, distSum = 0f;
            int maxSteps = Mathf.CeilToInt(cfg.maxWaitTime / dt);
            float firstBounceSum = 0f, spreadSum = 0f; int bounceCountSum = 0;
            var dotHist = new int[10];   // 平面法向量 · up，從 -1 到 1 分 10 格
            var upAxisHist = new int[6]; // 靜止時哪個本地軸朝上：+X -X +Y -Y +Z -Z

            for (int t = 0; t < trials; t++)
            {
                // 隨機的持機姿勢：高度 1.1~1.5 m，往下 15~50 度
                float height = Random.Range(1.1f, 1.5f);
                Quaternion camRot = Quaternion.Euler(Random.Range(pitchMin, pitchMax), Random.Range(0f, 360f), 0f);
                Vector3 camPos = new Vector3(0f, height, 0f);
                Vector3 camFwd = camRot * Vector3.forward;
                Vector3 camUp = camRot * Vector3.up;

                if (cfg.reachOverTarget)
                {
                    // 與 ThrowCup.ThrowSequence 相同：伸到相機對準的地面點上方再鬆手（地面在 y = 0）
                    Vector3 target = cfg.DropTargetOnFloor(camPos, camFwd, 0f);
                    cfg.GetDropPoses(target, camFwd, out Pose pa, out Pose pb);
                    Place(a, pa.position, pa.rotation);
                    Place(b, pb.position, pb.rotation);
                }
                else
                {
                    Place(a, camPos + camRot * aPos, camRot * aRot);
                    Place(b, camPos + camRot * bPos, camRot * bRot);
                }
                physics.Simulate(0f);

                bool aFirst = Random.value < 0.5f; // 與 ThrowCup.ReleaseCups 相同
                Rigidbody first = aFirst ? a : b, second = aFirst ? b : a;

                cfg.Launch(first, camFwd, camUp, second.worldCenterOfMass);
                int delaySteps = Mathf.RoundToInt(cfg.RandomReleaseDelay() / dt);
                for (int s = 0; s < delaySteps; s++) physics.Simulate(dt);
                cfg.Launch(second, camFwd, camUp, first.worldCenterOfMass);

                float killY = height - cfg.fallDistance;
                float still = 0f;
                int step = 0;
                bool fellOff = false;
                var bounce = new BounceTracker[] { new BounceTracker(), new BounceTracker() };
                for (; step < maxSteps; step++)
                {
                    physics.Simulate(dt);
                    bounce[0].Step(a); bounce[1].Step(b);
                    if (a.position.y < killY || b.position.y < killY) { fellOff = true; break; }
                    still = (ThrowCup.IsStill(a) && ThrowCup.IsStill(b)) ? still + dt : 0f;
                    if (step * dt >= cfg.minSettleDelay && still >= cfg.settleDuration) break;
                }

                if (fellOff) { fell++; continue; }
                if (step >= maxSteps) timeouts++;
                settleSum += step * dt;
                distSum += 0.5f * (Flat(a.position) + Flat(b.position));
                foreach (var bt in bounce) { firstBounceSum += bt.FirstBounceHeight; bounceCountSum += bt.Count; }
                spreadSum += Vector3.Distance(a.position, b.position);
                if (InView(camPos, camRot, a.position) && InView(camPos, camRot, b.position)) bothVisible++;

                foreach (var rb in new[] { a, b })
                {
                    float d = Vector3.Dot(rb.transform.TransformDirection(cfg.flatFaceLocalNormal).normalized, Vector3.up);
                    dotHist[Mathf.Clamp(Mathf.FloorToInt((d + 1f) * 5f), 0, 9)]++;
                    upAxisHist[DominantUpAxis(rb.transform)]++;
                }

                int f1 = cfg.FaceUp(a), f2 = cfg.FaceUp(b);
                if (f1 == 0 || f2 == 0) standing++;
                else if (f1 != f2) sheng++;
                else if (f1 > 0) xiao++;
                else yin++;
            }

            int landed = trials - fell;
            var sb = new StringBuilder();
            sb.AppendLine($"擲筊模擬 {trials} 次（seed {seed}，{cfg.physicsRate} Hz）");
            sb.AppendLine($"  聖筊 {sheng,4}  {Pct(sheng, trials)}");
            sb.AppendLine($"  笑筊 {xiao,4}  {Pct(xiao, trials)}");
            sb.AppendLine($"  陰筊 {yin,4}  {Pct(yin, trials)}");
            sb.AppendLine($"  立筊 {standing,4}  {Pct(standing, trials)}");
            sb.AppendLine($"  掉出 {fell,4}  {Pct(fell, trials)}");
            sb.AppendLine($"  逾時未靜止 {timeouts}");
            if (landed > 0)
                sb.AppendLine($"  平均靜止時間 {settleSum / landed:F2} s，平均落點距離 {distSum / landed:F2} m");
            sb.AppendLine($"  落地後兩筊都在畫面內 {Pct(bothVisible, trials)}（手機朝下 {pitchMin:F0}~{pitchMax:F0} 度，直式 60 度視角，扣掉上下 UI）");
            if (landed > 0)
                sb.AppendLine($"  落地第一下平均彈起 {100f * firstBounceSum / (2 * landed):F1} cm，每片平均彈跳 {(float)bounceCountSum / (2 * landed):F1} 次，兩片最後相距 {100f * spreadSum / landed:F0} cm");
            sb.Append("  平面法向量·up 分佈 [-1→1]：");
            sb.AppendLine(string.Join(" ", dotHist));
            sb.AppendLine($"  靜止時朝上的本地軸 +X {upAxisHist[0]} -X {upAxisHist[1]} +Y {upAxisHist[2]} -Y {upAxisHist[3]} +Z {upAxisHist[4]} -Z {upAxisHist[5]}");
            return sb.ToString();
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(sim);
            Physics.bounceThreshold = prevBounce;
            Random.state = prevRandom;
        }
    }

    /// <summary>把筊輕放成 6 種朝向（平面朝上 / 朝下 / 側立…），看靜止後變成什麼姿勢。</summary>
    public static string StabilityTest(float seconds = 4f)
    {
        var cfg = Object.FindAnyObjectByType<ThrowCup>();
        if (cfg == null) return "找不到場景中的 ThrowCup";
        float prevBounce = Physics.bounceThreshold;
        Scene sim = EditorSceneManager.NewPreviewScene();
        var sb = new StringBuilder();
        try
        {
            Physics.bounceThreshold = cfg.bounceThreshold;
            PhysicsScene physics = sim.GetPhysicsScene();
            float dt = 1f / Mathf.Max(30, cfg.physicsRate);
            var ground = new GameObject("SimGround");
            SceneManager.MoveGameObjectToScene(ground, sim);
            var box = ground.AddComponent<BoxCollider>();
            box.size = new Vector3(40f, 1f, 40f);
            box.center = new Vector3(0f, -0.5f, 0f);

            foreach (var src in new[] { cfg.rb1, cfg.rb2 })
            {
                Rigidbody rb = CloneCup(src, sim, cfg);
                sb.AppendLine($"{src.name}  COM(local) {rb.centerOfMass.ToString("F4")}  inertia {rb.inertiaTensor.ToString("F6")}");
                var names = new[] { "+X 朝上", "-X 朝上", "+Y 朝上(平面朝下)", "-Y 朝上(平面朝上)", "+Z 朝上", "-Z 朝上" };
                var ups = new[] { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
                for (int i = 0; i < 6; i++)
                {
                    // 讓本地軸 ups[i] 對準世界 up，離地 2 cm 放下
                    Quaternion rot = Quaternion.FromToRotation(ups[i], Vector3.up);
                    Place(rb, new Vector3(0f, 0.08f, 0f), rot);
                    physics.Simulate(0f);
                    ThrowCup.SetHeld(rb, false);
                    rb.linearVelocity = Vector3.zero;
                    rb.angularVelocity = Vector3.zero;
                    int steps = Mathf.CeilToInt(seconds / dt);
                    for (int s = 0; s < steps; s++) physics.Simulate(dt);
                    float d = Vector3.Dot(rb.transform.TransformDirection(cfg.flatFaceLocalNormal).normalized, Vector3.up);
                    sb.AppendLine($"  放成 {names[i],-14} → 平面·up {d,6:F2}  結果 {Label(cfg.FaceUp(rb))}  sleeping {rb.IsSleeping()}");
                }
            }
            return sb.ToString();
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(sim);
            Physics.bounceThreshold = prevBounce;
        }
    }

    static string Label(int f) => f > 0 ? "平面朝上" : f < 0 ? "凸面朝上" : "立著";

    static Rigidbody CloneCup(Rigidbody source, Scene sim, ThrowCup cfg)
    {
        GameObject go = Object.Instantiate(source.gameObject);
        go.name = source.name + "_Sim";
        SceneManager.MoveGameObjectToScene(go, sim);
        go.transform.localScale = source.transform.lossyScale;
        var rb = go.GetComponent<Rigidbody>();
        cfg.ConfigureBody(rb);
        return rb;
    }

    static void Place(Rigidbody rb, Vector3 pos, Quaternion rot)
    {
        ThrowCup.SetHeld(rb, true);
        rb.transform.SetPositionAndRotation(pos, rot);
        rb.position = pos;
        rb.rotation = rot;
    }

    static int DominantUpAxis(Transform t)
    {
        Vector3 localUp = t.InverseTransformDirection(Vector3.up);
        Vector3 abs = new Vector3(Mathf.Abs(localUp.x), Mathf.Abs(localUp.y), Mathf.Abs(localUp.z));
        if (abs.x >= abs.y && abs.x >= abs.z) return localUp.x > 0 ? 0 : 1;
        if (abs.y >= abs.z) return localUp.y > 0 ? 2 : 3;
        return localUp.z > 0 ? 4 : 5;
    }

    /// <summary>直式手機相機（垂直 60 度、9:16）能不能看到這個點，扣掉上方結果卡與下方按鈕。</summary>
    static bool InView(Vector3 camPos, Quaternion camRot, Vector3 p)
    {
        Vector3 local = Quaternion.Inverse(camRot) * (p - camPos);
        if (local.z <= 0.05f) return false;
        float tanV = Mathf.Tan(30f * Mathf.Deg2Rad);
        float tanH = tanV * 9f / 16f;
        float vx = local.x / local.z / tanH;   // -1..1
        float vy = local.y / local.z / tanV;   // -1..1（下到上）
        // 上方 25% 有結果卡、下方 12% 有按鈕
        return Mathf.Abs(vx) < 0.95f && vy > -0.76f && vy < 0.5f;
    }

    /// <summary>偵測落地反彈：垂直速度由下往上翻轉算一次彈跳，記錄第一次彈起的高度。</summary>
    class BounceTracker
    {
        public int Count;
        public float FirstBounceHeight;
        float prevVy, impactY, peakY;
        bool tracking;

        public void Step(Rigidbody rb)
        {
            float vy = rb.linearVelocity.y;
            float y = rb.worldCenterOfMass.y;
            if (prevVy < -0.3f && vy > 0.05f)
            {
                Count++;
                if (Count == 1) { tracking = true; impactY = y; peakY = y; }
            }
            if (tracking)
            {
                peakY = Mathf.Max(peakY, y);
                if (vy < 0f && Count == 1) { FirstBounceHeight = peakY - impactY; tracking = false; }
            }
            prevVy = vy;
        }
    }

    static float Flat(Vector3 p) => new Vector2(p.x, p.z).magnitude;

    static string Pct(int n, int total) => total > 0 ? $"{100f * n / total,5:F1}%" : "-";
}

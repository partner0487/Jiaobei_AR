using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 用假的特徵點測試 FloorHeightEstimator，每種情況用 200 組不同亂數。
/// 選單：Jiaobei > Test Floor Estimator
/// </summary>
public static class FloorEstimatorTests
{
    const int Trials = 200;

    [MenuItem("Jiaobei/Test Floor Estimator")]
    static void Menu() => Debug.Log(Run());

    public static string Run()
    {
        var sb = new StringBuilder();
        // 應該找到地面（y = 0），誤差 3 公分內
        Case(sb, "地板 40 點，誤差 1 cm", true, (e, r) => Patch(e, r, 40, 0f, 0.01f, 1.2f, 1.2f));
        Case(sb, "地板 40 點，誤差 2 cm", true, (e, r) => Patch(e, r, 40, 0f, 0.02f, 1.2f, 1.2f));
        Case(sb, "地板 40 點 + 雜訊 30 點", true, (e, r) => { Patch(e, r, 40, 0f, 0.01f, 1.2f, 1.2f); Noise(e, r, 30); });
        Case(sb, "地板 40 點 + 椅面 50 點（高 45 cm）", true, (e, r) => { Patch(e, r, 40, 0f, 0.01f, 1.2f, 1.2f); Patch(e, r, 50, 0.45f, 0.01f, 0.4f, 0.4f); });
        Case(sb, "地板 40 點 + 牆 40 點", true, (e, r) => { Patch(e, r, 40, 0f, 0.01f, 1.2f, 1.2f); Wall(e, r, 40); });
        // 資料不足以判斷，不應該亂鎖
        Case(sb, "只有牆 60 點", false, (e, r) => Wall(e, r, 60));
        Case(sb, "只有雜訊 60 點", false, (e, r) => Noise(e, r, 60));
        Case(sb, "地板只有 8 點", false, (e, r) => Patch(e, r, 8, 0f, 0.01f, 1.2f, 1.2f));
        Case(sb, "桌邊一條線 40 點", false, (e, r) => Patch(e, r, 40, 0f, 0.005f, 1.2f, 0.02f));
        return sb.ToString();
    }

    static void Case(StringBuilder sb, string name, bool expectFloor, System.Action<FloorHeightEstimator, System.Random> fill)
    {
        int found = 0, correct = 0;
        float worst = 0f;
        for (int t = 0; t < Trials; t++)
        {
            var e = new FloorHeightEstimator();
            nextId = 1;
            fill(e, new System.Random(1000 + t));
            if (!e.TryEstimate(0f, out float y)) continue;
            found++;
            if (Mathf.Abs(y) <= 0.03f) { correct++; worst = Mathf.Max(worst, Mathf.Abs(y)); }
        }
        if (expectFloor)
            sb.AppendLine($"{(correct >= Trials * 0.95f ? "PASS" : "FAIL")}  {name}：正確 {correct}/{Trials}，判錯 {found - correct}，最大誤差 {worst * 100f:F1} cm");
        else
            sb.AppendLine($"{(found <= Trials * 0.02f ? "PASS" : "FAIL")}  {name}：不該判定，誤判 {found}/{Trials}");
    }

    static ulong nextId;

    static void Patch(FloorHeightEstimator e, System.Random r, int n, float y, float noise, float sizeX, float sizeZ)
    {
        for (int i = 0; i < n; i++)
            e.Add(nextId++, new Vector3(U(r) * sizeX * 0.5f, y + Gauss(r) * noise, U(r) * sizeZ * 0.5f), 0f);
    }

    static void Wall(FloorHeightEstimator e, System.Random r, int n)
    {
        for (int i = 0; i < n; i++)
            e.Add(nextId++, new Vector3(U(r) * 0.6f, 0.5f + U(r) * 0.5f, 1f + Gauss(r) * 0.01f), 0f);
    }

    static void Noise(FloorHeightEstimator e, System.Random r, int n)
    {
        for (int i = 0; i < n; i++)
            e.Add(nextId++, new Vector3(U(r) * 0.7f, 0.4f + U(r) * 0.8f, U(r) * 0.7f), 0f);
    }

    static float U(System.Random r) => (float)(r.NextDouble() * 2.0 - 1.0);
    static float Gauss(System.Random r) =>
        (float)(System.Math.Sqrt(-2.0 * System.Math.Log(1.0 - r.NextDouble())) * System.Math.Cos(2.0 * System.Math.PI * r.NextDouble()));
}

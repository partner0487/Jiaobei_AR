using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 從 AR 特徵點投票找出地面高度。純計算、不碰 AR Foundation，方便用假資料測試。
/// 想法：水平面上的點高度都一樣，會在某個高度擠成一堆；牆面、椅腳、雜訊則散在各種高度。
/// </summary>
public class FloorHeightEstimator
{
    /// <summary>同一堆點的高度範圍（公尺）</summary>
    public float window = 0.05f;
    /// <summary>一堆至少要有幾個不同的特徵點</summary>
    public int minPoints = 15;
    /// <summary>這一堆至少要占全部點的比例，避免把牆面的一小段當成地面</summary>
    public float minShare = 0.3f;
    /// <summary>點在水平方向至少要散開多少（較窄那一軸的標準差，公尺），排除牆面與桌邊的一條線</summary>
    public float minSpread = 0.05f;
    /// <summary>較低的一堆，點數達到最大堆的這個比例就優先選它（椅面和地板同時入鏡時選地板）</summary>
    public float lowerPreference = 0.6f;
    /// <summary>超過幾秒沒更新的點就丟掉</summary>
    public float maxAge = 6f;

    struct Sample { public Vector3 position; public float time; }

    readonly Dictionary<ulong, Sample> samples = new Dictionary<ulong, Sample>();
    readonly List<ulong> expired = new List<ulong>();
    readonly List<Vector3> sorted = new List<Vector3>();

    public int Count => samples.Count;

    public void Clear() => samples.Clear();

    /// <summary>同一個 id 只算一票，位置以最新的為準。</summary>
    public void Add(ulong id, Vector3 position, float time)
    {
        samples[id] = new Sample { position = position, time = time };
    }

    public bool TryEstimate(float now, out float height)
    {
        height = 0f;
        expired.Clear();
        sorted.Clear();
        foreach (var kv in samples)
        {
            if (now - kv.Value.time > maxAge) expired.Add(kv.Key);
            else sorted.Add(kv.Value.position);
        }
        foreach (var id in expired) samples.Remove(id);

        int n = sorted.Count;
        if (n < minPoints) return false;
        sorted.Sort((a, b) => a.y.CompareTo(b.y));

        int need = Mathf.Max(minPoints, Mathf.CeilToInt(n * minShare));

        // 合格的視窗裡，點數最多的是多少
        int best = 0;
        for (int lo = 0, hi = 0; lo < n; lo++)
        {
            while (hi < n && sorted[hi].y - sorted[lo].y <= window) hi++;
            int count = hi - lo;
            if (count >= need && count > best && IsSpread(lo, hi)) best = count;
        }
        if (best == 0) return false;

        // 由低往高找第一堆點數夠多的，再在它附近取最密的位置
        int threshold = Mathf.Max(need, Mathf.CeilToInt(best * lowerPreference));
        int pickLo = -1, pickHi = -1;
        for (int lo = 0, hi = 0; lo < n; lo++)
        {
            while (hi < n && sorted[hi].y - sorted[lo].y <= window) hi++;
            if (pickLo >= 0 && sorted[lo].y - sorted[pickLo].y > window) break;
            int count = hi - lo;
            if (count < threshold || !IsSpread(lo, hi)) continue;
            if (pickLo < 0 || count > pickHi - pickLo) { pickLo = lo; pickHi = hi; }
        }
        if (pickLo < 0) return false;

        height = sorted[(pickLo + pickHi - 1) / 2].y; // 中位數，不受少數離群點影響
        return true;
    }

    /// <summary>這一堆點在水平面上是不是真的攤成一片（而不是一條線）。</summary>
    bool IsSpread(int lo, int hi)
    {
        int count = hi - lo;
        double mx = 0, mz = 0;
        for (int i = lo; i < hi; i++) { mx += sorted[i].x; mz += sorted[i].z; }
        mx /= count; mz /= count;
        double xx = 0, zz = 0, xz = 0;
        for (int i = lo; i < hi; i++)
        {
            double dx = sorted[i].x - mx, dz = sorted[i].z - mz;
            xx += dx * dx; zz += dz * dz; xz += dx * dz;
        }
        xx /= count; zz /= count; xz /= count;
        // 2x2 共變異矩陣較小的特徵值 = 較窄那一軸的變異數
        double half = (xx + zz) * 0.5;
        double diff = System.Math.Sqrt((xx - zz) * (xx - zz) * 0.25 + xz * xz);
        return half - diff >= minSpread * minSpread;
    }
}

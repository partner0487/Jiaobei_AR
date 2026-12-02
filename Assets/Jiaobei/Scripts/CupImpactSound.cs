using UnityEngine;

/// <summary>
/// 筊杯碰到地面或另一片時發出木頭「喀」聲，撞得越用力越響。
/// 聲音是程式合成的（幾個快速衰減的共振頻率 + 起音的雜訊），不需要音檔。
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class CupImpactSound : MonoBehaviour
{
    [Tooltip("低於這個撞擊速度（m/s）不發聲")]
    public float minImpactSpeed = 0.25f;
    [Tooltip("達到這個撞擊速度（m/s）時音量最大")]
    public float fullVolumeSpeed = 3f;
    [Range(0f, 1f)] public float maxVolume = 0.9f;
    [Tooltip("同一片筊兩次聲音的最短間隔（秒），避免滾動時連續爆音")]
    public float cooldown = 0.04f;

    /// <summary>這片筊發出過幾次聲音（除錯用）</summary>
    public int PlayCount { get; private set; }

    static AudioClip sharedClip;
    AudioSource source;
    float lastPlayTime = -1f;

    void Awake()
    {
        source = gameObject.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 1f; // 3D：聲音從筊杯落下的位置傳來
        source.rolloffMode = AudioRolloffMode.Logarithmic;
        source.minDistance = 0.4f;
        source.maxDistance = 6f;
        source.dopplerLevel = 0f;
        source.clip = sharedClip != null ? sharedClip : (sharedClip = CreateKnockClip());
    }

    void OnCollisionEnter(Collision collision)
    {
        float speed = collision.relativeVelocity.magnitude;
        if (speed < minImpactSpeed || Time.time - lastPlayTime < cooldown) return;
        lastPlayTime = Time.time;

        float t = Mathf.InverseLerp(minImpactSpeed, fullVolumeSpeed, speed);
        source.pitch = Random.Range(0.9f, 1.15f) * (collision.rigidbody != null ? 1.12f : 1f); // 兩片互撞聲音較清脆
        source.PlayOneShot(sharedClip, maxVolume * Mathf.Lerp(0.15f, 1f, t * t));
        PlayCount++;
    }

    static AudioClip CreateKnockClip()
    {
        const int rate = 44100;
        const float length = 0.22f;
        int n = Mathf.CeilToInt(rate * length);
        var data = new float[n];
        // 硬木的幾個共振模態：頻率 (Hz)、振幅、衰減速度
        var modes = new (float f, float a, float d)[]
        {
            (480f, 0.55f, 38f), (1240f, 0.35f, 55f), (2310f, 0.22f, 80f), (3650f, 0.12f, 120f)
        };
        var rng = new System.Random(7);
        for (int i = 0; i < n; i++)
        {
            float time = (float)i / rate;
            float s = 0f;
            foreach (var m in modes)
                s += m.a * Mathf.Exp(-m.d * time) * Mathf.Sin(2f * Mathf.PI * m.f * time);
            // 起音的短促雜訊，讓聲音有「敲擊」感
            float click = (float)(rng.NextDouble() * 2.0 - 1.0) * Mathf.Exp(-900f * time) * 0.6f;
            float attack = Mathf.Clamp01(time / 0.0008f);
            data[i] = Mathf.Clamp((s + click) * attack, -1f, 1f) * 0.8f;
        }
        var clip = AudioClip.Create("WoodKnock", n, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }
}

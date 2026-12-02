using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 擲筊畫面：依 ThrowCup 的狀態切換按鈕、提示與結果卡。
/// UI 物件由 Jiaobei > Build UI 產生，也可以自己在場景中調整。
/// </summary>
public class JiaobeiUI : MonoBehaviour
{
    public ThrowCup cup;

    [Header("Buttons")]
    public Button throwButton;
    public Button resetButton;

    [Header("Status")]
    public CanvasGroup statusPill;
    public TMP_Text statusText;

    [Header("Result card")]
    public CanvasGroup resultCard;
    public TMP_Text resultTitle;
    public TMP_Text resultSubtitle;
    public TMP_Text streakText;

    [Header("Colors")]
    public Color shengColor = new Color(0.98f, 0.78f, 0.27f); // 金
    public Color xiaoColor = new Color(1f, 0.62f, 0.45f);     // 橘紅
    public Color yinColor = new Color(0.62f, 0.70f, 0.86f);   // 灰藍
    public Color invalidColor = new Color(0.85f, 0.85f, 0.85f);

    [Header("Feedback")]
    public bool vibrateOnResult = true;

    int shengStreak;
    Coroutine cardAnim, pillAnim;

    void Awake()
    {
        if (cup == null) cup = FindAnyObjectByType<ThrowCup>();
        throwButton.onClick.AddListener(() => cup.Throw());
        resetButton.onClick.AddListener(() => cup.ResetCup());
    }

    void OnEnable()
    {
        cup.OnStateChanged += HandleState;
        cup.OnResult += HandleResult;
    }

    void OnDisable()
    {
        cup.OnStateChanged -= HandleState;
        cup.OnResult -= HandleResult;
    }

    void Start()
    {
        SetCard(false, instant: true);
        HandleState(cup.State);
    }

    void HandleState(ThrowState state)
    {
        throwButton.gameObject.SetActive(state == ThrowState.Ready || state == ThrowState.Scanning);
        throwButton.interactable = state == ThrowState.Ready;
        resetButton.gameObject.SetActive(state == ThrowState.Result);

        switch (state)
        {
            case ThrowState.Scanning:
                SetCard(false);
                ShowStatus("慢慢移動手機，掃描地面或桌面");
                break;
            case ThrowState.Ready:
                SetCard(false);
                ShowStatus(shengStreak > 0 ? StreakLine() : "鏡頭對準地面，心中默念問題後擲筊");
                break;
            case ThrowState.Flying:
                SetCard(false);
                ShowStatus(null);
                break;
            case ThrowState.Result:
                ShowStatus(null);
                break;
        }
    }

    void HandleResult(JiaobeiResult result)
    {
        string title, subtitle;
        Color color;
        switch (result)
        {
            case JiaobeiResult.Sheng:
                shengStreak++;
                title = "聖筊"; subtitle = "一平一凸・神明應允"; color = shengColor;
                break;
            case JiaobeiResult.Xiao:
                shengStreak = 0;
                title = "笑筊"; subtitle = "兩面皆平・神明笑而不答，請再請示"; color = xiaoColor;
                break;
            case JiaobeiResult.Yin:
                shengStreak = 0;
                title = "陰筊"; subtitle = "兩面皆凸・神明不同意"; color = yinColor;
                break;
            case JiaobeiResult.Standing:
                title = "立筊"; subtitle = "筊杯立起來了，請再擲一次"; color = invalidColor;
                break;
            default:
                title = "再擲一次"; subtitle = "筊杯掉出去了"; color = invalidColor;
                break;
        }

        resultTitle.text = title;
        resultTitle.color = color;
        resultSubtitle.text = subtitle;
        streakText.text = shengStreak > 0 ? StreakLine() : "";
        streakText.gameObject.SetActive(shengStreak > 0);
        SetCard(true);

#if UNITY_ANDROID || UNITY_IOS
        if (vibrateOnResult) Handheld.Vibrate();
#endif
    }

    string StreakLine()
    {
        if (shengStreak >= 3) return $"連續 {shengStreak} 次聖筊・神明確認";
        string dots = new string('●', shengStreak) + new string('○', 3 - shengStreak);
        return $"連續聖筊 {dots}";
    }

    // ---------- 動畫 ----------

    void ShowStatus(string message)
    {
        if (statusPill == null) return;
        if (!string.IsNullOrEmpty(message)) statusText.text = message;
        Restart(ref pillAnim, Fade(statusPill, !string.IsNullOrEmpty(message), 0.2f, 1f));
    }

    void SetCard(bool visible, bool instant = false)
    {
        if (resultCard == null) return;
        if (instant)
        {
            resultCard.alpha = visible ? 1f : 0f;
            resultCard.gameObject.SetActive(visible);
            return;
        }
        if (!visible && !resultCard.gameObject.activeSelf) return;
        Restart(ref cardAnim, Fade(resultCard, visible, visible ? 0.35f : 0.15f, visible ? 0.85f : 1f));
    }

    void Restart(ref Coroutine handle, IEnumerator routine)
    {
        if (handle != null) StopCoroutine(handle);
        handle = StartCoroutine(routine);
    }

    static IEnumerator Fade(CanvasGroup group, bool show, float duration, float fromScale)
    {
        var t = group.transform;
        float startAlpha = group.alpha;
        float endAlpha = show ? 1f : 0f;
        if (show) group.gameObject.SetActive(true);

        for (float time = 0f; time < duration; time += Time.unscaledDeltaTime)
        {
            float k = time / duration;
            float ease = 1f - Mathf.Pow(1f - k, 3f); // easeOutCubic
            group.alpha = Mathf.Lerp(startAlpha, endAlpha, ease);
            if (show) t.localScale = Vector3.one * Mathf.LerpUnclamped(fromScale, 1f, EaseOutBack(k));
            yield return null;
        }

        group.alpha = endAlpha;
        t.localScale = Vector3.one;
        if (!show) group.gameObject.SetActive(false);
    }

    static float EaseOutBack(float x)
    {
        const float c1 = 1.70158f, c3 = c1 + 1f;
        return 1f + c3 * Mathf.Pow(x - 1f, 3f) + c1 * Mathf.Pow(x - 1f, 2f);
    }
}

using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 挡板上方的连击与判定面板。子物体在运行时生成，场景中只需放置带 RectTransform 的空物体。
/// </summary>
[RequireComponent(typeof(RectTransform))]
public class JudgementDisplay : MonoBehaviour
{
    [SerializeField] private TMP_FontAsset font;

    [Header("Panel")]
    [SerializeField] private Color panelColor = new Color(0.1f, 0.13f, 0.18f, 0.92f);

    [Header("Text")]
    [SerializeField] private Color labelColor = new Color(0.62f, 0.7f, 0.78f, 0.5f);
    [SerializeField] private Color comboColor = new Color(0.9f, 0.94f, 0.97f, 0.88f);
    [SerializeField] private Color comboZeroColor = new Color(0.9f, 0.94f, 0.97f, 0.08f);
    [SerializeField] private Color timingColor = new Color(0.68f, 0.74f, 0.8f, 0.75f);

    [Header("Judgement Colors")]
    [SerializeField] private Color perfectColor = new Color(1f, 0.83f, 0.38f);
    [SerializeField] private Color greatColor = new Color(0.47f, 0.93f, 0.62f);
    [SerializeField] private Color goodColor = new Color(0.42f, 0.7f, 1f);
    [SerializeField] private Color missColor = new Color(1f, 0.38f, 0.42f);

    [Header("Timing")]
    [SerializeField] private float judgementHoldTime = 0.35f;
    [SerializeField] private float judgementFadeTime = 0.3f;

    private TextMeshProUGUI comboText;
    private TextMeshProUGUI judgementText;
    private CanvasGroup judgementGroup;
    private Texture2D panelTexture;
    private float judgementShownAt = float.NegativeInfinity;
    private ScoreManager subscribedManager;

    private void Awake()
    {
        BuildPanel();
        SetCombo(0);
        judgementGroup.alpha = 0f;
    }

    private void Start()
    {
        Subscribe();
    }

    private void OnDestroy()
    {
        if (subscribedManager != null)
            subscribedManager.Judged -= OnJudged;
        if (panelTexture != null)
            Destroy(panelTexture);
    }

    private void Update()
    {
        if (subscribedManager == null)
            Subscribe();

        float elapsed = Time.unscaledTime - judgementShownAt;
        judgementGroup.alpha = elapsed <= judgementHoldTime
            ? 1f
            : 1f - Mathf.Clamp01((elapsed - judgementHoldTime) / judgementFadeTime);
    }

    private void Subscribe()
    {
        if (ScoreManager.Instance == null)
            return;
        subscribedManager = ScoreManager.Instance;
        subscribedManager.Judged += OnJudged;
        SetCombo(subscribedManager.Combo);
    }

    private void OnJudged(NoteJudgement judgement, double? timingError)
    {
        SetCombo(subscribedManager.Combo);

        string word = $"<color=#{ColorUtility.ToHtmlStringRGBA(GetJudgementColor(judgement))}>{judgement.ToString().ToUpperInvariant()}</color>";
        if (judgement != NoteJudgement.Miss && timingError.HasValue)
            word += $"<space=0.7em><size=58%><color=#{ColorUtility.ToHtmlStringRGBA(timingColor)}>{FormatTiming(timingError.Value)}</color></size>";
        judgementText.text = word;
        judgementShownAt = Time.unscaledTime;
    }

    private static string FormatTiming(double errorInSeconds)
    {
        int milliseconds = (int)System.Math.Round(errorInSeconds * 1000.0);
        if (milliseconds == 0)
            return "0ms";
        // 误差 = 按键时间 - 音符时间，负数表示提前。
        return milliseconds < 0 ? $"EARLY {milliseconds}ms" : $"LATE +{milliseconds}ms";
    }

    private Color GetJudgementColor(NoteJudgement judgement)
    {
        switch (judgement)
        {
            case NoteJudgement.Perfect: return perfectColor;
            case NoteJudgement.Great: return greatColor;
            case NoteJudgement.Good: return goodColor;
            default: return missColor;
        }
    }

    private void SetCombo(int combo)
    {
        comboText.text = combo.ToString();
        comboText.color = combo > 0 ? comboColor : comboZeroColor;
    }

    private void BuildPanel()
    {
        RawImage background = CreateChild("Background", transform).gameObject.AddComponent<RawImage>();
        panelTexture = CreatePanelTexture();
        background.texture = panelTexture;
        background.color = panelColor;
        background.raycastTarget = false;
        Stretch(background.rectTransform);

        TextMeshProUGUI label = CreateText("Combo Label", transform, 22f, FontStyles.Normal, new Vector2(0f, 0.74f), new Vector2(1f, 0.92f));
        label.text = "COMBO";
        label.characterSpacing = 28f;
        label.color = labelColor;

        comboText = CreateText("Combo Count", transform, 76f, FontStyles.Italic, new Vector2(0f, 0.3f), new Vector2(1f, 0.78f));

        RectTransform judgementRow = CreateChild("Judgement", transform);
        judgementRow.anchorMin = new Vector2(0f, 0.06f);
        judgementRow.anchorMax = new Vector2(1f, 0.32f);
        judgementRow.offsetMin = judgementRow.offsetMax = Vector2.zero;
        judgementGroup = judgementRow.gameObject.AddComponent<CanvasGroup>();
        judgementGroup.blocksRaycasts = false;
        judgementGroup.interactable = false;
        judgementText = CreateText("Judgement Text", judgementRow, 30f, FontStyles.Italic, Vector2.zero, Vector2.one);
        judgementText.characterSpacing = 8f;
        judgementText.richText = true;
    }

    private TextMeshProUGUI CreateText(string objectName, Transform parent, float size, FontStyles style,
        Vector2 anchorMin, Vector2 anchorMax)
    {
        RectTransform rect = CreateChild(objectName, parent);
        rect.anchorMin = anchorMin;
        rect.anchorMax = anchorMax;
        rect.offsetMin = rect.offsetMax = Vector2.zero;

        TextMeshProUGUI text = rect.gameObject.AddComponent<TextMeshProUGUI>();
        if (font != null)
            text.font = font;
        text.fontSize = size;
        text.fontStyle = style;
        text.alignment = TextAlignmentOptions.Center;
        text.enableWordWrapping = false;
        text.overflowMode = TextOverflowModes.Overflow;
        text.raycastTarget = false;
        return text;
    }

    private static RectTransform CreateChild(string objectName, Transform parent)
    {
        GameObject child = new GameObject(objectName, typeof(RectTransform));
        child.layer = parent.gameObject.layer;
        RectTransform rect = (RectTransform)child.transform;
        rect.SetParent(parent, false);
        return rect;
    }

    private static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
    }

    private static Texture2D CreatePanelTexture()
    {
        // 横向两侧和上下边缘平滑淡出，底部略亮，使面板与挡板衔接而不是一块硬边矩形。
        const int width = 256;
        const int height = 96;
        Texture2D texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
        {
            name = "Judgement Panel Gradient",
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear
        };
        Color32[] pixels = new Color32[width * height];
        for (int y = 0; y < height; y++)
        {
            float v = y / (height - 1f);
            float edgeY = 1f - SmoothEdge(0.3f, 1f, Mathf.Abs(v * 2f - 1f));
            byte shade = (byte)(Mathf.Lerp(1f, 0.7f, v) * 255f);
            for (int x = 0; x < width; x++)
            {
                float u = x / (width - 1f);
                float edgeX = 1f - SmoothEdge(0.45f, 1f, Mathf.Abs(u * 2f - 1f));
                pixels[y * width + x] = new Color32(shade, shade, shade, (byte)(edgeX * edgeY * 255f));
            }
        }
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        return texture;
    }

    // Mathf.SmoothStep 是在两个值之间插值，不是 0 到 1 的边缘曲线，所以这里自己实现。
    private static float SmoothEdge(float edge0, float edge1, float x)
    {
        float t = Mathf.Clamp01((x - edge0) / (edge1 - edge0));
        return t * t * (3f - 2f * t);
    }
}

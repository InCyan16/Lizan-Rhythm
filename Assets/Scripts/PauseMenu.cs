using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// ESC 暂停游戏并显示暂停面板。面板中的难度切换条会复制 Retry 按钮的外观在运行时生成，
/// 切换难度或点 Retry 都会重新加载场景，从头开始这首歌。
/// </summary>
public class PauseMenu : MonoBehaviour
{
    [SerializeField] private GameObject pausePanel;
    [SerializeField] private Button continueButton;
    [SerializeField] private Button retryButton;
    [SerializeField] private MidiFileImporter midiFileImporter;
    [Tooltip("曲名文本；会在曲名后附加当前难度。")]
    [SerializeField] private TextMeshProUGUI songTitleText;
    [Tooltip("难度切换条相对 Retry 按钮的位置偏移")]
    [SerializeField] private Vector2 difficultySelectorOffset = new Vector2(0f, -305f);

    private TextMeshProUGUI difficultyLabel;
    private bool isPaused;

    public bool IsPaused => isPaused;

    private void Start()
    {
        if (pausePanel != null)
            pausePanel.SetActive(false);
        if (continueButton != null)
            continueButton.onClick.AddListener(Resume);
        if (retryButton != null)
        {
            retryButton.onClick.AddListener(Restart);
            CreateDifficultySelector();
        }
        ShowDifficultyInTitle();
    }

    private void Update()
    {
        // 暂停中再次按 ESC 不做任何事，只能点 Continue 继续。
        if (!isPaused && GameKeyboard.GetKeyDown(KeyCode.Escape))
            Pause();
    }

    public void Pause()
    {
        isPaused = true;
        if (SongManager.Instance != null && SongManager.Instance.audioSource != null)
            SongManager.Instance.audioSource.Pause();
        Time.timeScale = 0f;
        if (pausePanel != null)
            pausePanel.SetActive(true);
    }

    public void Resume()
    {
        isPaused = false;
        if (pausePanel != null)
            pausePanel.SetActive(false);
        Time.timeScale = 1f;
        if (SongManager.Instance != null && SongManager.Instance.audioSource != null)
            SongManager.Instance.audioSource.UnPause();
    }

    public void Restart()
    {
        Time.timeScale = 1f;
        Scene scene = SceneManager.GetActiveScene();
#if UNITY_EDITOR
        if (scene.buildIndex < 0)
        {
            // 场景未加入 Build Settings 时，编辑器内按路径重新加载。
            UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(
                scene.path, new LoadSceneParameters(LoadSceneMode.Single));
            return;
        }
#endif
        SceneManager.LoadScene(scene.buildIndex);
    }

    private void ChangeDifficulty(int step)
    {
        if (midiFileImporter == null || midiFileImporter.difficulties.Count == 0)
            return;

        int count = midiFileImporter.difficulties.Count;
        int current = Mathf.Max(0, midiFileImporter.CurrentDifficulty);
        MidiFileImporter.SelectDifficulty(((current + step) % count + count) % count);
        Restart();
    }

    private void CreateDifficultySelector()
    {
        if (midiFileImporter == null || midiFileImporter.difficulties.Count == 0)
            return;

        // 复制 Retry 按钮作为底板，保持与其他按钮一致的外观。
        RectTransform template = (RectTransform)retryButton.transform;
        GameObject selector = Instantiate(retryButton.gameObject, template.parent);
        selector.name = "Difficulty Selector";
        RectTransform selectorRect = (RectTransform)selector.transform;
        selectorRect.anchoredPosition = template.anchoredPosition + difficultySelectorOffset;

        Button selectorButton = selector.GetComponent<Button>();
        Graphic background = selectorButton.targetGraphic;
        ColorBlock colors = selectorButton.colors;
        DestroyImmediate(selectorButton);

        difficultyLabel = selector.GetComponentInChildren<TextMeshProUGUI>(true);
        if (difficultyLabel != null)
            difficultyLabel.text = midiFileImporter.CurrentDifficultyName;

        CreateArrow(selectorRect, background, colors, "<", 0f, -1);
        CreateArrow(selectorRect, background, colors, ">", 0.5f, 1);
    }

    private void CreateArrow(RectTransform parent, Graphic background, ColorBlock colors, string symbol,
        float anchorMinX, int step)
    {
        // 左右两半各是一个透明点击区域，悬停时着色整块底板。
        GameObject arrow = new GameObject(step < 0 ? "Previous" : "Next", typeof(RectTransform));
        RectTransform rect = (RectTransform)arrow.transform;
        rect.SetParent(parent, false);
        rect.anchorMin = new Vector2(anchorMinX, 0f);
        rect.anchorMax = new Vector2(anchorMinX + 0.5f, 1f);
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;

        Image hitArea = arrow.AddComponent<Image>();
        hitArea.color = Color.clear;

        Button button = arrow.AddComponent<Button>();
        button.targetGraphic = background != null ? background : hitArea;
        button.colors = colors;
        button.onClick.AddListener(() => ChangeDifficulty(step));

        if (difficultyLabel == null)
            return;
        TextMeshProUGUI text = Instantiate(difficultyLabel, rect);
        text.name = "Arrow";
        text.text = symbol;
        text.raycastTarget = false;
        text.alignment = step < 0 ? TextAlignmentOptions.MidlineLeft : TextAlignmentOptions.MidlineRight;
        RectTransform textRect = text.rectTransform;
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = new Vector2(step < 0 ? 60f : 0f, 0f);
        textRect.offsetMax = new Vector2(step < 0 ? 0f : -60f, 0f);
    }

    private void ShowDifficultyInTitle()
    {
        if (songTitleText == null || midiFileImporter == null || string.IsNullOrEmpty(midiFileImporter.CurrentDifficultyName))
            return;

        string title = songTitleText.text;
        string trimmed = title.TrimEnd();
        songTitleText.enableWordWrapping = false;
        songTitleText.text = trimmed + " <size=60%>· " + midiFileImporter.CurrentDifficultyName + "</size>" +
                             title.Substring(trimmed.Length);
    }
}

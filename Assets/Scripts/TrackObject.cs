using System.Collections.Generic;
using TMPro;
using UnityEngine;

public class TrackObject : MonoBehaviour
{
    [SerializeField] private MidiFileImporter midiFileImporter;
    [Tooltip("该 Lane 在 NoteSpawner 中的生成点索引")]
    [SerializeField] private int trackIndex;
    [Tooltip("读取 MidiFileImporter.midiTracks 中的哪条轨道（按 pitch 从高到低，最高为 0）；-1 表示与 trackIndex 相同")]
    [SerializeField] private int midiTrackIndex = -1;
    [SerializeField] private int noteTheme;
    [SerializeField] private NoteSpawner noteSpawner;
    [SerializeField] private Transform noteMissLine;
    [Tooltip("侧轨判定线；设置后音符按主轨的速度和判定位置规则移动，留空则从生成点直接走到 Miss 线。")]
    [SerializeField] private Transform judgeLine;
    [SerializeField] private KeyCode trackKey;
    [SerializeField] private GameObject trackEffect;
    [Tooltip("成功击打时显示相对标准时间的误差（已包含音符偏移和输入延迟）")]
    [SerializeField] private TextMeshProUGUI timingErrorText;
    [Header("Judgement Effect Materials")]
    [SerializeField] private Material perfectMaterial;
    [SerializeField] private Material greatMaterial;
    [SerializeField] private Material goodMaterial;
    [SerializeField] private Material missMaterial;
    [Tooltip("短按时特效的最短显示时间（秒）")]
    [SerializeField, Min(0f)] private float trackEffectDuration = 0.1f;
    [Header("Debug")]
    [Tooltip("开启后自动击打普通音符，并自动按住长音符直到结束")]
    [SerializeField] private bool autoHit;

    public GameObject notePrefab;

    private readonly List<double> timeStamps = new List<double>();
    private readonly List<MidiLongNote> longNoteTimeStamps = new List<MidiLongNote>();
    private readonly List<ScheduledNote> scheduledNotes = new List<ScheduledNote>();
    private readonly List<NoteObject> notes = new List<NoteObject>();
    private readonly List<int> heldNoteIndices = new List<int>();

    private int spawnIndex;
    private int inputIndex;
    private bool timestampsReady;
    private float trackEffectEndTime;
    private bool judgementEffectTriggered;
    private MeshRenderer[] trackEffectRenderers;

    private void OnEnable()
    {
#if !UNITY_EDITOR
        // 打包版默认手动游玩，演示时可用 -autoplay 启动。
        autoHit = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-autoplay") >= 0;
#endif
        trackEffectEndTime = float.NegativeInfinity;
        judgementEffectTriggered = false;
        trackEffectRenderers = trackEffect != null
            ? trackEffect.GetComponentsInChildren<MeshRenderer>(true)
            : new MeshRenderer[0];
        SetTrackEffectActive(false);
    }

    private void OnDisable()
    {
        trackEffectEndTime = float.NegativeInfinity;
        judgementEffectTriggered = false;
        SetTrackEffectActive(false);
    }

    private void LateUpdate()
    {
        bool autoHolding = autoHit && heldNoteIndices.Count > 0 &&
            SongManager.Instance != null && SongManager.Instance.audioSource != null &&
            SongManager.Instance.audioSource.isPlaying;
        UpdateTrackEffect(GameKeyboard.GetKeyDown(trackKey) || judgementEffectTriggered,
            GameKeyboard.GetKey(trackKey) || autoHolding);
        judgementEffectTriggered = false;
    }

    private void UpdateTrackEffect(bool keyDown, bool keyHeld)
    {
        if (keyDown)
            trackEffectEndTime = Time.unscaledTime + trackEffectDuration;

        SetTrackEffectActive(keyDown || keyHeld || Time.unscaledTime < trackEffectEndTime);
    }

    private void SetTrackEffectActive(bool active)
    {
        if (trackEffect != null && trackEffect.activeSelf != active)
            trackEffect.SetActive(active);
    }

    private void ShowJudgementEffect(NoteJudgement judgement)
    {
        Material material;
        switch (judgement)
        {
            case NoteJudgement.Perfect: material = perfectMaterial; break;
            case NoteJudgement.Great: material = greatMaterial; break;
            case NoteJudgement.Good: material = goodMaterial; break;
            case NoteJudgement.Miss: material = missMaterial; break;
            default: return;
        }

        if (material != null && trackEffectRenderers != null)
        {
            foreach (MeshRenderer effectRenderer in trackEffectRenderers)
            {
                if (effectRenderer != null)
                    effectRenderer.sharedMaterial = material;
            }
        }

        // Judgements (including unattended misses) keep the effect visible without input.
        judgementEffectTriggered = true;
        trackEffectEndTime = Time.unscaledTime + trackEffectDuration;
        SetTrackEffectActive(true);
    }

    private sealed class ScheduledNote
    {
        public double startTime;
        public MidiLongNote longNote;
        public NoteJudgement judgement;
    }

    private void Start()
    {
        if (noteMissLine == null)
        {
            Debug.LogError($"Lane ({name}): noteMissLine is not assigned.", this);
            return;
        }

        InitializeTimestamps();
    }

    private void InitializeTimestamps()
    {
        int sourceIndex = midiTrackIndex >= 0 ? midiTrackIndex : trackIndex;
        if (midiFileImporter == null || sourceIndex < 0 || sourceIndex >= midiFileImporter.midiTracks.Count)
        {
            Debug.LogError($"Lane ({name}): MIDI导入器或 MIDI 轨道索引 {sourceIndex} 无效");
            return;
        }

        MidiTrack track = midiFileImporter.midiTracks[sourceIndex];
        timeStamps.Clear();
        longNoteTimeStamps.Clear();
        scheduledNotes.Clear();
        notes.Clear();
        heldNoteIndices.Clear();
        spawnIndex = 0;
        inputIndex = 0;

        foreach (MidiNote note in track.notes)
        {
            if (note.isNoteOn)
                timeStamps.Add(note.timeInSeconds);
        }
        timeStamps.Sort();
        longNoteTimeStamps.AddRange(track.longNotes);
        longNoteTimeStamps.Sort((a, b) => a.startTimeInSeconds.CompareTo(b.startTimeInSeconds));

        foreach (double timestamp in timeStamps)
            scheduledNotes.Add(new ScheduledNote { startTime = timestamp });
        foreach (MidiLongNote note in longNoteTimeStamps)
            scheduledNotes.Add(new ScheduledNote { startTime = note.startTimeInSeconds, longNote = note });
        scheduledNotes.Sort((a, b) => a.startTime.CompareTo(b.startTime));

        foreach (ScheduledNote note in scheduledNotes)
            notes.Add(null);

        timestampsReady = true;
        Debug.Log($"Lane ({name}): 已绑定轨道 [{sourceIndex}] \"{track.trackName}\"，" +
                  $"{timeStamps.Count} 个普通音符，{longNoteTimeStamps.Count} 个长音符");
    }

    private void Update()
    {
        bool keyDown = GameKeyboard.GetKeyDown(trackKey);
        bool keyHeld = GameKeyboard.GetKey(trackKey);

        if (!timestampsReady || scheduledNotes.Count == 0 || noteSpawner == null)
            return;
        if (SongManager.Instance == null || SongManager.Instance.audioSource == null ||
            !SongManager.Instance.audioSource.isPlaying)
            return;

        double audioTime = SongManager.Instance.GetInputAudioTime();
        float fallingTime = SongManager.Instance.GetNoteFallingTime();
        double margin = ScoreManager.GoodWindow;
        double trackFallTime = noteSpawner.GetFallTime(trackIndex, fallingTime, margin, noteMissLine, judgeLine);

        // 同一帧内可能有多个音符需要生成，普通音符和长音符按开始时间统一排序。
        while (spawnIndex < scheduledNotes.Count &&
               audioTime >= scheduledNotes[spawnIndex].startTime - trackFallTime)
        {
            ScheduledNote scheduled = scheduledNotes[spawnIndex];
            notes[spawnIndex] = scheduled.longNote == null
                ? noteSpawner.SpawnNewNote(trackIndex, noteTheme, scheduled.startTime, fallingTime, margin,
                    noteMissLine, judgeLine)
                : noteSpawner.SpawnNewLongNote(trackIndex, noteTheme, scheduled.startTime,
                    scheduled.longNote.endTimeInSeconds, fallingTime, margin, noteMissLine, judgeLine);
            spawnIndex++;
        }

        ProcessInput(audioTime, keyDown, keyHeld, GameKeyboard.GetKeyUp(trackKey));
    }

    private void ProcessInput(double audioTime, bool keyDown, bool keyHeld, bool keyUp)
    {
        // 即使所有音符的头部已经判定完，仍需继续处理正在按住的尾部。
        ProcessHeldNotes(audioTime, keyHeld, keyUp);

        if (autoHit)
        {
            while (inputIndex < scheduledNotes.Count && audioTime >= scheduledNotes[inputIndex].startTime)
            {
                StartNote(inputIndex, NoteJudgement.Perfect, 0.0);
                inputIndex++;
            }
            // 低帧率时，一帧可能同时跨过长音符的开始和结束。
            ProcessHeldNotes(audioTime, true, false);
            return;
        }

        // 一帧跳过所有已经错过的头部，避免它们阻塞当前可击打的音符。
        while (inputIndex < scheduledNotes.Count &&
               audioTime > scheduledNotes[inputIndex].startTime &&
               ScoreManager.JudgeTiming(audioTime - scheduledNotes[inputIndex].startTime) == NoteJudgement.Miss)
        {
            Miss(inputIndex);
            inputIndex++;
        }

        if (!keyDown || inputIndex >= scheduledNotes.Count)
            return;

        double timingError = audioTime - scheduledNotes[inputIndex].startTime;
        NoteJudgement judgement = ScoreManager.JudgeTiming(timingError);
        if (judgement != NoteJudgement.Miss)
        {
            StartNote(inputIndex, judgement, timingError);
            inputIndex++;
        }
    }

    private void StartNote(int index, NoteJudgement judgement, double timingError)
    {
        scheduledNotes[index].judgement = judgement;
        ShowTimingError(timingError);
        ReportCombo(judgement, timingError);

        if (scheduledNotes[index].longNote == null)
        {
            Hit(index);
            return;
        }

        LongNoteObject longNote = notes[index] as LongNoteObject;
        ShowJudgementEffect(judgement);
        if (longNote != null)
            longNote.BeginHold();
        heldNoteIndices.Add(index);
        // 长音符在尾部成功后才计分，按下头部不会提前计分。
    }

    private void ShowTimingError(double errorInSeconds)
    {
        if (timingErrorText == null)
            return;

        double milliseconds = System.Math.Round(System.Math.Abs(errorInSeconds) * 1000.0, 1);
        if (milliseconds == 0.0)
            timingErrorText.text = "Right hit! 0.0 ms";
        else
            timingErrorText.text = $"{(errorInSeconds < 0.0 ? "Earlier: " : "Later: ")} {milliseconds:F1} ms";
    }

    private void ProcessHeldNotes(double audioTime, bool keyHeld, bool keyUp)
    {
        for (int i = heldNoteIndices.Count - 1; i >= 0; i--)
        {
            int index = heldNoteIndices[i];
            double endTime = scheduledNotes[index].longNote.endTimeInSeconds;
            if (!autoHit && (keyUp || !keyHeld))
            {
                // 允许在结束时间的误差窗口内松手，提前松手则整条长音符 Miss。
                double tailError = audioTime - endTime;
                NoteJudgement tailJudgement = ScoreManager.JudgeTiming(tailError);
                if (tailJudgement != NoteJudgement.Miss)
                {
                    if ((int)tailJudgement > (int)scheduledNotes[index].judgement)
                        scheduledNotes[index].judgement = tailJudgement;
                    ReportCombo(tailJudgement, tailError);
                    Hit(index);
                }
                else
                    Miss(index);
            }
            else if (audioTime >= endTime)
            {
                // 持续按住到结束即成功，无需额外松手才能完成；没有松手动作，因此不显示偏差。
                ReportCombo(NoteJudgement.Perfect, null);
                Hit(index);
            }
            else
            {
                continue;
            }
            heldNoteIndices.RemoveAt(i);
        }
    }

    private void Hit(int index)
    {
        ShowJudgementEffect(scheduledNotes[index].judgement);
        if (index < notes.Count && notes[index] != null)
        {
            if (SongManager.Instance != null && SongManager.Instance.audioSource != null)
                notes[index].UpdatePosition(SongManager.Instance.GetInputAudioTime());
            notes[index].OnHit();
            notes[index] = null;
        }
        if (ScoreManager.Instance != null)
            ScoreManager.Instance.RecordJudgement(scheduledNotes[index].judgement);
    }

    private static void ReportCombo(NoteJudgement judgement, double? timingError)
    {
        if (ScoreManager.Instance != null)
            ScoreManager.Instance.RegisterComboJudgement(judgement, timingError);
    }

    private void Miss(int index)
    {
        ShowJudgementEffect(NoteJudgement.Miss);
        ReportCombo(NoteJudgement.Miss, null);
        if (ScoreManager.Instance != null)
            ScoreManager.Instance.RecordJudgement(NoteJudgement.Miss);
        if (index < notes.Count && notes[index] != null)
        {
            notes[index].OnMiss();
            notes[index] = null;
        }
    }
}

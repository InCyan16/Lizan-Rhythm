using System.Collections.Generic;
using UnityEngine;

public class NoteSpawner : MonoBehaviour
{
    [SerializeField] private List<GameObject> notePrefabs;
    [SerializeField] private List<Transform> noteSpawnPoints;
    [Tooltip("长音符连接体材质；留空时使用默认半透明材质。")]
    [SerializeField] private Material longNoteMaterial;
    [Tooltip("按 noteTheme 索引的长音符连接体材质；对应项为空时回退到 longNoteMaterial。")]
    [SerializeField] private List<Material> longNoteMaterials;

    [Header("Main Track Reference")]
    [Tooltip("参考主轨：所有轨道共用它的移动速度；提供判定线的侧轨照搬它在 noteTime 时相对判定线的位置。")]
    [SerializeField] private int referenceTrackIndex;
    [SerializeField] private Transform referenceJudgeLine;
    [SerializeField] private Transform referenceMissLine;
    [Tooltip("音符在 noteTime 时的中心相对判定线的距离（沿轨道朝生成点为正），不随 noteTime 变化。")]
    [SerializeField] private float judgeLineOffset = 0.0307f;

    private struct NotePath
    {
        public Vector3 spawn;
        public Vector3 hit;
        public double fallTime;
    }

    /// <summary>
    /// 该轨道音符从出现到抵达判定位置的时间。参考主轨恰好为 fallingTime，
    /// 其他轨道按各自从生成点到判定位置的距离换算，使六条轨道匀速且速度相同。
    /// </summary>
    public double GetFallTime(int trackIndex, float fallingTime, double missWindow, Transform noteMissLine,
        Transform judgeLine)
    {
        return GetNotePath(trackIndex, fallingTime, missWindow, noteMissLine, judgeLine).fallTime;
    }

    public NoteObject SpawnNewNote(int trackIndex, int prefabIndex, double noteTime, float fallingTime, double missWindow,
        Transform noteMissLine, Transform judgeLine = null)
    {
        NotePath path = GetNotePath(trackIndex, fallingTime, missWindow, noteMissLine, judgeLine);
        return CreateNote(prefabIndex, path, noteSpawnPoints[trackIndex].rotation, noteTime, missWindow);
    }

    public LongNoteObject SpawnNewLongNote(int trackIndex, int prefabIndex,
        double startTime, double endTime, float fallingTime, double missWindow, Transform noteMissLine,
        Transform judgeLine = null)
    {
        NotePath path = GetNotePath(trackIndex, fallingTime, missWindow, noteMissLine, judgeLine);
        Quaternion rotation = noteSpawnPoints[trackIndex].rotation;

        // 头尾按各自的时间沿同一路径移动；尾部在轮到它出发之前停在生成点并隐藏。
        NoteObject head = CreateNote(prefabIndex, path, rotation, startTime, missWindow);
        NoteObject tail = CreateNote(prefabIndex, path, rotation, endTime, missWindow);

        GameObject longNote = new GameObject("Long Note");
        longNote.layer = notePrefabs[prefabIndex].layer;
        longNote.transform.position = path.spawn;
        longNote.transform.SetParent(transform, true);
        head.transform.SetParent(longNote.transform, true);
        tail.transform.SetParent(longNote.transform, true);

        LongNoteObject noteObject = longNote.AddComponent<LongNoteObject>();
        noteObject.Initialize(head, tail, startTime, endTime, ResolveLongNoteMaterial(prefabIndex),
            path.spawn.x, path.fallTime);
        return noteObject;
    }

    private Material ResolveLongNoteMaterial(int prefabIndex)
    {
        if (longNoteMaterials != null &&
            prefabIndex >= 0 &&
            prefabIndex < longNoteMaterials.Count &&
            longNoteMaterials[prefabIndex] != null)
        {
            return longNoteMaterials[prefabIndex];
        }

        if (longNoteMaterial != null)
            return longNoteMaterial;

        return Resources.Load<Material>("Long Note Body");
    }

    private NotePath GetNotePath(int trackIndex, float fallingTime, double missWindow, Transform noteMissLine,
        Transform judgeLine)
    {
        Transform spawnPoint = noteSpawnPoints[trackIndex];
        NotePath path = new NotePath
        {
            spawn = spawnPoint.position,
            hit = GetHitPosition(spawnPoint, fallingTime, missWindow, noteMissLine, judgeLine),
            fallTime = fallingTime
        };

        if (referenceMissLine == null || fallingTime <= 0f)
            return path;

        Transform referenceSpawn = noteSpawnPoints[referenceTrackIndex];
        Vector3 referenceHit = GetHitPosition(referenceSpawn, fallingTime, missWindow, referenceMissLine, null);
        float referenceDistance = Vector3.Distance(referenceSpawn.position, referenceHit);
        if (referenceDistance > 1e-6f)
            path.fallTime = fallingTime * Vector3.Distance(path.spawn, path.hit) / referenceDistance;
        return path;
    }

    private Vector3 GetHitPosition(Transform spawnPoint, float fallingTime, double missWindow, Transform noteMissLine,
        Transform judgeLine)
    {
        Vector3 spawn = spawnPoint.position;
        if (referenceJudgeLine == null)
        {
            // 未配置判定线时，按 fallingTime + missWindow 内从生成点走到 Miss 线计算 noteTime 时的位置。
            // 各轨道沿 Z 轴排列，终点只取 Miss 线的 X 坐标。
            float travelTime = fallingTime + (float)missWindow;
            float hitFraction = travelTime > 0f ? fallingTime / travelTime : 1f;
            Vector3 miss = new Vector3(noteMissLine.position.x, spawn.y, spawn.z);
            return Vector3.Lerp(spawn, miss, hitFraction);
        }

        // 各轨道沿 -X 朝判定线移动；侧轨用自己的判定线，主轨共用参考判定线。
        float judgeX = judgeLine != null ? judgeLine.position.x : referenceJudgeLine.position.x;
        return new Vector3(judgeX + judgeLineOffset, spawn.y, spawn.z);
    }

    private NoteObject CreateNote(int prefabIndex, NotePath path, Quaternion rotation, double noteTime,
        double missWindow)
    {
        GameObject prefab = notePrefabs[prefabIndex];
        NoteObject noteObject = Instantiate(prefab, path.spawn, rotation).GetComponent<NoteObject>();
        noteObject.Initialize(path.spawn, path.hit, noteTime - path.fallTime, noteTime, noteTime + missWindow);

        if (SongManager.Instance != null && SongManager.Instance.audioSource != null)
            noteObject.UpdatePosition(SongManager.Instance.GetInputAudioTime());
        return noteObject;
    }
}

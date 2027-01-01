using UnityEngine;
using UnityEngine.Rendering;

public class LongNoteObject : NoteObject
{
    private static readonly int HeadCapId = Shader.PropertyToID("_HeadCap");

    private NoteObject head;
    private NoteObject tail;
    private Renderer[] headRenderers;
    private Renderer[] tailRenderers;
    private Mesh bodyMesh;
    private MeshRenderer bodyRenderer;
    private readonly Vector3[] vertices = new Vector3[12];
    private readonly Vector2[] uvs = new Vector2[12];
    private float trackEndX;
    private double fallTime;
    private float headCapV;
    private bool tailVisible = true;

    // 三个 X 截面各四个顶点：头部近端、头帽远端、尾部。两端封口加两段侧面。
    private static readonly int[] Triangles =
    {
        0, 2, 1, 0, 3, 2,
        8, 9, 10, 8, 10, 11,
        0, 4, 7, 0, 7, 3,
        1, 2, 6, 1, 6, 5,
        0, 1, 5, 0, 5, 4,
        3, 7, 6, 3, 6, 2,
        4, 8, 11, 4, 11, 7,
        5, 6, 10, 5, 10, 9,
        4, 5, 9, 4, 9, 8,
        7, 11, 10, 7, 10, 6
    };

    public double StartTime { get; private set; }
    public double EndTime { get; private set; }
    public bool IsHolding { get; private set; }

    /// <param name="trackEndX">轨道末端（生成点）的世界 X。尾部和连接体超出这里的部分不显示。</param>
    /// <param name="fallTime">该轨道音符从生成点走到判定位置的时间。</param>
    public void Initialize(NoteObject head, NoteObject tail, double startTime, double endTime, Material material,
        float trackEndX, double fallTime)
    {
        this.head = head;
        this.tail = tail;
        this.trackEndX = trackEndX;
        this.fallTime = fallTime;
        StartTime = startTime;
        EndTime = endTime;
        headRenderers = head.GetComponentsInChildren<Renderer>();
        tailRenderers = tail.GetComponentsInChildren<Renderer>();

        // 材质的 _HeadCap > 0 表示 Hold 贴图底部自带头部 Tap，此时不再绘制单独的头部音符。
        headCapV = material != null && material.HasProperty(HeadCapId)
            ? Mathf.Clamp01(material.GetFloat(HeadCapId))
            : 0f;
        if (headCapV > 0f)
            SetRenderingOff(headRenderers, true);

        GameObject body = new GameObject("Long Note Body");
        body.layer = gameObject.layer;
        body.transform.SetParent(transform, false);
        bodyMesh = new Mesh { name = "Long Note Body" };
        bodyMesh.MarkDynamic();
        bodyMesh.vertices = vertices;
        bodyMesh.uv = uvs;
        bodyMesh.triangles = Triangles;
        body.AddComponent<MeshFilter>().sharedMesh = bodyMesh;
        bodyRenderer = body.AddComponent<MeshRenderer>();
        bodyRenderer.sharedMaterial = material;
        bodyRenderer.shadowCastingMode = ShadowCastingMode.Off;
        bodyRenderer.receiveShadows = false;
        UpdateBody();
    }

    public void BeginHold()
    {
        if (IsHolding || head == null)
            return;

        IsHolding = true;
        head.HoldAt(head.GetPositionAtTime(StartTime));
        head.PlayHitEffect();
        UpdateBody();
    }

    protected override void LateUpdate()
    {
        if (head == null || tail == null)
            return;

        if (SongManager.Instance != null && SongManager.Instance.audioSource != null)
        {
            double audioTime = SongManager.Instance.GetInputAudioTime();
            head.UpdatePosition(audioTime);
            tail.UpdatePosition(audioTime);
        }

        // 使用同一帧的共享时间更新头尾，再重建连接体，不依赖脚本执行顺序。
        UpdateBody();
    }

    private void UpdateBody()
    {
        if (bodyMesh == null || head == null || tail == null)
            return;

        double now = SongManager.Instance != null && SongManager.Instance.audioSource != null
            ? SongManager.Instance.GetInputAudioTime()
            : StartTime - fallTime;
        // 尾部在轮到它出发之前停在生成点，连接体在轨道末端截断。
        bool tailMoving = tail.HasStartedMoving(now);

        Bounds headBounds = GetNoteBounds(head, headRenderers);
        Bounds tailBounds = GetNoteBounds(tail, tailRenderers);
        Matrix4x4 headToWorld = head.transform.localToWorldMatrix;
        float headMinX = headToWorld.MultiplyPoint3x4(new Vector3(headBounds.min.x, 0f, 0f)).x;
        float headMaxX = headToWorld.MultiplyPoint3x4(new Vector3(headBounds.max.x, 0f, 0f)).x;
        bool headLocalMinIsNear = headMinX <= headMaxX;
        float tailX = tail.transform.TransformPoint(tailBounds.center).x;

        // 有头帽时，连接体从头部 Tap 的近端开始；否则从头部中心开始。
        float nearLocalX;
        float capLocalX;
        if (headCapV > 0f)
        {
            nearLocalX = headLocalMinIsNear ? headBounds.min.x : headBounds.max.x;
            capLocalX = headLocalMinIsNear ? headBounds.max.x : headBounds.min.x;
        }
        else
        {
            nearLocalX = headBounds.center.x;
            capLocalX = headBounds.center.x;
        }
        float nearX = head.transform.TransformPoint(new Vector3(nearLocalX, 0f, 0f)).x;
        float capX = head.transform.TransformPoint(new Vector3(capLocalX, 0f, 0f)).x;

        // 贴图的 V 按时间分配：头帽占 [0, headCapV]，其余对应长条的完整持续时间。
        float farV = 1f;
        if (!tailMoving && EndTime > StartTime)
        {
            double visibleDuration = now + fallTime - StartTime;
            farV = headCapV + (1f - headCapV) * Mathf.Clamp01((float)(visibleDuration / (EndTime - StartTime)));
        }

        float farX = Mathf.Min(tailX, trackEndX);
        bool bodyVisible = farX > nearX + 0.0001f;
        if (capX > farX)
            capX = farX;
        float clippedCapX = Mathf.Min(capX, trackEndX);
        float capV = capX - nearX > 0.0001f
            ? headCapV * Mathf.Clamp01((clippedCapX - nearX) / (capX - nearX))
            : 0f;

        WriteCrossSection(head.transform, headBounds, nearLocalX, 0);
        WriteCrossSectionAtX(head.transform, headBounds, capX, 4);
        WriteCrossSection(tail.transform, tailBounds, tailBounds.center.x, 8);
        WriteCrossSectionUvs(0, 0f);
        WriteCrossSectionUvs(4, capV);
        WriteCrossSectionUvs(8, farV);

        bodyMesh.vertices = vertices;
        bodyMesh.uv = uvs;
        bodyMesh.RecalculateNormals();
        bodyMesh.RecalculateBounds();
        bodyRenderer.enabled = bodyVisible;
        SetTailVisible(tailMoving && tailX <= trackEndX + 0.0001f);
    }

    private void SetTailVisible(bool visible)
    {
        if (tailVisible == visible)
            return;
        tailVisible = visible;
        SetRenderingOff(tailRenderers, !visible);
    }

    private static void SetRenderingOff(Renderer[] renderers, bool off)
    {
        // forceRenderingOff 不改变 enabled，GetNoteBounds 仍能取到尺寸。
        foreach (Renderer renderer in renderers)
        {
            if (renderer != null)
                renderer.forceRenderingOff = off;
        }
    }

    private void WriteCrossSection(Transform noteTransform, Bounds bounds, float x, int offset)
    {
        // 在音符自身的局部空间切截面，再转换到连接体局部空间。
        // 绕 X 轴旋转时，四个角跟随音符旋转，不会被世界空间 AABB 扩大。
        Matrix4x4 noteToWorld = noteTransform.localToWorldMatrix;
        vertices[offset] = ToBodySpace(noteToWorld.MultiplyPoint3x4(new Vector3(x, bounds.min.y, bounds.min.z)));
        vertices[offset + 1] = ToBodySpace(noteToWorld.MultiplyPoint3x4(new Vector3(x, bounds.max.y, bounds.min.z)));
        vertices[offset + 2] = ToBodySpace(noteToWorld.MultiplyPoint3x4(new Vector3(x, bounds.max.y, bounds.max.z)));
        vertices[offset + 3] = ToBodySpace(noteToWorld.MultiplyPoint3x4(new Vector3(x, bounds.min.y, bounds.max.z)));
    }

    private void WriteCrossSectionAtX(Transform noteTransform, Bounds bounds, float worldX, int offset)
    {
        WriteCrossSection(noteTransform, bounds, bounds.center.x, offset);
        for (int i = offset; i < offset + 4; i++)
        {
            Vector3 world = transform.TransformPoint(vertices[i]);
            world.x = worldX;
            vertices[i] = ToBodySpace(world);
        }
    }

    private Vector3 ToBodySpace(Vector3 worldPoint)
    {
        // 轨道沿世界 X 移动，截面不得越过轨道末端。
        worldPoint.x = Mathf.Min(worldPoint.x, trackEndX);
        return transform.InverseTransformPoint(worldPoint);
    }

    private void WriteCrossSectionUvs(int offset, float v)
    {
        // Hold 贴图底边在靠近判定线的一端；音符局部 +Z 是屏幕左侧，因此 U 沿 -Z 增加。
        uvs[offset] = new Vector2(1f, v);
        uvs[offset + 1] = new Vector2(1f, v);
        uvs[offset + 2] = new Vector2(0f, v);
        uvs[offset + 3] = new Vector2(0f, v);
    }

    private static Bounds GetNoteBounds(NoteObject note, Renderer[] renderers)
    {
        bool hasSolidRenderer = false;
        foreach (Renderer renderer in renderers)
        {
            if (renderer != null && renderer.enabled && renderer.gameObject.activeInHierarchy &&
                !(renderer is ParticleSystemRenderer))
            {
                hasSolidRenderer = true;
                break;
            }
        }

        Bounds bounds = new Bounds();
        bool hasBounds = false;
        foreach (Renderer renderer in renderers)
        {
            if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy ||
                (hasSolidRenderer && renderer is ParticleSystemRenderer))
                continue;

            Bounds rendererBounds = renderer.localBounds;
            if (rendererBounds.size.sqrMagnitude <= 0.00000001f)
                continue;
            // 合并子 Renderer 时，也必须从其局部 bounds 出发。
            // 反向变换世界 AABB 无法恢复旋转前的宽高。
            Matrix4x4 rendererToNote = note.transform.worldToLocalMatrix * renderer.transform.localToWorldMatrix;
            Vector3 min = rendererBounds.min;
            Vector3 max = rendererBounds.max;
            for (int corner = 0; corner < 8; corner++)
            {
                Vector3 point = rendererToNote.MultiplyPoint3x4(new Vector3(
                    (corner & 1) == 0 ? min.x : max.x,
                    (corner & 2) == 0 ? min.y : max.y,
                    (corner & 4) == 0 ? min.z : max.z));
                if (!hasBounds)
                    bounds = new Bounds(point, Vector3.zero);
                else
                    bounds.Encapsulate(point);
                hasBounds = true;
            }
        }

        if (!hasBounds)
        {
            // 首帧粒子可能没有 bounds。使用局部单位尺寸，缩放由 Transform 统一处理。
            bounds = new Bounds(Vector3.zero, Vector3.one);
        }

        return bounds;
    }

    public override void OnHit()
    {
        if (tail != null)
        {
            tail.UpdatePosition(EndTime);
            tail.OnHit();
        }
        Destroy(gameObject);
    }

    public override void OnMiss()
    {
        if (head != null)
            head.OnMiss();
        if (tail != null)
            tail.OnMiss();
        Destroy(gameObject);
    }
}

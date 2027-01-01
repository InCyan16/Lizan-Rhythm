using UnityEngine;

public class NoteObject : MonoBehaviour
{
    [SerializeField] private GameObject hitVfx;

    private Vector3 _spawnPosition;
    private Vector3 _hitPosition;
    private double _moveStartTime;
    private double _hitTime;
    private double _missTime;
    private bool _isInitialized;

    /// <summary>
    /// 音符在 moveStartTime 位于生成点，在 hitTime 到达判定位置，之后以同样的速度继续走到 missTime。
    /// </summary>
    public void Initialize(Vector3 spawnPosition, Vector3 hitPosition,
        double moveStartTime, double hitTime, double missTime)
    {
        _spawnPosition = spawnPosition;
        _hitPosition = hitPosition;
        _moveStartTime = moveStartTime;
        _hitTime = hitTime;
        _missTime = missTime;
        _isInitialized = true;

        transform.position = _spawnPosition;
    }

    protected virtual void LateUpdate()
    {
        if (!_isInitialized || SongManager.Instance == null || SongManager.Instance.audioSource == null)
            return;

        UpdatePosition(SongManager.Instance.GetInputAudioTime());
    }

    /// <summary>音符是否已经离开生成点开始移动。</summary>
    public bool HasStartedMoving(double audioTime)
    {
        return audioTime >= _moveStartTime;
    }

    public Vector3 GetPositionAtTime(double audioTime)
    {
        // 使用与轨道判定相同的音频时钟，保持移动速度与帧率无关。
        double fallDuration = _hitTime - _moveStartTime;
        if (fallDuration <= 0.0)
            return _hitPosition;

        double clampedTime = System.Math.Min(System.Math.Max(audioTime, _moveStartTime), _missTime);
        float progress = (float)((clampedTime - _moveStartTime) / fallDuration);
        return Vector3.LerpUnclamped(_spawnPosition, _hitPosition, progress);
    }

    public void UpdatePosition(double audioTime)
    {
        if (_isInitialized)
            transform.position = GetPositionAtTime(audioTime);
    }

    public void HoldAt(Vector3 position)
    {
        _isInitialized = false;
        transform.position = position;
    }

    public void PlayHitEffect()
    {
        if (hitVfx != null)
            Instantiate(hitVfx, transform.position + new Vector3(0, 0.05f, 0), Quaternion.identity);
    }

    public virtual void OnHit()
    {
        PlayHitEffect();
        Destroy(gameObject);
    }
    
    public virtual void OnMiss()
    {
        // TrackObject can run before this object's Update in the Miss frame.
        // Snap first so the note is at the requested position at judgement time.
        if (_isInitialized)
            transform.position = GetPositionAtTime(_missTime);

        Destroy(gameObject);
    }
}

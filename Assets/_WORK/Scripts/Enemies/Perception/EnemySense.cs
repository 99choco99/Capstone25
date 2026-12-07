using UnityEngine;

/// <summary>현재 전투 대상의 상태를 전달하는 구조체</summary>
public readonly struct EnemySenseInfo
{
    public bool HasPlayerPosition { get; }
    public Vector3 LastPosition { get; }
    public float Gap { get; }
    public bool CanSeePlayer { get; }

    public EnemySenseInfo(bool hasPlayerPosition, Vector3 lastPosition, float gap, bool canSeePlayer)
    {
        HasPlayerPosition = hasPlayerPosition;
        LastPosition = lastPosition;
        Gap = gap;
        CanSeePlayer = canSeePlayer;
    }
}

public class EnemySense : MonoBehaviour
{
    [Header("시야 기준점")]
    [SerializeField] private Transform eyeTransform;

    [Header("시야 판정")]
    [Tooltip("최초 발견 시야 거리")]
    [SerializeField, Min(0.1f)] private float detectionRadius = 16f;
    [Tooltip("이미 인지한 대상의 시각 추적 거리. 최초 발견 거리보다 짧게 적용하지 않습니다.")]
    [SerializeField, Min(0f)] private float alertedDetectionRadius = 30f;
    [Tooltip("전체 시야각")]
    [SerializeField, Range(0f, 360f)] private float detectionAngle = 150f;
    [Tooltip("시야 판정 프레임 간격")]
    [SerializeField, Min(0.1f)] private float senseInterval = 0.1f;
    [Tooltip("장애물 레이어")]
    [SerializeField] private LayerMask obstacleLayer;

    [Header("시각 인지")]
    [Tooltip("시야 안에 연속으로 보여야 하는 시간. 0이면 보이는 즉시 인지합니다.")]
    [SerializeField, Min(0f)] private float visualNoticeDelay = 0.6f;

    [Header("근거리 기척 감지")]
    [Tooltip("시야각 밖에서도 기척을 알아차리는 거리. 0이면 사용하지 않습니다.")]
    [SerializeField, Min(0f)] private float nearbyDetectionRadius = 2.8f;
    [Tooltip("시야 밖에서 기척을 알아차리기까지 근거리 안에 연속으로 있어야 하는 시간")]
    [SerializeField, Min(0.05f)] private float nearbyNoticeDelay = 1.2f;

    [Header("대상 기억")]
    [Tooltip("마지막 목격 위치를 기억하는 시간")]
    [SerializeField, Min(0f)] private float playerMemoryDuration = 3f;

    /// <summary>현재 플레이어가 보이는지</summary>
    public bool CanSeePlayer { get; private set; }

    /// <summary>적이 플레이어를 인지하고 있는지</summary>
    public bool IsAlerted => playerMemoryTimeLeft.HasValue;

    /// <summary>플레이어의 마지막 위치</summary>
    public Vector3 LastPlayerPosition { get; private set; }

    /// <summary>AI와 State가 이번 프레임에 사용할 감지 결과</summary>
    public EnemySenseInfo PlayerInfo
    {
        get
        {
            if (!IsAlerted)
                return new EnemySenseInfo(false, LastPlayerPosition, float.PositiveInfinity, CanSeePlayer);

            Vector3 direction = LastPlayerPosition - transform.position;
            direction.y = 0f;
            return new EnemySenseInfo(true, LastPlayerPosition, direction.magnitude, CanSeePlayer);
        }
    }

    private Player player;
    private float? playerMemoryTimeLeft;
    private float nextSenseTime;
    private bool canNoticeNearbyPlayer;
    private float nearbyTime;
    private float visibleTime;

    private Vector3 EyePosition => eyeTransform != null ? eyeTransform.position : transform.position + Vector3.up;
    private float CurrentDetectionRadius => IsAlerted ? Mathf.Max(detectionRadius, alertedDetectionRadius) : detectionRadius;

    //============ 플레이어 연결 ============

    private void OnEnable()
    {
        Player.OnPlayerSpawned += BindPlayer;
        if (Player.Instance != null)
            BindPlayer(Player.Instance);
    }

    private void OnDisable()
    {
        Player.OnPlayerSpawned -= BindPlayer;
        player = null;
        ClearAlert();
    }

    /// <summary>플레이어를 전투 대상으로 연결</summary>
    private void BindPlayer(Player spawnedPlayer)
    {
        if (spawnedPlayer == null || !spawnedPlayer.IsInitialized || player == spawnedPlayer)
            return;

        player = spawnedPlayer;
        ClearAlert();
        nextSenseTime = Time.time + senseInterval;
    }

    //============ 시야와 기척 감지 ============

    /// <summary>시야와 기척으로 플레이어를 인지하고 놓친 대상의 기억 시간을 갱신</summary>
    private void Update()
    {
        if (player == null || player.Stats == null || player.Stats.IsDead)
        {
            ClearAlert();
            return;
        }

        if (senseInterval <= 0f || Time.time >= nextSenseTime)
        {
            SensePlayer();
            nextSenseTime = Time.time + senseInterval;
        }

        if (CanSeePlayer)
        {
            nearbyTime = 0f;
            visibleTime += Time.deltaTime;
            if (IsAlerted || visibleTime >= visualNoticeDelay)
                Alert(player.transform.position);
            return;
        }

        visibleTime = 0f;
        if (IsAlerted)
        {
            playerMemoryTimeLeft -= Time.deltaTime;
            if (playerMemoryTimeLeft <= 0f)
                ClearAlert();
            return;
        }

        if (!canNoticeNearbyPlayer || !IsWithinNearbyRange())
        {
            nearbyTime = 0f;
            return;
        }

        nearbyTime += Time.deltaTime;
        if (nearbyTime >= nearbyNoticeDelay)
            Alert(player.transform.position);
    }

    /// <summary>공격자를 인지하고 위치와 기억 시간을 갱신</summary>
    public void Alert(Vector3 position)
    {
        LastPlayerPosition = position;
        playerMemoryTimeLeft = playerMemoryDuration;
        canNoticeNearbyPlayer = false;
        nearbyTime = 0f;
        visibleTime = 0f;
    }

    /// <summary>시야·장애물·근접 기척 가능 여부를 함께 갱신</summary>
    private void SensePlayer()
    {
        CanSeePlayer = false;
        canNoticeNearbyPlayer = false;

        Vector3 playerSightPoint = player.cameraRoot != null ? player.cameraRoot.position : player.transform.position + Vector3.up;
        Vector3 direction = playerSightPoint - EyePosition;
        float sqrDistance = direction.sqrMagnitude;
        float radius = CurrentDetectionRadius;
        bool withinView = sqrDistance >= 0.0001f && sqrDistance <= radius * radius;
        if (withinView && !IsAlerted)
        {
            float minimumViewDot = Mathf.Cos(detectionAngle * 0.5f * Mathf.Deg2Rad);
            withinView = Vector3.Dot(transform.forward, direction.normalized) >= minimumViewDot;
        }

        bool canNoticeNearby = !withinView && !IsAlerted && IsWithinNearbyRange();
        if ((!withinView && !canNoticeNearby) || !HasClearPathTo(playerSightPoint))
            return;

        CanSeePlayer = withinView;
        canNoticeNearbyPlayer = canNoticeNearby;
    }

    /// <summary>플레이어가 기척을 감지할 거리 안에 있는지 확인</summary>
    private bool IsWithinNearbyRange() =>
        nearbyDetectionRadius > 0f && (player.transform.position - transform.position).sqrMagnitude <= nearbyDetectionRadius * nearbyDetectionRadius;

    /// <summary>두 지점 사이에 장애물이 있는지 검사</summary>
    public bool HasClearPathTo(Vector3 position) =>
        !Physics.Linecast(EyePosition, position, obstacleLayer, QueryTriggerInteraction.Ignore);

    //============ 대상 기억 초기화 ============

    /// <summary>대상 기억을 지우고 다음 감지를 바로 허용</summary>
    internal void ForgetPlayer()
    {
        ClearAlert();
        nextSenseTime = Time.time;
    }

    /// <summary>인지상태 초기화</summary>
    private void ClearAlert()
    {
        CanSeePlayer = false;
        playerMemoryTimeLeft = null;
        canNoticeNearbyPlayer = false;
        nearbyTime = 0f;
        visibleTime = 0f;
    }

    /// <summary>에디터에서 시야 거리와 기척 감지 거리를 표시</summary>
    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.85f, 0f, 0.7f);
        Gizmos.DrawWireSphere(transform.position, CurrentDetectionRadius);
        if (nearbyDetectionRadius > 0f)
        {
            Gizmos.color = new Color(0.3f, 0.8f, 1f, 0.7f);
            Gizmos.DrawWireSphere(transform.position, nearbyDetectionRadius);
        }
    }
}

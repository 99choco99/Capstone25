using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;
using SoundEffectManager;

/// <summary>
/// 인살 시작 방향
/// </summary>
public enum DeathblowDirection
{
    Front,
    Behind
}

/// <summary>
/// 현재의 인살을 실행하기 위한 정보를 담는 구조체
/// <para>인살에 대한 계획</para>
/// </summary>
public readonly struct DeathblowPlan
{
    public Enemy Target { get; }
    public TimelineAsset Timeline { get; }
    public Pose PlayerPose { get; }
    public Quaternion VictimRotation { get; }

    public bool IsValid => Target != null && Timeline != null;

    public DeathblowPlan(Enemy target, TimelineAsset timeline, Pose alignmentPose, Quaternion victimRotation)
    {
        Target = target;
        Timeline = timeline;
        PlayerPose = alignmentPose;
        VictimRotation = victimRotation;
    }
}

[RequireComponent(typeof(CharacterController))]
[RequireComponent(typeof(PlayableDirector))]
public class PlayerExecution : MonoBehaviour
{
    private const string AttackerTrackName = "AttackerAnimation";
    private const string VictimTrackName = "VictimAnimation";

    [Header("인살 가능 조건")]
    [Tooltip("후방 암살 최대 거리")]
    [SerializeField, Min(0.1f)] private float behindExecutionDistance = 2.2f;
    [Tooltip("인살의 최대 거리")]
    [SerializeField, Min(0.1f)] private float frontExecutionDistance = 3.8f;
    [Tooltip("후방 인살 판정 각도")]
    [SerializeField, Range(-1f, 0f)] private float BehindThreshold = -0.2f;

    [Header("연출 시작 위치")]
    [Tooltip("정면 인살 거리")]
    [SerializeField, Min(0.1f)] private float frontAlignDistance = 1.0f;
    [Tooltip("후방 인살 거리")]
    [SerializeField, Min(0.1f)] private float behindAlignDistance = 0.9f;
    [Tooltip("정렬 보간 시간")]
    [SerializeField, Min(0f)] private float alignDuration = 0.12f;

    [Header("인살 공간 검사")]
    [Tooltip("인살 경로를 막는 레이어")]
    [SerializeField] private LayerMask CollisionLayers;
    [Tooltip("인살 정렬 시 바닥을 찾는 레이어")]
    [SerializeField] private LayerMask GroundLayers;
    [Tooltip("바닥을 찾는 최대 거리")]
    [SerializeField, Min(0.1f)] private float groundDistance = 2f;

    public bool IsExecuting { get; private set; }
    public bool IsAligning { get; private set; }
    public float MaxExecutionDistance => Mathf.Max(behindExecutionDistance, frontExecutionDistance);


    public event Action<DeathblowPlan> OnExecuteStart;
    public event Action OnExecuteEnd;

    private readonly RaycastHit[] raycastBuffer = new RaycastHit[24];

    private Player player;
    private Enemy enemy;
    private CharacterController characterController;
    private PlayableDirector deathblowDirector;
    private Coroutine executionRoutine;

    private void Awake()
    {
        player = GetComponent<Player>();
        characterController = GetComponent<CharacterController>();
        deathblowDirector = GetComponent<PlayableDirector>();
    }

    private void OnDisable()
    {
        FinishDeathblow(completed: false);
    }

    //==================== 인살 검사용 코드들 ============================

    /// <summary>
    /// 인살이 가능한지 검사
    /// <para>UI와 입력이 함께 사용</para>
    /// true를 반환할 때만 붉은 인살 마커가 나타남
    /// </summary>
    public bool CanDeathblowPlan(Enemy enemy, out DeathblowPlan plan)
    {
        plan = default;

        if (!CanDeathblowState(enemy))
            return false;

        //거리 체크
        bool isGroggy = enemy.IsDeathblowReady;
        Vector3 enemyToPlayer = transform.position - enemy.transform.position;
        enemyToPlayer.y = 0f;
        float distance = enemyToPlayer.magnitude;
        float executionDistance = isGroggy ? MaxExecutionDistance : behindExecutionDistance;

        if (distance > executionDistance || distance < 0.01f)
            return false;

        //앞 인살인지 뒤 인살인지 판정
        Vector3 enemyForward = NormalizeDirection(enemy.transform.forward);
        float sideDot = Vector3.Dot(enemyForward, enemyToPlayer / distance);

        if (!isGroggy && (enemy.Sense.IsAlerted || sideDot > BehindThreshold))
            return false;
        DeathblowDirection direction = isGroggy && sideDot >= 0f ? DeathblowDirection.Front : DeathblowDirection.Behind;
        if (enemy.GetExecutionTimeline(direction) is not TimelineAsset timeline)
            return false;

        //위치 정렬 계산
        if (!CalcAlignPose(enemy, direction, out Pose candidatePose, out Quaternion victimRotation))
        {
            return false;
        }

        if (!HasClearLine(enemy) || !CanAlign(candidatePose.position))
            return false;

        plan = new DeathblowPlan(enemy, timeline, candidatePose, victimRotation);
        return true;
    }

    /// <summary>
    /// 적이 인살 가능 상태인지
    /// </summary>
    private bool CanDeathblowState(Enemy target)
    {
        return !IsExecuting && deathblowDirector.state != PlayState.Playing
            && target != null && target.CanBeDeathblowTarget;
    }

    ///<summary> 정렬할 좌표 계산. 계산만 함</summary>
    private bool CalcAlignPose(Enemy enemy, DeathblowDirection direction, out Pose candidatePose, out Quaternion victimRotation)
    {
        //위치 설정
        Vector3 enemyForward = NormalizeDirection(enemy.transform.forward);
        float offset = direction == DeathblowDirection.Front ? frontAlignDistance : -behindAlignDistance;

        candidatePose.position = enemy.transform.position + enemyForward * offset;
        candidatePose.position.y = transform.position.y;

        //땅 위치 찾기, 인살 시 공중부양 방지
        if (!GetGroundPosition(candidatePose.position, enemy, out candidatePose.position))
        {
            candidatePose.rotation = Quaternion.identity;
            victimRotation = Quaternion.identity;
            return false;
        }

        //회전
        Vector3 playerToEnemy = NormalizeDirection(enemy.transform.position - candidatePose.position);
        candidatePose.rotation = Quaternion.LookRotation(playerToEnemy, Vector3.up);
        victimRotation = Quaternion.LookRotation(enemyForward, Vector3.up);
        return true;
    }

    ///<summary>인살할 땅 좌표값 구하기</summary>
    private bool GetGroundPosition(Vector3 position, Enemy enemy, out Vector3 groundPosition)
    {
        groundPosition = position;
        if (enemy == null)
            return false;

        // 플레이어 위치에서 캡슐 아래쪽 구의 중심까지의 오프셋
        GetPlayerCapsule(out Vector3 centerOffset, out float halfCenterDistance, out float radius);
        Vector3 bottomOffset = centerOffset - transform.up * halfCenterDistance;

        float playerY = transform.position.y;
        float enemyY = enemy.transform.position.y;
        float highestY = Mathf.Max(position.y, Mathf.Max(playerY, enemyY));
        float lowestY = Mathf.Min(position.y, Mathf.Min(playerY, enemyY));
        float castStartY = highestY + Mathf.Max(1f, radius * 2f);
        Vector3 castOrigin = new Vector3(position.x, castStartY, position.z) + bottomOffset;
        float castDistance = castStartY - lowestY + groundDistance;

        // 본격적 바닥 찾기
        int hitCount = Physics.SphereCastNonAlloc(castOrigin, radius, Vector3.down, raycastBuffer, castDistance, GroundLayers, QueryTriggerInteraction.Ignore);
        if (hitCount >= raycastBuffer.Length)
            return false;

        //가장 가까운 땅 찾기
        float slopeLimit = characterController.slopeLimit;
        float nearestDistance = float.PositiveInfinity;
        for (int i = 0; i < hitCount; i++)
        {
            RaycastHit hit = raycastBuffer[i];
            if (hit.distance >= nearestDistance || Vector3.Angle(hit.normal, Vector3.up) > slopeLimit)
                continue;

            nearestDistance = hit.distance;
        }

        if (float.IsPositiveInfinity(nearestDistance))
            return false;

        float standingOffset = Mathf.Max(0f, bottomOffset.y - radius);
        groundPosition.y = castStartY - nearestDistance + standingOffset;
        return true;
    }

    /// <summary>
    /// 인살 시 앞에 장애물이 있는지 확인
    /// </summary>
    private bool HasClearLine(Enemy enemy)
    {
        Vector3 start = transform.TransformPoint(characterController.center);
        Vector3 dir = enemy.LockOnPoint.position - start;
        float distance = dir.magnitude;
        if (distance < 0.0001f)
            return true;

        return !Physics.Raycast(start, dir / distance, distance, CollisionLayers, QueryTriggerInteraction.Ignore);
    }

    /// <summary>
    /// 정렬 장소에 들어갈 수 있는지
    /// </summary>
    private bool CanAlign(Vector3 groundedCandidatePosition)
    {
        Vector3 startPosition = transform.position;
        Vector3 moveOffset = groundedCandidatePosition - startPosition;
        Vector3 horizontalMoveOffset = moveOffset;
        horizontalMoveOffset.y = 0f;

        //인살 시 높이차이 계산
        float skinWidth = characterController.skinWidth;
        float slopeRise = horizontalMoveOffset.magnitude * Mathf.Tan(Mathf.Min(89f, characterController.slopeLimit) * Mathf.Deg2Rad);
        float maximumHeightChange = Mathf.Max(slopeRise, characterController.stepOffset) + skinWidth;

        if (Mathf.Abs(moveOffset.y) > maximumHeightChange)
            return false;

        //캡슐 크기 계산
        GetPlayerCapsule(out Vector3 centerOffset, out float halfCenterDistance, out float radius);
        Vector3 capsuleCenter = startPosition + centerOffset;
        Vector3 topCenterOffset = transform.up * Mathf.Max(0f, halfCenterDistance - skinWidth);
        Vector3 bottomCenter = capsuleCenter - topCenterOffset;
        Vector3 topCenter = capsuleCenter + topCenterOffset;

        float distance = moveOffset.magnitude;

        //플레이어 캡슐 크기만한 cast를 발사
        if (distance >= 0.0001f
            && Physics.CapsuleCast(bottomCenter, topCenter, radius, moveOffset / distance, distance, CollisionLayers, QueryTriggerInteraction.Ignore))
            return false;

        // 인살 시 플레이어가 들어갈 공간이 있는지 검사
        return !Physics.CheckCapsule(bottomCenter + moveOffset, topCenter + moveOffset, radius, CollisionLayers, QueryTriggerInteraction.Ignore);
    }

    /// <summary>
    /// 플레이어의 캡슐 정보 조회
    /// </summary>
    private void GetPlayerCapsule(out Vector3 centerOffset, out float halfCenterDistance, out float radius)
    {
        radius = Mathf.Max(0.05f, characterController.radius);
        float height = Mathf.Max(characterController.height, radius * 2f);

        centerOffset = transform.TransformDirection(characterController.center);
        halfCenterDistance = height * 0.5f - radius;
    }

    /// <summary>
    /// 방향을 2차원으로 정규화, 두번째 인수는 기본값
    /// </summary>
    private static Vector3 NormalizeDirection(Vector3 direction)
    {
        direction.y = 0f;
        return direction.sqrMagnitude < 0.0001f ? Vector3.forward : direction.normalized;
    }

    //==================== 실제 인살 시작 코드들 ============================

    /// <summary>
    /// 인살 상태로 전환하기 직전에 판정한 계획을 실행
    /// </summary>
    internal bool StartDeathblow(in DeathblowPlan plan)
    {
        if (!isActiveAndEnabled || !deathblowDirector.isActiveAndEnabled)
            return false;
        if (plan.Timeline == null || !CanDeathblowState(plan.Target))
            return false;

        //타임라인 장착 후 실행
        deathblowDirector.playableAsset = plan.Timeline;
        if (!BindAnimationTracks(plan.Timeline, plan.Target))
        {
            Debug.LogError("인살 Timeline의 AttackerAnimation 또는 VictimAnimation 트랙이 없습니다.", plan.Timeline);
            return false;
        }

        if (!plan.Target.SelectExecuted())
            return false;

        enemy = plan.Target;
        IsExecuting = true;
        IsAligning = true;

        OnExecuteStart?.Invoke(plan);
        executionRoutine = StartCoroutine(Align(plan));
        return true;
    }

    /// <summary>
    /// 플레이어 위치와 양쪽 회전을 맞추고 성공하면 Timeline을 재생
    /// </summary>
    private IEnumerator Align(DeathblowPlan plan)
    {
        //위치 및 회전정보 get
        Pose endPose = plan.PlayerPose;
        Transform enemyTransform = plan.Target.transform;
        transform.GetPositionAndRotation(out Vector3 startPosition, out Quaternion startRotation);
        Quaternion startEnemyRotation = enemyTransform.rotation;

        // 프레임마다 바닥과 이동 경로를 확인하면서 정렬
        float elapsed = 0f;
        while (elapsed < alignDuration)
        {
            elapsed += Time.deltaTime;
            float progress = Mathf.SmoothStep(0f, 1f, elapsed / alignDuration);

            Vector3 nextPosition = Vector3.Lerp(startPosition, endPose.position, progress);
            if (!GetGroundPosition(nextPosition, enemy, out Vector3 groundPosition) || !CanAlign(groundPosition))
            {
                executionRoutine = null;
                FinishDeathblow(completed: false);
                yield break;
            }

            Quaternion playerRotation = Quaternion.Slerp(startRotation, endPose.rotation, progress);
            player.Motor.SetTransform(groundPosition, playerRotation);
            enemyTransform.rotation = Quaternion.Slerp(startEnemyRotation, plan.VictimRotation, progress);

            yield return null;
        }

        // Timeline 재생 전 최종 위치를 다시 검사하고 확정
        if (!GetGroundPosition(endPose.position, enemy, out Vector3 finalPosition) || !CanAlign(finalPosition))
        {
            executionRoutine = null;
            FinishDeathblow(completed: false);
            yield break;
        }

        player.Motor.SetTransform(finalPosition, endPose.rotation);
        enemyTransform.rotation = plan.VictimRotation;
        IsAligning = false;

        yield return PlayTimeline();
    }

    /// <summary>
    /// 실제 timeline 재생
    /// </summary>
    private IEnumerator PlayTimeline()
    {
        //인살 실행
        deathblowDirector.extrapolationMode = DirectorWrapMode.Hold;
        deathblowDirector.time = 0d;
        deathblowDirector.Play();

        if (SoundManager.Instance != null)
            SoundManager.Instance.Play(SfxKeys.Execute);

        while (deathblowDirector.time < deathblowDirector.duration)
            yield return null;

        executionRoutine = null;
        FinishDeathblow(completed: true);
    }

    /// <summary>
    /// 타임라인 애니메이션 바인드
    /// </summary>
    private bool BindAnimationTracks(TimelineAsset timeline, Enemy enemy)
    {
        AnimationTrack attackerTrack = null;
        AnimationTrack victimTrack = null;

        foreach (TrackAsset track in timeline.GetOutputTracks())
        {
            if (track is not AnimationTrack animationTrack)
                continue;

            if (track.name == AttackerTrackName)
                attackerTrack = animationTrack;
            else if (track.name == VictimTrackName)
                victimTrack = animationTrack;
        }
        if (attackerTrack == null || victimTrack == null)
            return false;

        Animator attackerAnimator = player.AnimatorController.Animator;
        Animator victimAnimator = enemy.AnimationController.Animator;

        deathblowDirector.SetGenericBinding(attackerTrack, attackerAnimator);
        deathblowDirector.SetGenericBinding(victimTrack, victimAnimator);
        return true;
    }

    //==================== 인살 마무리 코드들 ============================

    /// <summary>Timeline 에서 검 꽂힐 때 이펙트</summary>
    public void PlayDeathblowImpact()
    {
        if (!IsExecuting || enemy == null)
            return;

        if (enemy.TryGetComponent(out CombatFeedback feedback))
            feedback.PlayDeathblowImpact(transform.forward);
    }

    /// <summary>
    /// 인살 후 양쪽 상태 머신을 복귀
    /// </summary>
    private void FinishDeathblow(bool completed)
    {
        if (!IsExecuting)
            return;

        IsExecuting = false;
        IsAligning = false;

        if (executionRoutine != null)
        {
            StopCoroutine(executionRoutine);
            executionRoutine = null;
        }

        Enemy completedTarget = enemy;
        enemy = null;
        try
        {
            if (completedTarget != null)
            {
                bool succeeded = completed && !completedTarget.Stats.IsDead && !player.Stats.IsDead; 
                completedTarget.StateMachine.EnemyExecuteState.ExecutionFinished(completed);
                if (succeeded)
                {
                    player.Stats.RestoreHealth(player.Stats.MaxHp * CombatSettings.Current.DeathblowHealthRecoveryRatio);
                    player.Stats.RestorePosture(player.Stats.MaxPosture * CombatSettings.Current.DeathblowPostureRecoveryRatio);
                }
            }
        }
        finally
        {
            try
            {
                if (deathblowDirector != null)
                    deathblowDirector.Stop();
            }
            finally
            {
                OnExecuteEnd?.Invoke();
            }
        }
    }
}

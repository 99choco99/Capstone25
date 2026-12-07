using UnityEngine;
using UnityEngine.AI;

/// <summary>Enemy의 움직임을 정의</summary>
[DefaultExecutionOrder(-200)]
[RequireComponent(typeof(NavMeshAgent))]
public class EnemyMotor : KnockbackMotor
{
    private EnemyData data;
    private Enemy owner;

    private NavMeshAgent navAgent;
    public float BodyRadius => navAgent.radius;

    internal float ObservationGap { get; private set; }

    private const float ChaseStuckTime = 3f;
    private const float StrafeAngle = 30f;
    private const float MaxStrafeDuration = 3f;

    private NavMeshPath path;
    private Vector3? lastChaseDestination;
    private Vector3 lastMovePosition;
    private float stopTime;

    private float strafeStartTime;
    internal bool IsStrafing { get; private set; }

    private float retreatDistanceRatio;

    //========== 초기화 ==========

    private void Awake()
    {
        navAgent = GetComponent<NavMeshAgent>();
        path = new NavMeshPath();
        data = GetComponent<EnemyStats>().Data;
        owner = GetComponent<Enemy>();
        navAgent.angularSpeed = data.chaseAngularSpeed;
        ObservationGap = data.GetObservationGap();
    }

    private void OnDisable()
    {
        lastChaseDestination = null;
        IsStrafing = false;
        StopCombatMotion();
    }

    //================================ 실제 움직임 관리 구역 =============================
    private void LateUpdate()
    {
        //애니메이션 버전 체크
        CheckKnockbackAnimation();

        if (!CanUseAgent())
        {
            StopAnimPush();
            StopKnockback();
            return;
        }

        //anim 전진량 보장
        ValidateAnimPush();

        //실제 넉백 이동
        Vector3 move = knockbackCalculator.Step(UnityEngine.Time.deltaTime);
        if (move.sqrMagnitude > 0f)
            navAgent.Move(move);
    }

    /// <summary>루트 모션의 이동과 회전을 적용한다.</summary>
    public void HandleRootMotion(Vector3 deltaPosition, Quaternion deltaRotation)
    {
        CheckKnockbackAnimation();
        if (!CanUseAgent())
        {
            StopAnimPush();
            return;
        }

        //뒷점프
        EnemyAttackData attack = owner.Combat.CurrentAttack;
        if (attack != null && attack.IsRetreat)
        {
            deltaPosition.x *= retreatDistanceRatio;
            deltaPosition.z *= retreatDistanceRatio;
        }

        Player player = Player.Instance;

        if (owner.StateMachine.CurrentState is EnemyAttackState attackState && player != null)
        {
            //후속타 전진 보정
            attackState.AssistComboReach(ref deltaPosition);

            Vector3 enemyToPlayer = WithZeroY(player.transform.position - transform.position);

            if (enemyToPlayer.magnitude >= 0.0001f)
            {
                //navMesh이동량 제한
                deltaPosition = ClampToNavMesh(deltaPosition, enemyToPlayer);
                if (AnimPushTarget != null && AnimPushTarget != player.Motor)
                    StopAnimPush();

                //AnimPush 적용
                AnimPush(deltaPosition);
            }
        }
        else
            StopAnimPush();

        //단순 루트모션 움직임
        navAgent.Move(deltaPosition);
        transform.rotation *= deltaRotation;
    }

    /// <summary>걸을 수 있는 바닥이 끝나는 지점까지만 이동량을 허용</summary>
    private Vector3 ClampToNavMesh(Vector3 deltaPosition, Vector3 enemyToPlayer)
    {
        Vector3 enemyPosition = transform.position;
        if (Vector3.Dot(deltaPosition, enemyToPlayer) > 0f && navAgent.Raycast(enemyPosition + deltaPosition, out NavMeshHit hit))
        {
            deltaPosition.x = hit.position.x - enemyPosition.x;
            deltaPosition.z = hit.position.z - enemyPosition.z;
        }

        return deltaPosition;
    }

    //========== 공격 적중 후 밀기 (AnimPush) ==========

    protected override bool CanStartAnimPush => CanUseAgent() && owner.StateMachine.CurrentState is EnemyAttackState attack && attack.CanStartAnimPush;

    //========== 피격 후 밀림 (AnimPush) ==========

    /// <summary>지금 AnimPush로 밀릴 수 있는 상태인지</summary>
    protected override bool CanReceiveAnimPush(Vector3 hitDirection, DefenseType defense)
    {
        if (defense == DefenseType.None)
            return owner.StateMachine?.CurrentState is EnemyHitState;

        return owner.StateMachine?.CurrentState is EnemyGuardState
            && DefenseRules.IsFrontAttack(transform.forward, hitDirection, data.guardAngle);
    }

    /// <summary>실제 AnimPush가 일어나는 곳</summary>
    internal override void ApplyAnimPush(Vector3 displacement)
    {
        if (CanUseAgent())
            navAgent.Move(displacement);
    }

    protected override int TrackedAnimationHash => owner.AnimationController.TrackedAnimationHash;

    //======================= 추격 =================================

    /// <summary>추격</summary>
    internal bool Chase(Vector3 destination, float stoppingDistance, bool faceTarget = false)
    {
        if (!CanUseAgent() || IsChaseStuck(destination, stoppingDistance))
        {
            Stop();
            return false;
        }

        navAgent.speed = data.chaseSpeed;
        navAgent.stoppingDistance = stoppingDistance;
        navAgent.isStopped = false;
        navAgent.updateRotation = !faceTarget;

        if (!lastChaseDestination.HasValue || !lastChaseDestination.Value.Equals(destination))
        {
            if (!navAgent.SetDestination(destination))
            {
                Stop();
                return false;
            }
            lastChaseDestination = destination;
        }

        if (faceTarget)
            RotateToTarget(destination);
        return true;
    }

    /// <summary>현재 추격이 불가능한지? 검사하는 함수</summary>
    private bool IsChaseStuck(Vector3 destination, float stoppingDistance)
    {
        float distanceMargin = CombatSettings.Current.EnemyDistanceMargin;
        float arrivalDistance = stoppingDistance + distanceMargin;
        Vector3 position = transform.position;
        bool arrived = (destination - position).sqrMagnitude <= arrivalDistance * arrivalDistance;
        bool moved = (position - lastMovePosition).sqrMagnitude >= distanceMargin * distanceMargin;
        if (!lastChaseDestination.HasValue || arrived || moved)
        {
            lastMovePosition = position;
            stopTime = 0f;
            return false;
        }

        stopTime += Time.deltaTime;
        return stopTime >= ChaseStuckTime;
    }

    //========== 옆걸음 (Strafe) ==========

    /// <summary>대상을 바라보면서 옆으로 이동</summary>
    internal void Strafe(Vector3 playerPosition)
    {
        lastChaseDestination = null;
        if (!CanUseAgent())
        {
            IsStrafing = false;
            return;
        }

        navAgent.updateRotation = false;
        if (IsStrafing)
        {
            bool pathFinished = !navAgent.pathPending && (!navAgent.hasPath || navAgent.remainingDistance <= navAgent.stoppingDistance);
            if (pathFinished || Time.time - strafeStartTime >= MaxStrafeDuration)
                IsStrafing = false;
        }
        else
            StartStrafeStep(playerPosition);

        //경로를 못찾았을 때
        if (!IsStrafing)
            navAgent.isStopped = true;
        RotateToTarget(playerPosition);
    }

    /// <summary>플레이어를 바라보며 좌나 우로 움직이는 Strafe 시작</summary>
    private void StartStrafeStep(Vector3 playerPosition)
    {
        Vector3 playerToEnemy = WithZeroY(transform.position - playerPosition);
        navAgent.stoppingDistance = CombatSettings.Current.EnemyDistanceMargin;
        navAgent.speed = data.strafeSpeed;
        float angle = UnityEngine.Random.value < 0.5f ? -StrafeAngle : StrafeAngle;
        //경로찾기
        if (!SetStrafePath(playerPosition, playerToEnemy, angle) && !SetStrafePath(playerPosition, playerToEnemy, -angle))
            return;

        strafeStartTime = Time.time;
        IsStrafing = true;
    }

    /// <summary>Strafe 경로 찾기</summary>
    private bool SetStrafePath(Vector3 playerPosition, Vector3 playerToEnemy, float angle)
    {
        //목표지점 장애물 검사
        Vector3 desiredPosition = playerPosition + Quaternion.AngleAxis(angle, Vector3.up) * playerToEnemy;
        desiredPosition.y = transform.position.y;
        if (!NavMesh.SamplePosition(desiredPosition, out NavMeshHit hit, data.strafeSampleDistance, navAgent.areaMask))
            return false;

        //높이차이 검사
        Vector3 destination = hit.position;
        float heightDifference = Mathf.Abs(destination.y - desiredPosition.y);
        if (heightDifference > navAgent.height * 0.5f)
            return false;

        //거리 검사
        float minGap = playerToEnemy.magnitude - CombatSettings.Current.EnemyDistanceMargin;
        float destinationGap = WithZeroY(destination - playerPosition).magnitude;
        if (destinationGap < minGap)
            return false;

        //가는길에 장애물 있는지 검사
        if (navAgent.Raycast(destination, out _))
            return false;
        //경로 계산 및 유효한지.
        if (!navAgent.CalculatePath(destination, path) || path.status != NavMeshPathStatus.PathComplete)
            return false;

        navAgent.isStopped = false;
        return navAgent.SetPath(path);
    }

    //========== 뒤점프 ==========

    /// <summary>Retreat를 하기 위한 준비</summary>
    internal void PrepareRetreat(float motionDistance)
    {
        StopKnockback();
        retreatDistanceRatio = GetRetreatDistanceRatio(owner.Sense.PlayerInfo.Gap, motionDistance);
    }

    /// <summary>retreat 거리 비율 반환</summary>
    internal float GetRetreatDistanceRatio(float playerGap, float motionDistance)
    {
        if (motionDistance <= 0f)
            return 0f;

        return GetAvailableRetreatDistance(playerGap) / motionDistance;
    }

    /// <summary>관찰 거리까지 모자란 간격만큼의 거리를 반환</summary>
    private float GetAvailableRetreatDistance(float playerGap)
    {
        // 관찰 거리까지 부족한 간격을 재기
        float desiredDistance = ObservationGap - playerGap;
        if (desiredDistance <= 0f || !CanUseAgent())
            return 0f;

        Vector3 backward = WithZeroY(-transform.forward);
        if (backward.sqrMagnitude < 0.0001f)
            return 0f;
        backward.Normalize();

        //거리 및 장애물 검사
        Vector3 startPosition = navAgent.nextPosition;
        Vector3 destination = startPosition + backward * desiredDistance;
        if (!navAgent.Raycast(destination, out NavMeshHit hit))
            return desiredDistance;

        //장애물이 있을 때 그 앞까지 거리를 반환
        float distanceToEdge = WithZeroY(hit.position - startPosition).magnitude;
        return Mathf.Max(0f, distanceToEdge - CombatSettings.Current.EnemyDistanceMargin);
    }

    //========== 위치 및 이동 상태 초기화 ==========

    public void ResetToSpawn()
    {
        Stop();
        StopCombatMotion();

        bool reenableAgent = navAgent.enabled && !navAgent.Warp(owner.SpawnPosition);
        if (reenableAgent)
            navAgent.enabled = false;
        transform.SetPositionAndRotation(owner.SpawnPosition, owner.SpawnRotation);
        if (reenableAgent)
            navAgent.enabled = true;
    }

    /// <summary> 에이전트 비활성화</summary>
    public void DisableAgent()
    {
        Stop();
        StopCombatMotion();
        navAgent.enabled = false;
    }

    internal void StopCombatMotion()
    {
        retreatDistanceRatio = 0f;
        StopKnockback();
        StopAnimPush();
    }

    //========== NavMesh 이동 정지 ==========

    /// <summary>정지</summary>
    public void Stop()
    {
        lastChaseDestination = null;
        IsStrafing = false;
        if (!CanUseAgent())
            return;

        navAgent.updateRotation = false;
        navAgent.isStopped = true;
        if (navAgent.hasPath)
            navAgent.ResetPath();
        navAgent.velocity = Vector3.zero;
    }

    //========== NavMesh 이동 및 정지 ==========

    /// <summary>지정한 위치를 향해 회전</summary>
    public void RotateToTarget(Vector3 targetPosition)
    {
        Vector3 direction = WithZeroY(targetPosition - transform.position);
        if (direction.sqrMagnitude < 0.0001f)
            return;

        transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(direction.normalized), data.combatRotationSpeed * UnityEngine.Time.deltaTime);
    }

    /// <summary>현재 이동 속도를 애니메이션용 로컬 축 값으로 변환</summary>
    public Vector2 GetLocomotionInput()
    {
        if (!CanUseAgent())
            return Vector2.zero;

        Vector3 localVelocity = transform.InverseTransformDirection(navAgent.velocity);
        Vector2 horizontalVelocity = new(localVelocity.x, localVelocity.z);
        float speed = horizontalVelocity.magnitude;
        if (speed < 0.0001f)
            return Vector2.zero;

        float walkSpeed = Mathf.Max(0.01f, data.locomotionWalkSpeed);
        if (speed <= walkSpeed)
            return horizontalVelocity / walkSpeed;

        float runSpeed = Mathf.Max(walkSpeed + 0.01f, data.locomotionRunSpeed);
        float animationSpeed = 1f + Mathf.InverseLerp(walkSpeed, runSpeed, speed);
        return horizontalVelocity / speed * animationSpeed;
    }

    /// <summary>벡터 y값 제거후 반환 하는 함수</summary>
    private static Vector3 WithZeroY(Vector3 value)
    {
        value.y = 0f;
        return value;
    }

    private bool CanUseAgent() => navAgent.enabled && navAgent.isOnNavMesh;
}

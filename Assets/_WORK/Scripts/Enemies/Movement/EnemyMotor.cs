using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Enemy의 움직임을 정의
/// </summary>
[DefaultExecutionOrder(-200)]
[RequireComponent(typeof(NavMeshAgent))]
public class EnemyMotor : MonoBehaviour
{
    private EnemyData data;
    private Enemy owner;

    private NavMeshAgent navAgent;
    private float defaultAcceleration;
    public float BodyRadius => navAgent.radius;

    private bool chaseRequested;
    private Vector3 chaseProgressPosition;
    private Vector3 chaseProgressDestination = Vector3.positiveInfinity;
    private float chaseStallTime;
    private float chasePathFailureTime;

    private EnemyCombatPositioning positioning;

    private readonly KnockbackMotion knockbackMotion = new();
    private readonly AttackReachMotion attackReachMotion = new();
    private readonly AttackAdvanceMotion attackAdvanceMotion = new();
    private float retreatMotionScale = 1f;
    private float retreatMotionRemaining;

    private Player attackPressureTarget;
    private Vector3 contactDirection;
    private DefenseType pressureDefense;

    /// <summary>현재 뒤쪽 NavMesh 경계까지 직선으로 확보할 수 있는 수평 후퇴 거리</summary>
    public float GetAvailableRetreatDistance(float distance)
    {
        if (!CanUseAgent() || distance <= 0f)
            return 0f;

        Vector3 backward = -transform.forward;
        backward.y = 0f;
        if (backward.sqrMagnitude < 0.0001f)
            return 0f;
        backward.Normalize();
        if (!navAgent.Raycast(navAgent.nextPosition + backward * distance, out NavMeshHit hit))
            return distance;

        float available = Vector3.Dot(hit.position - navAgent.nextPosition, backward);
        return Mathf.Clamp(available - Mathf.Max(0.05f, CombatSettings.Current.EnemyArrivalTolerance), 0f, distance);
    }

    public float EstimateSpacingTime(float distance)
    {
        float speed = Mathf.Max(0.1f, data.spacingSpeed);
        return Mathf.Max(0f, distance) / speed + speed / Mathf.Max(1f, defaultAcceleration);
    }

    private void Awake()
    {
        navAgent = GetComponent<NavMeshAgent>();
        defaultAcceleration = navAgent.acceleration;
        data = GetComponent<EnemyStats>().Data;
        owner = GetComponent<Enemy>();
        positioning = new EnemyCombatPositioning(navAgent, transform, data);
    }

    private void LateUpdate()
    {
        CheckKnockbackAnimation();
        ValidateAttackReach();
        ValidateAttackPressure();
        if (!CanUseAgent())
        {
            StopKnockback();
            return;
        }

        Vector3 frameDisplacement = knockbackMotion.Step(Time.deltaTime);
        if (frameDisplacement.sqrMagnitude > 0f)
            frameDisplacement = ClampDisplacementToNavMesh(frameDisplacement);
        if (frameDisplacement.sqrMagnitude > 0f)
            navAgent.Move(frameDisplacement);
    }

    /// <summary>지정한 위치를 향해 회전</summary>
    public void RotateToTarget(Vector3 targetPosition)
    {
        Vector3 direction = targetPosition - transform.position;
        direction.y = 0f;
        if (direction.sqrMagnitude < 0.0001f)
            return;

        transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(direction.normalized), data.combatRotationSpeed * Time.deltaTime);
    }

    /// <summary>추격</summary>
    public bool Chase(Vector3 destination, float stoppingDistance, bool faceTarget = false, float stallTimeout = 0f)
    {
        if (!CanUseAgent())
            return false;

        CombatSettings settings = CombatSettings.Current;
        float targetTolerance = Mathf.Max(0.5f, settings.EnemyDistanceTolerance);
        if (float.IsInfinity(chaseProgressDestination.x) || (destination - chaseProgressDestination).sqrMagnitude > targetTolerance * targetTolerance)
        {
            ClearChaseProgress();
            chaseProgressPosition = transform.position;
            chaseProgressDestination = destination;
        }

        float movementTolerance = Mathf.Max(0.05f, settings.EnemyArrivalTolerance);
        if ((transform.position - chaseProgressPosition).sqrMagnitude >= movementTolerance * movementTolerance)
        {
            chaseProgressPosition = transform.position;
            chaseStallTime = 0f;
        }
        else if (chaseRequested)
        {
            chaseStallTime += Time.deltaTime;
        }

        stoppingDistance = Mathf.Max(0f, stoppingDistance);
        float arrivalDistance = stoppingDistance + settings.EnemyArrivalTolerance;
        bool arrived = (destination - transform.position).sqrMagnitude <= arrivalDistance * arrivalDistance;
        if (arrived)
            chaseStallTime = chasePathFailureTime = 0f;
        else if (chaseRequested && !navAgent.pathPending)
            chasePathFailureTime = !navAgent.hasPath || navAgent.pathStatus != NavMeshPathStatus.PathComplete ? chasePathFailureTime + Time.deltaTime : 0f;

        float timeout = stallTimeout > 0f ? stallTimeout : Mathf.Max(2f, data.Timeout);
        if (!arrived && (chaseStallTime >= timeout || chasePathFailureTime >= Mathf.Max(0.5f, data.approachRetryDelay)))
        {
            Stop();
            ClearChaseProgress();
            return false;
        }

        positioning.Reset();
        bool burstApproach = owner.AIController.IsBurstApproach && data.burstApproachSpeed > 0f;
        navAgent.speed = burstApproach ? data.burstApproachSpeed : data.chaseSpeed;
        navAgent.acceleration = burstApproach ? data.burstApproachAcceleration : defaultAcceleration;
        navAgent.stoppingDistance = stoppingDistance;
        navAgent.isStopped = false;
        navAgent.updateRotation = !faceTarget;
        navAgent.angularSpeed = data.chaseAngularSpeed;

        bool needsDestination = !chaseRequested || !navAgent.destination.Equals(destination) || navAgent.isPathStale
            || (!navAgent.pathPending && (!navAgent.hasPath || navAgent.pathStatus != NavMeshPathStatus.PathComplete));
        if (needsDestination)
            chaseRequested = navAgent.SetDestination(destination);
        if (!chaseRequested)
        {
            Stop();
            ClearChaseProgress();
            return false;
        }
        if (faceTarget)
            RotateToTarget(destination);
        return true;
    }

    private void ClearChaseProgress()
    {
        chaseRequested = false;
        chaseProgressDestination = Vector3.positiveInfinity;
        chaseStallTime = chasePathFailureTime = 0f;
    }

    private void ResetMotionState()
    {
        ClearChaseProgress();
        StopKnockback();
        ClearAttackReach();
        StopAttackPressure();
    }

    public void ResetPosition(Vector3 position, Quaternion rotation)
    {
        Stop();
        ResetMotionState();

        bool reenableAgent = navAgent != null && navAgent.enabled && !navAgent.Warp(position);
        if (reenableAgent)
            navAgent.enabled = false;
        transform.SetPositionAndRotation(position, rotation);
        if (reenableAgent)
            navAgent.enabled = true;
    }

    /// <summary>대상을 바라보면서 옆으로 이동하거나 거리를 벌림</summary>
    public void MoveForSpacing(Vector3 targetPosition, float distance, bool moveSideways)
    {
        chaseRequested = false;
        if (!CanUseAgent())
            return;

        navAgent.updateRotation = false;
        navAgent.acceleration = defaultAcceleration;
        positioning.Move(targetPosition, distance, moveSideways);
        RotateToTarget(targetPosition);
    }

    /// <summary>정지</summary>
    public void Stop()
    {
        chaseRequested = false;
        if (!CanUseAgent())
            return;

        navAgent.updateRotation = false;
        navAgent.isStopped = true;
        if (navAgent.hasPath)
            navAgent.ResetPath();
        navAgent.velocity = Vector3.zero;
        positioning.Reset();
    }

    /// <summary>현재 이동 속도를 애니메이션용 로컬 축 값으로 변환</summary>
    public Vector2 GetNormalizedVelocity()
    {
        if (!CanUseAgent())
            return Vector2.zero;

        Vector3 localVelocity = transform.InverseTransformDirection(navAgent.velocity);
        Vector2 horizontalVelocity = new(localVelocity.x, localVelocity.z);
        float speed = horizontalVelocity.magnitude;
        if (speed < 0.0001f)
            return Vector2.zero;

        float walkSpeed = Mathf.Max(0.01f, data.locomotionWalkSpeed);
        float runSpeed = Mathf.Max(walkSpeed + 0.01f, data.locomotionRunSpeed);
        float magnitude = speed <= walkSpeed ? speed / walkSpeed : 1f + Mathf.Clamp01((speed - walkSpeed) / (runSpeed - walkSpeed));
        return horizontalVelocity / speed * magnitude;
    }

    /// <summary>루트 모션의 이동, 회전을 적용. 공격 중에는 대상과의 최소 간격을 유지</summary>
    public void ApplyRootMotion(Vector3 deltaPosition, Quaternion deltaRotation)
    {
        Transform attackTarget = owner.StateMachine.CurrentState is EnemyAttackState && Player.Instance != null ? Player.Instance.transform : null;
        CheckKnockbackAnimation();
        if (!CanUseAgent())
        {
            ClearAttackReach();
            StopAttackPressure();
            return;
        }

        if (knockbackMotion.HasTrackedAnimation)
            deltaPosition = knockbackMotion.ConstrainRootMotion(deltaPosition);
        deltaPosition = ApplyRetreatRootMotion(deltaPosition);

        // 측정된 전진 곡선이 없으면 Animator의 이동량을 그대로 사용합니다.
        attackAdvanceMotion.Apply(owner.Combat.CurrentAttack, owner.AnimationController, transform.forward, ref deltaPosition);

        deltaPosition = ApplyAttackReach(deltaPosition, attackTarget);
        if (attackTarget != null)
            deltaPosition = ClampAttackAdvance(deltaPosition, attackTarget);
        else
            StopAttackPressure();

        navAgent.Move(deltaPosition);
        transform.rotation *= deltaRotation;
    }

    public void ApplyAttackContact(Player target, in DamageResult result)
    {
        float gap = target != null ? KnockBackPolicy.GetAttackContactGap(result, GetBodyWidth(target), target.Motor.Controller.radius) : result.ContactDistance;
        attackReachMotion.RecordContact(transform.position, target != null ? target.transform : null, gap, result.Request.SourceWeapon.WeaponGroup);

        if (KnockBackPolicy.CanApplyAttackPressure(result))
            StartAttackPressure(target, result.DefenseType);
        else
            StopAttackPressure();
    }

    public bool CanAssistNextAttack(EnemyAttackData attack)
    {
        Transform target = GetAttackReachTarget(attack);
        return target != null && attackReachMotion.CanBegin(transform.position, target, attack.WeaponGroup, attack.MaxDistance, CombatSettings.Current.AttackReachExtraDistance);
    }

    private Transform GetAttackReachTarget(EnemyAttackData attack) =>
        attack.HasHitWindow && ValidateAttackReach() ? Player.Instance.transform : null;

    public void BeginAttackReach(EnemyAttackData attack)
    {
        attackAdvanceMotion.Begin(attack, transform, data);
        retreatMotionScale = 1f;
        retreatMotionRemaining = 0f;
        if (attack == data.retreat && attack.RetreatDistance > 0f && attack.RetreatClipDistance > 0f)
        {
            StopKnockback();
            float distance = GetAvailableRetreatDistance(attack.RetreatDistance);
            retreatMotionScale = distance / attack.RetreatClipDistance;
            retreatMotionRemaining = distance;
        }

        Transform target = GetAttackReachTarget(attack);
        attackReachMotion.Begin(transform.position, target, attack.WeaponGroup, attack.MaxDistance, CombatSettings.Current.AttackReachExtraDistance);
    }

    private Vector3 ApplyRetreatRootMotion(Vector3 deltaPosition)
    {
        if (owner.Combat.CurrentAttack != data.retreat || data.retreat == null
            || data.retreat.RetreatDistance <= 0f || data.retreat.RetreatClipDistance <= 0f)
            return deltaPosition;

        Vector3 horizontal = new Vector3(deltaPosition.x, 0f, deltaPosition.z) * retreatMotionScale;
        float distance = horizontal.magnitude;
        if (distance > retreatMotionRemaining)
            horizontal *= retreatMotionRemaining / distance;
        if (horizontal.sqrMagnitude > 0f && navAgent.Raycast(navAgent.nextPosition + horizontal, out NavMeshHit hit))
        {
            horizontal = hit.position - navAgent.nextPosition;
            horizontal.y = 0f;
        }
        retreatMotionRemaining = Mathf.Max(0f, retreatMotionRemaining - horizontal.magnitude);
        return new Vector3(horizontal.x, deltaPosition.y, horizontal.z);
    }

    private Vector3 ApplyAttackReach(Vector3 deltaPosition, Transform attackTarget)
    {
        if (attackReachMotion.Target == null)
            return deltaPosition;

        Player target = Player.Instance;
        if (!ValidateAttackReach() || attackTarget != attackReachMotion.Target
            || owner.StateMachine.CurrentState is not EnemyAttackState attackState || !attackState.CanAssistAttackReach)
        {
            attackReachMotion.Stop();
            return deltaPosition;
        }

        return attackReachMotion.Apply(deltaPosition, transform.position, GetBodyWidth(target), CombatSettings.Current.AttackReachMaxForwardMultiplier);
    }

    private bool ValidateAttackReach()
    {
        if (attackReachMotion.TrackedTarget == null)
            return false;

        Player target = Player.Instance;
        bool validTarget = target != null && target.transform == attackReachMotion.TrackedTarget && target.isActiveAndEnabled
            && target.Motor.Controller.enabled && target.Stats.CanAct && !target.Stats.IsInvincible
            && !target.Execution.IsExecuting && target.StateMachine.CurrentState is not PlayerDodgeState;

        if (!owner.CanAct || owner.StateMachine.CurrentState is not EnemyAttackState || !validTarget
            || !owner.Sense.HasClearPathTo(target.cameraRoot.position)
            || !attackReachMotion.ValidateContact(transform.position, GetBodyWidth(target), CombatSettings.Current.AttackReachExtraDistance))
        {
            ClearAttackReach();
            return false;
        }
        return true;
    }

    public void ClearAttackReach()
    {
        attackReachMotion.Clear();
        retreatMotionScale = 1f;
        retreatMotionRemaining = 0f;
    }

    /// <summary>실제 이동량과 허용 이동량을 구해서 루트모션시 대상과의 최소 간격을 유지</summary>
    private Vector3 ClampAttackAdvance(Vector3 deltaPosition, Transform target)
    {
        Vector3 targetPosition = target.position;
        Vector3 targetOffset = targetPosition - transform.position;
        targetOffset.y = 0f;
        float distance = targetOffset.magnitude;
        if (distance < 0.0001f)
            return deltaPosition;

        float minimumDistance = GetBodyWidth(Player.Instance);
        if (attackPressureTarget != null && target != attackPressureTarget.transform)
            StopAttackPressure();
        ValidateAttackPressure();

        if (Vector3.Dot(deltaPosition, targetOffset / distance) > 0f && navAgent.Raycast(transform.position + deltaPosition, out NavMeshHit hit))
        {
            float verticalDistance = deltaPosition.y;
            deltaPosition = hit.position - transform.position;
            deltaPosition.y = verticalDistance;
        }

        if (attackPressureTarget != null)
            targetPosition += attackPressureTarget.Motor.ApplyAttackPressureAdvance(transform, deltaPosition);

        return KnockBackPolicy.ClampAdvance(deltaPosition, targetPosition - transform.position, minimumDistance);
    }

    public void FollowAttackPressure(Transform source) => knockbackMotion.FollowAttack(source, transform.position);

    public Vector3 ApplyAttackPressureAdvance(Transform source, Vector3 requestedDelta)
    {
        CheckKnockbackAnimation();
        if (!CanUseAgent())
            return Vector3.zero;

        Vector3 displacement = knockbackMotion.GetAttackPressureAdvance(source, requestedDelta, transform.position);
        if (displacement.sqrMagnitude <= 0f)
            return Vector3.zero;
        displacement = ClampDisplacementToNavMesh(displacement);
        Vector3 previousPosition = navAgent.nextPosition;
        navAgent.Move(displacement);
        return navAgent.nextPosition - previousPosition;
    }

    public void StopFollowingAttack(Transform source) => knockbackMotion.StopFollowingAttack(source);

    private void ValidateAttackPressure()
    {
        if (attackPressureTarget == null)
            return;

        bool canKeep = KnockBackPolicy.TryGetAttackPressureGeometry(attackPressureTarget.transform.position - transform.position, contactDirection, out Vector3 directionToTarget, out float lateralDistance)
            && CanContinueAttackPressure()
            && attackPressureTarget.Combat.CanReceiveAttackPressure(directionToTarget, pressureDefense)
            && attackPressureTarget.Motor.IsFollowingAttack(transform)
            && lateralDistance <= GetBodyWidth(attackPressureTarget);

        if (!canKeep)
            StopAttackPressure();
    }

    private bool CanContinueAttackPressure(bool requireActive = false) =>
        CanUseAgent() && owner.isActiveAndEnabled && owner.CanAct && owner.StateMachine?.CurrentState is EnemyAttackState attackState
        && (requireActive ? attackState.CanStartAttackPressure : attackState.CanMaintainAttackPressure);

    private void StartAttackPressure(Player target, DefenseType defense)
    {
        Vector3 direction = target != null ? target.transform.position - transform.position : Vector3.zero;
        direction.y = 0f;
        Vector3 directionToTarget = direction.normalized;
        bool canStart = target != null && direction.sqrMagnitude >= 0.0001f && CanContinueAttackPressure(true)
            && target.Combat.CanReceiveAttackPressure(directionToTarget, defense);
        StopAttackPressure();
        if (!canStart)
            return;

        attackPressureTarget = target;
        contactDirection = directionToTarget;
        pressureDefense = defense;
        target.Motor.FollowAttackPressure(transform);
    }

    private float GetBodyWidth(Player target) => navAgent.radius + target.Motor.Controller.radius;

    public void StopAttackPressure()
    {
        if (attackPressureTarget != null)
            attackPressureTarget.Motor.StopFollowingAttack(transform);
        attackPressureTarget = null;
    }

    private void OnDisable() => ResetMotionState();

    //============================= 넉백 코드 ==============================

    private Vector3 ClampDisplacementToNavMesh(Vector3 displacement)
    {
        Vector3 position = navAgent.nextPosition;
        if (!navAgent.Raycast(position + displacement, out NavMeshHit hit))
            return displacement;

        Vector3 allowedDisplacement = hit.position - position;
        allowedDisplacement.y = 0f;
        return allowedDisplacement;
    }

    /// <summary>방향과 최종 넉백 사양을 받아 NavMeshAgent 이동을 시작</summary>
    public void StartKnockback(Vector3 direction, KnockbackSpec spec)
    {
        knockbackMotion.Ready(direction, spec);
        knockbackMotion.TrackAnimation(owner.AnimationController.TrackedAnimationHash);
    }

    public void StartKnockback(in DamageResult result) => StartKnockback(result.HitDirection, KnockBackPolicy.DefenderKnockBack(result));

    /// <summary>넉백 멈춤</summary>
    public void StopKnockback() => knockbackMotion.Stop();

    private void CheckKnockbackAnimation()
    {
        if (knockbackMotion.HasTrackedAnimation)
            knockbackMotion.CheckAnimation(owner.AnimationController.TrackedAnimationHash);
    }

    public bool IsFollowingAttack(Transform source)
    {
        CheckKnockbackAnimation();
        return knockbackMotion.IsFollowingAttack(source);
    }

    //============================== Agent 코드 ========================

    /// <summary>추격을 멈추고 남은 이동 상태를 비운 뒤 에이전트를 비활성화</summary>
    public void DisableAgent()
    {
        Stop();
        ResetMotionState();
        navAgent.enabled = false;
    }

    /// <summary>행동을 선택할 때만 확인하는 이동 여유. 실제 이동은 기존 NavMesh와 루트 모션이 처리합니다.</summary>
    public bool HasRetreatSpace(float distance)
    {
        if (!CanUseAgent())
            return false;
        Vector3 direction = Quaternion.AngleAxis(180f, Vector3.up) * transform.forward;
        return !navAgent.Raycast(navAgent.nextPosition + direction * distance, out _);
    }

    private bool CanUseAgent() => navAgent != null && navAgent.enabled && navAgent.isOnNavMesh;
}

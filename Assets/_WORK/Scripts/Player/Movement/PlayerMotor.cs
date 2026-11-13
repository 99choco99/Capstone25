using UnityEngine;

[DefaultExecutionOrder(-200)]
[RequireComponent(typeof(CharacterController))]
public class PlayerMotor : MonoBehaviour
{
    public CharacterController Controller { get; private set; }

    [Header("움직임 설정")]
    public float MoveSpeed = 5f;
    public float SprintSpeed = 8f;
    public float GuardSpeed = 2f;
    public float rotationSpeed = 15f;

    [Header("점프 및 중력처리")]
    [Tooltip("캐릭터가 뛸 최고 높이")]
    [SerializeField] float jumpHeight = 2.0f;
    [Tooltip("점프 후 정점까지 도달하는 시간")]
    [SerializeField] float timeToJump = 0.4f;
    [Tooltip("떨어질 때 묵직함을 주는 배수")]
    [SerializeField] float fallMultiplier = 2.5f;
    [Tooltip("경사로에서 허공에 안 뜨게 잡아주는 힘")]
    [SerializeField] float groundedGravity = -5.0f;

    [Header("지면 체크")]
    [SerializeField] LayerMask groundLayer;
    [SerializeField] float groundCheckDistance = 0.15f;
    [Tooltip("플레이어 원점에서 바닥까지 착지로 인정할 거리")]
    [SerializeField, Min(0f)] float groundedDistance = 0.06f;

    // 내부 계산용 변수
    private float gravity;
    private float verticalSpeed;
    private Vector3 inputVelocity;

    private readonly KnockbackMotion knockbackMotion = new();
    private int knockbackReactionHash;
    private readonly AttackReachMotion attackReachMotion = new();
    private readonly AttackAdvanceMotion attackAdvanceMotion = new();
    private Player player;
    private float attackReachContactEndTime;
    private Enemy attackPressureTarget;
    private Vector3 contactDirection;
    private DefenseType pressureDefense;
    public float CurrentVerticalVelocity => verticalSpeed;

    public bool IsGrounded { get; private set; }

    //================================== 주요 로직 =================================

    private void LateUpdate()
    {
        StopFollowingIfReactionChanged();
        if (attackReachMotion.TrackedTarget != null)
            ValidateAttackReach(player.TargetingSystem.CurrentTarget);
        ValidateAttackPressure();
        if (!Controller.enabled)
        {
            StopKnockback();
            return;
        }

        Vector3 displacement = knockbackMotion.Step(Time.deltaTime);
        if (displacement.sqrMagnitude > 0f)
            Controller.Move(displacement);
    }

    //================================== 초기화 및 정리 =================================

    private void Awake()
    {
        Controller = GetComponent<CharacterController>();
        player = GetComponent<Player>();
        gravity = -(2 * jumpHeight) / (timeToJump * timeToJump);
    }

    private void OnDisable()
    {
        ClearAttackReach();
        StopAttackPressure();
        StopKnockback();
    }

    //================================== 이동 및 회전 =================================

    /// <summary>
    /// 움직임 값 설정
    /// </summary>
    public void SetMovement(Vector3 moveDirection)
    {
        Transform trackedTarget = attackReachMotion.TrackedTarget;
        if (trackedTarget != null && Vector3.Dot(moveDirection, trackedTarget.position - transform.position) < 0f)
            ClearAttackReach();
        inputVelocity = moveDirection;
    }

    /// <summary>
    /// 움직임 최종 적용
    /// </summary>
    public void ApplyMovement()
    {
        //수직 이동량
        if (IsGrounded && verticalSpeed < 0f)
        {
            verticalSpeed = groundedGravity;
        }
        else
        {
            float multiplier = verticalSpeed < 0f ? fallMultiplier : 1f;
            verticalSpeed += gravity * multiplier * Time.deltaTime;
        }
        Vector3 velocity = inputVelocity;
        velocity.y += verticalSpeed;
        Vector3 frameDisplacement = velocity * Time.deltaTime;

        if ((Controller.Move(frameDisplacement) & CollisionFlags.Sides) != 0)
            StopAttackReach();

        inputVelocity = Vector3.zero;
    }

    /// <summary>
    /// 루트모션시 움직임
    /// </summary>
    public void ApplyRootMotion(Vector3 deltaPosition, Quaternion deltaRotation)
    {
        StopFollowingIfReactionChanged();
        if (knockbackReactionHash != 0)
            deltaPosition = knockbackMotion.ConstrainRootMotion(deltaPosition);
        attackAdvanceMotion.TryApply(player.Combat.CurrentAttack, player.AnimatorController, transform.forward, 1f, ref deltaPosition);
        deltaPosition = ApplyAttackReach(deltaPosition);
        deltaPosition = ClampAttackAdvance(deltaPosition);

        if ((Controller.Move(deltaPosition) & CollisionFlags.Sides) != 0)
            StopAttackReach();
        transform.rotation *= deltaRotation;
    }

    /// <summary>
    /// 특정 방향으로 회전처리
    /// </summary>
    public void RotateToDirection(Vector3 direction)
    {
        direction.y = 0;
        if (direction.sqrMagnitude < 0.01f)
            return;
        Quaternion targetRotation = Quaternion.LookRotation(direction.normalized);
        transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation, rotationSpeed * Time.deltaTime);
    }

    /// <summary>
    /// 정해진 위치로 transform 설정
    /// </summary>
    public void SetTransform(Vector3 position, Quaternion rotation)
    {
        inputVelocity = Vector3.zero;
        verticalSpeed = 0f;
        StopKnockback();
        ClearAttackReach();
        StopAttackPressure();

        Controller.enabled = false;

        transform.SetPositionAndRotation(position, rotation);

        Controller.enabled = true;
    }

    //================================== 점프, 지면 판정 =================================

    /// <summary>
    /// 점프
    /// </summary>
    public void Jump()
    {
        if (IsGrounded)
        {
            verticalSpeed = Mathf.Abs(gravity) * timeToJump;
        }
    }

    /// <summary>
    /// 지면 체크
    /// </summary>
    public void HandleGroundCheck()
    {
        if (!Controller.enabled)
        {
            IsGrounded = false;
            return;
        }

        float radius = Controller.radius * 0.9f;
        float probeOffset = Controller.skinWidth + 0.05f;
        Vector3 sphereStart = transform.position + Vector3.up * (radius + probeOffset);
        float castDistance = probeOffset + Mathf.Max(0f, groundCheckDistance);

        IsGrounded = Physics.SphereCast(
            sphereStart, radius, Vector3.down, out RaycastHit hit, castDistance, groundLayer, QueryTriggerInteraction.Ignore)
            && Vector3.Angle(hit.normal, Vector3.up) <= Controller.slopeLimit
            && verticalSpeed <= 0f
            && hit.distance <= probeOffset + groundedDistance;
    }


    //================================== 넉백 및 피격 중 밀림 =================================

    /// <summary>
    /// 정해진 방향과 거리로 넉백 시작
    /// </summary>
    public void StartKnockback(Vector3 direction, KnockbackSpec spec)
    {
        knockbackMotion.Ready(direction, spec);
        knockbackReactionHash = player.AnimatorController.ReactionHash;
    }

    public void StartKnockback(in DamageResult result)
    {
        if (result.DefenseType == DefenseType.None)
        {
            ClearAttackReach();
        }
        StartKnockback(result.HitDirection, KnockBackPolicy.DefenderKnockBack(result));
    }

    /// <summary>
    /// 넉백 종료
    /// </summary>
    public void StopKnockback()
    {
        knockbackMotion.Stop();
        knockbackReactionHash = 0;
    }

    private void StopFollowingIfReactionChanged()
    {
        if (knockbackReactionHash != 0 && knockbackReactionHash != player.AnimatorController.ReactionHash)
        {
            knockbackMotion.StopFollowingAttack();
            knockbackReactionHash = 0;
        }
    }

    public bool IsFollowingAttack(Transform source)
    {
        StopFollowingIfReactionChanged();
        return knockbackMotion.IsFollowingAttack(source);
    }

    public void FollowAttackPressure(Transform source, float gap)
    {
        knockbackMotion.FollowAttack(source, gap, transform.position);
    }

    public Vector3 ApplyAttackPressureAdvance(Transform source, Vector3 requestedDelta)
    {
        StopFollowingIfReactionChanged();
        if (!Controller.enabled)
            return Vector3.zero;

        Vector3 displacement = knockbackMotion.GetAttackPressureAdvance(source, requestedDelta, transform.position);
        if (displacement.sqrMagnitude <= 0f)
            return Vector3.zero;
        Vector3 previousPosition = transform.position;
        Controller.Move(displacement);
        return transform.position - previousPosition;
    }

    public void StopFollowingAttack(Transform source)
    {
        knockbackMotion.StopFollowingAttack(source);
    }

    //================================== 공격 할 때 거리 보정 =================================

    public void PrepareAttackReach(PlayerAttackData attack)
    {
        attackAdvanceMotion.Begin(attack, transform, opening: player.Combat.FirstAttackData, sprint: player.Combat.SprintAttackData);
        if (!attack.HasHitWindow)
        {
            ClearAttackReach();
            return;
        }

        Enemy target = player.TargetingSystem.CurrentTarget;
        if (!ValidateAttackReach(target))
            return;

        Vector3 direction = target.transform.position - transform.position;
        direction.y = 0f;
        float bodyWidth = Controller.radius + target.Motor.BodyRadius;
        Weapon weapon = player.Combat.CurrentWeapon;

        float fallbackGap = Mathf.Max(bodyWidth, weapon.GetForwardReach(direction.normalized) + target.Motor.BodyRadius);
        attackReachMotion.Begin(transform.position, target.transform, weapon.HitGroup, attack.MaxDistance, CombatSettings.Current.AttackReachExtraDistance, preserveContact: true, fallbackGap: fallbackGap);
    }

    private Vector3 ApplyAttackReach(Vector3 deltaPosition)
    {
        if (attackReachMotion.Target == null)
            return deltaPosition;

        Enemy target = player.TargetingSystem.CurrentTarget;
        if (!ValidateAttackReach(target))
            return deltaPosition;

        if (player.StateMachine.CurrentState is not PlayerAttackState attackState || !attackState.CanAssistAttackReach)
        {
            attackReachMotion.Stop();
            return deltaPosition;
        }

        float bodyWidth = Controller.radius + target.Motor.BodyRadius;
        return attackReachMotion.Apply(deltaPosition, transform.position, bodyWidth, CombatSettings.Current.AttackReachMaxForwardMultiplier);
    }

    public void RecordAttackContact(Enemy target, in DamageResult result)
    {
        if (target == null || target != player.TargetingSystem.CurrentTarget)
        {
            ClearAttackReach();
            return;
        }

        float gap = KnockBackPolicy.GetAttackContactGap(result, Controller.radius + target.Motor.BodyRadius, target.Motor.BodyRadius);
        attackReachMotion.RecordContact(transform.position, target.transform, gap, result.Request.SourceWeapon.HitGroup);
        attackReachContactEndTime = Time.time + CombatSettings.Current.AttackReachContactMemoryDuration;
    }

    /// <summary>
    /// 공격보정이 유효한지
    /// </summary>
    private bool ValidateAttackReach(Enemy target)
    {
        if (target == null)
        {
            ClearAttackReach();
            return false;
        }

        // 이전 대상의 기록은 버리되, 현재 락온 대상으로 새 보정은 시작할 수 있습니다.
        Transform trackedTarget = attackReachMotion.TrackedTarget;
        if ((trackedTarget != null && trackedTarget != target.transform) || (attackReachMotion.ContactTarget != null && Time.time >= attackReachContactEndTime))
            ClearAttackReach();

        PlayerState currentState = player.StateMachine.CurrentState;
        if (!CanKeepAttackReach(target, currentState))
        {
            ClearAttackReach();
            return false;
        }
        if (currentState is not PlayerAttackState)
            StopAttackReach();
        return true;
    }

    private bool CanKeepAttackReach(Enemy target, PlayerState currentState)
    {
        // 가드와 지상 이동 중에는 추가 전진 없이 직전 접촉 기록만 유지할 수 있다.
        if (currentState is not (PlayerAttackState or PlayerGuardState or PlayerGroundedState)
            || !player.Stats.CanAct)
            return false;

        // 직전 기록은 같은 적과 같은 무기 그룹에만 사용할 수 있다.
        if (attackReachMotion.ContactTarget != null
            && !attackReachMotion.HasContact(target.transform, player.Combat.CurrentWeapon.HitGroup))
            return false;

        // 쓰러졌거나 무적인 적, 후퇴 공격 중인 적에게는 따라붙지 않는다.
        if (!target.CanBeAttackMovementTarget)
            return false;
        EnemyAttackData currentAttack = target.Combat.CurrentAttack;
        if (currentAttack != null && currentAttack == target.Stats.Data.retreatAttack)
            return false;

        // 장애물과 직전 접촉에서 벗어난 거리를 확인한다.
        if (!target.Sense.HasClearPathTo(player.cameraRoot.position))
            return false;
        float bodyWidth = Controller.radius + target.Motor.BodyRadius;
        return attackReachMotion.ValidateContact(transform.position, bodyWidth, CombatSettings.Current.AttackReachExtraDistance);
    }

    public void StopAttackReach()
    {
        attackReachMotion.Stop();
    }

    private void ClearAttackReach()
    {
        attackReachMotion.Clear();
        attackReachContactEndTime = 0f;
    }

    //================================== 공격 받을 떄 보정 =================================

    public void StartAttackPressure(Enemy target, in DamageResult result)
    {
        Vector3 direction = target != null ? target.transform.position - transform.position : Vector3.zero;
        direction.y = 0f;
        if (target == null || direction.sqrMagnitude < 0.0001f || !CanContinueAttackPressure(requireActive: true)
            || !target.Combat.CanReceiveAttackPressure(direction.normalized, result.DefenseType))
        {
            StopAttackPressure();
            return;
        }

        StopAttackPressure();
        attackPressureTarget = target;
        float bodyWidth = Controller.radius + target.Motor.BodyRadius;
        float goalGap = KnockBackPolicy.GetAttackPressureGap(result, bodyWidth, target.Motor.BodyRadius);
        contactDirection = direction.normalized;
        pressureDefense = result.DefenseType;
        target.Motor.FollowAttackPressure(transform, goalGap);
    }

    private Vector3 ClampAttackAdvance(Vector3 deltaPosition)
    {
        bool hasPressure = ValidateAttackPressure();
        Enemy target = hasPressure ? attackPressureTarget : player.TargetingSystem.CurrentTarget;
        if (target == null || (!hasPressure && attackReachMotion.Target != target.transform))
            return deltaPosition;

        Vector3 targetPosition = target.transform.position;
        if (hasPressure)
            targetPosition += target.Motor.ApplyAttackPressureAdvance(transform, deltaPosition);
        Vector3 direction = targetPosition - transform.position;
        direction.y = 0f;
        float currentDistance = direction.magnitude;
        if (currentDistance < 0.0001f)
            return deltaPosition;
        direction /= currentDistance;
        float bodyWidth = Controller.radius + target.Motor.BodyRadius;
        return KnockBackPolicy.ClampAdvance(deltaPosition, direction, currentDistance, bodyWidth);
    }

    private bool ValidateAttackPressure()
    {
        if (attackPressureTarget == null)
            return false;

        if (!KnockBackPolicy.TryGetAttackPressureGeometry(attackPressureTarget.transform.position - transform.position, contactDirection, out Vector3 directionToTarget, out float lateralDistance)
            || !CanContinueAttackPressure()
            || player.IsLockOn && player.TargetingSystem.CurrentTarget.transform != attackPressureTarget.transform
            || !attackPressureTarget.Combat.CanReceiveAttackPressure(directionToTarget, pressureDefense)
            || !attackPressureTarget.Motor.IsFollowingAttack(transform)
            || lateralDistance > Controller.radius + attackPressureTarget.Motor.BodyRadius)
        {
            StopAttackPressure();
            return false;
        }

        return true;
    }

    private bool CanContinueAttackPressure(bool requireActive = false)
    {
        return player.isActiveAndEnabled
            && player.Stats.CanAct
            && player.StateMachine?.CurrentState is PlayerAttackState attackState
            && (requireActive
            ? attackState.CanApplyAttackPressure
            : attackState.CanMaintainAttackPressure);
    }

    public void StopAttackPressure()
    {
        if (attackPressureTarget != null)
            attackPressureTarget.Motor.StopFollowingAttack(transform);
        attackPressureTarget = null;
    }
}

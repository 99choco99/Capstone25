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
    [SerializeField] private float jumpHeight = 2.0f;
    [Tooltip("점프 후 정점까지 도달하는 시간")]
    [SerializeField] private float timeToJump = 0.4f;
    [Tooltip("떨어질 때 묵직함을 주는 배수")]
    [SerializeField] private float fallMultiplier = 2.5f;
    [Tooltip("경사로에서 허공에 안 뜨게 잡아주는 힘")]
    [SerializeField] private float groundedGravity = -5.0f;

    [Header("지면 체크")]
    [SerializeField] private LayerMask groundLayer;
    [SerializeField] private float groundCheckDistance = 0.15f;
    [Tooltip("플레이어 원점에서 바닥까지 착지로 인정할 거리")]
    [SerializeField, Min(0f)] private float groundedDistance = 0.06f;

    private float gravity;
    private float verticalSpeed;
    private Vector3 inputVelocity;

    private readonly KnockbackMotion knockbackMotion = new();
    private readonly AttackReachMotion reachMotion = new();
    private readonly AttackAdvanceMotion advanceMotion = new();
    private Player player;
    private float contactEndTime;
    private Enemy pressureTarget;
    private Vector3 contactDirection;
    private DefenseType pressureDefense;

    public float CurrentVerticalVelocity => verticalSpeed;
    public bool IsGrounded { get; private set; }

    private void Awake()
    {
        Controller = GetComponent<CharacterController>();
        player = GetComponent<Player>();
        gravity = -(2f * jumpHeight) / (timeToJump * timeToJump);
    }

    private void OnDisable()
    {
        ClearAttackReach();
        StopAttackPressure();
        StopKnockback();
    }

    private void LateUpdate()
    {
        CheckKnockbackAnimation();
        if (reachMotion.TrackedTarget != null)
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

    //================================== 이동 및 회전 =================================

    public void SetMovement(Vector3 moveDirection)
    {
        Transform trackedTarget = reachMotion.TrackedTarget;
        if (trackedTarget != null && Vector3.Dot(moveDirection, trackedTarget.position - transform.position) < 0f)
            ClearAttackReach();
        inputVelocity = moveDirection;
    }

    public void ApplyMovement()
    {
        if (IsGrounded && verticalSpeed < 0f)
            verticalSpeed = groundedGravity;
        else
            verticalSpeed += gravity * (verticalSpeed < 0f ? fallMultiplier : 1f) * Time.deltaTime;

        Vector3 velocity = inputVelocity;
        velocity.y += verticalSpeed;

        if ((Controller.Move(velocity * Time.deltaTime) & CollisionFlags.Sides) != 0)
            StopAttackReach();

        inputVelocity = Vector3.zero;
    }

    public void ApplyRootMotion(Vector3 deltaPosition, Quaternion deltaRotation)
    {
        CheckKnockbackAnimation();
        if (knockbackMotion.HasTrackedAnimation)
            deltaPosition = knockbackMotion.ConstrainRootMotion(deltaPosition);
        advanceMotion.Apply(player.Combat.CurrentAttack, player.AnimatorController, transform.forward, ref deltaPosition);
        deltaPosition = ApplyAttackReach(deltaPosition);
        deltaPosition = ClampAttackAdvance(deltaPosition);

        if ((Controller.Move(deltaPosition) & CollisionFlags.Sides) != 0)
            StopAttackReach();
        transform.rotation *= deltaRotation;
    }

    public void RotateToDirection(Vector3 direction)
    {
        direction.y = 0f;
        if (direction.sqrMagnitude < 0.01f)
            return;
        transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(direction.normalized), rotationSpeed * Time.deltaTime);
    }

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

    public void Jump()
    {
        if (IsGrounded)
            verticalSpeed = Mathf.Abs(gravity) * timeToJump;
    }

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

        IsGrounded = Physics.SphereCast(sphereStart, radius, Vector3.down, out RaycastHit hit, castDistance, groundLayer, QueryTriggerInteraction.Ignore)
            && Vector3.Angle(hit.normal, Vector3.up) <= Controller.slopeLimit
            && verticalSpeed <= 0f
            && hit.distance <= probeOffset + groundedDistance;
    }

    //================================== 넉백 및 피격 중 밀림 =================================

    public void StartKnockback(Vector3 direction, KnockbackSpec spec)
    {
        knockbackMotion.Ready(direction, spec);
        knockbackMotion.TrackAnimation(player.AnimatorController.TrackedAnimationHash);
    }

    public void StartKnockback(in DamageResult result)
    {
        if (result.DefenseType == DefenseType.None)
            ClearAttackReach();
        StartKnockback(result.HitDirection, KnockBackPolicy.DefenderKnockBack(result));
    }

    public void StopKnockback() => knockbackMotion.Stop();

    private void CheckKnockbackAnimation()
    {
        if (knockbackMotion.HasTrackedAnimation)
            knockbackMotion.CheckAnimation(player.AnimatorController.TrackedAnimationHash);
    }

    public bool IsFollowingAttack(Transform source)
    {
        CheckKnockbackAnimation();
        return knockbackMotion.IsFollowingAttack(source);
    }

    public void FollowAttackPressure(Transform source) => knockbackMotion.FollowAttack(source, transform.position);
    public void StopFollowingAttack(Transform source) => knockbackMotion.StopFollowingAttack(source);

    public Vector3 ApplyAttackPressureAdvance(Transform source, Vector3 requestedDelta)
    {
        CheckKnockbackAnimation();
        if (!Controller.enabled)
            return Vector3.zero;

        Vector3 displacement = knockbackMotion.GetAttackPressureAdvance(source, requestedDelta, transform.position);
        if (displacement.sqrMagnitude <= 0f)
            return Vector3.zero;
        Vector3 previousPosition = transform.position;
        Controller.Move(displacement);
        return transform.position - previousPosition;
    }

    //================================== 공격 할 때 거리 보정 =================================

    private float GetBodyWidth(Enemy target) => Controller.radius + target.Motor.BodyRadius;

    public void PrepareAttackReach(PlayerAttackData attack)
    {
        advanceMotion.Begin(attack, transform, null, player.Combat.FirstAttackData, player.Combat.SprintAttackData);

        Enemy target = player.TargetingSystem.CurrentTarget;
        if (!ValidateAttackReach(target))
            return;

        Vector3 direction = target.transform.position - transform.position;
        direction.y = 0f;
        Weapon weapon = player.Combat.CurrentWeapon;
        float fallbackGap = Mathf.Max(GetBodyWidth(target), weapon.GetForwardReach(direction.normalized) + target.Motor.BodyRadius);
        reachMotion.Begin(transform.position, target.transform, weapon.WeaponGroup, attack.MaxDistance, CombatSettings.Current.AttackReachExtraDistance, true, fallbackGap);
    }

    private Vector3 ApplyAttackReach(Vector3 deltaPosition)
    {
        if (reachMotion.Target == null)
            return deltaPosition;

        Enemy target = player.TargetingSystem.CurrentTarget;
        if (!ValidateAttackReach(target))
            return deltaPosition;

        if (player.StateMachine.CurrentState is not PlayerAttackState attackState || !attackState.CanAssistAttackReach)
        {
            reachMotion.Stop();
            return deltaPosition;
        }

        return reachMotion.Apply(deltaPosition, transform.position, GetBodyWidth(target), CombatSettings.Current.AttackReachMaxForwardMultiplier);
    }

    public void ApplyAttackContact(Enemy target, in DamageResult result)
    {
        if (target == null || target != player.TargetingSystem.CurrentTarget)
        {
            ClearAttackReach();
        }
        else
        {
            float gap = KnockBackPolicy.GetAttackContactGap(result, GetBodyWidth(target), target.Motor.BodyRadius);
            reachMotion.RecordContact(transform.position, target.transform, gap, result.Request.SourceWeapon.WeaponGroup);
            contactEndTime = Time.time + CombatSettings.Current.AttackReachContactMemoryDuration;
        }

        if (KnockBackPolicy.CanApplyAttackPressure(result))
            StartAttackPressure(target, result);
        else
            StopAttackPressure();
    }

    private bool ValidateAttackReach(Enemy target)
    {
        if (target == null)
        {
            ClearAttackReach();
            return false;
        }

        PlayerState currentState = player.StateMachine.CurrentState;
        EnemyAttackData enemyAttack = target.Combat.CurrentAttack;
        bool canKeep = currentState is PlayerAttackState or PlayerGuardState or PlayerGroundedState
            && player.Stats.CanAct
            && target.CanBeAttackMovementTarget
            && (enemyAttack == null || enemyAttack != target.Stats.Data.retreat)
            && target.Sense.HasClearPathTo(player.cameraRoot.position);

        if (!canKeep)
        {
            ClearAttackReach();
            return false;
        }

        // 이전 검격의 접촉이 끊겼어도 이번 표적은 유효하다. 다음 공격은 무기의 기본 거리에서 시작한다.
        Transform trackedTarget = reachMotion.TrackedTarget;
        bool targetChanged = trackedTarget != null && trackedTarget != target.transform;
        bool contactExpired = reachMotion.ContactTarget != null && (Time.time >= contactEndTime
            || !reachMotion.HasContact(target.transform, player.Combat.CurrentWeapon.WeaponGroup)
            || !reachMotion.ValidateContact(transform.position, GetBodyWidth(target), CombatSettings.Current.AttackReachExtraDistance));
        if (targetChanged || contactExpired)
            ClearAttackReach();
        else if (currentState is not PlayerAttackState)
            StopAttackReach();
        return true;
    }

    public void StopAttackReach() => reachMotion.Stop();

    private void ClearAttackReach()
    {
        reachMotion.Clear();
        contactEndTime = 0f;
    }

    //================================== 공격 받을 때 보정 =================================

    private void StartAttackPressure(Enemy target, in DamageResult result)
    {
        Vector3 direction = target != null ? target.transform.position - transform.position : Vector3.zero;
        direction.y = 0f;
        bool canStart = target != null && direction.sqrMagnitude >= 0.0001f && CanContinuePressure(true)
            && target.Combat.CanReceiveAttackPressure(direction.normalized, result.DefenseType);
        StopAttackPressure();
        if (!canStart)
            return;

        pressureTarget = target;
        contactDirection = direction.normalized;
        pressureDefense = result.DefenseType;
        target.Motor.FollowAttackPressure(transform);
    }

    private Vector3 ClampAttackAdvance(Vector3 deltaPosition)
    {
        bool hasPressure = ValidateAttackPressure();
        Enemy target = hasPressure ? pressureTarget : player.TargetingSystem.CurrentTarget;
        if (target == null || (!hasPressure && reachMotion.Target != target.transform))
            return deltaPosition;

        Vector3 targetPosition = target.transform.position;
        if (hasPressure)
            targetPosition += target.Motor.ApplyAttackPressureAdvance(transform, deltaPosition);
        return KnockBackPolicy.ClampAdvance(deltaPosition, targetPosition - transform.position, GetBodyWidth(target));
    }

    private bool ValidateAttackPressure()
    {
        if (pressureTarget == null)
            return false;

        bool canKeep = KnockBackPolicy.TryGetAttackPressureGeometry(pressureTarget.transform.position - transform.position, contactDirection, out Vector3 directionToTarget, out float lateralDistance)
            && CanContinuePressure()
            && (!player.IsLockOn || player.TargetingSystem.CurrentTarget.transform == pressureTarget.transform)
            && pressureTarget.Combat.CanReceiveAttackPressure(directionToTarget, pressureDefense)
            && pressureTarget.Motor.IsFollowingAttack(transform)
            && lateralDistance <= GetBodyWidth(pressureTarget);

        if (!canKeep)
            StopAttackPressure();
        return canKeep;
    }

    private bool CanContinuePressure(bool requireActive = false) =>
        player.isActiveAndEnabled && player.Stats.CanAct && player.StateMachine?.CurrentState is PlayerAttackState attackState
        && (requireActive ? attackState.CanStartAttackPressure : attackState.CanMaintainAttackPressure);

    public void StopAttackPressure()
    {
        if (pressureTarget != null)
            pressureTarget.Motor.StopFollowingAttack(transform);
        pressureTarget = null;
    }
}

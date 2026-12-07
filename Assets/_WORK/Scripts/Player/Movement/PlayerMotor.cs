using UnityEngine;

[DefaultExecutionOrder(-200)]
[RequireComponent(typeof(CharacterController))]
public class PlayerMotor : KnockbackMotor
{
    public CharacterController Controller { get; private set; }

    [Header("움직임 설정")]
    [Tooltip("기본 이동 속도 (m/s)")]
    public float MoveSpeed = 5f;
    [Tooltip("질주할 때의 이동 속도 (m/s)")]
    public float SprintSpeed = 8f;
    [Tooltip("가드를 유지하며 걷는 속도 (m/s)")]
    public float GuardSpeed = 2f;
    [Tooltip("값이 클수록 목표 방향으로 빠르게 돌아섭니다.")]
    [SerializeField] private float rotationSpeed = 15f;

    [Header("점프 및 중력처리")]
    [Tooltip("점프 시작점에서 정점까지의 높이 (m)")]
    [SerializeField] private float jumpHeight = 2.0f;
    [Tooltip("점프 시작부터 정점까지 걸리는 시간 (초)")]
    [SerializeField] private float timeToJump = 0.4f;
    [Tooltip("하강할 때 중력에 곱하는 배율")]
    [SerializeField] private float fallMultiplier = 2.5f;
    [Tooltip("접지 중 경사면을 따라 내려가는 수직 속도 (m/s, 음수)")]
    [SerializeField] private float groundedGravity = -5.0f;

    [Header("지면 체크")]
    [Tooltip("발밑 검사에서 바닥으로 인정할 레이어")]
    [SerializeField] private LayerMask groundLayer;
    [Tooltip("발밑의 바닥을 접지로 인정하는 거리 (m)")]
    [SerializeField, Min(0f)] private float groundedDistance = 0.06f;

    private float gravity;
    private float verticalSpeed;
    private Vector3 inputVelocity;

    private Player player;

    public bool CanLand => IsGrounded && verticalSpeed < 0f;
    public bool IsGrounded { get; private set; }

    //========== 초기화 및 갱신 ==========

    private void Awake()
    {
        Controller = GetComponent<CharacterController>();
        player = GetComponent<Player>();
        gravity = -(2f * jumpHeight) / (timeToJump * timeToJump);
    }

    private void OnDisable()
    {
        StopAnimPush();
        StopKnockback();
    }

    private void LateUpdate()
    {
        CheckKnockbackAnimation();
        ValidateAnimPush();
        if (!Controller.enabled)
        {
            StopKnockback();
            return;
        }

        Vector3 displacement = knockbackCalculator.Step(Time.deltaTime);
        if (displacement.sqrMagnitude > 0f)
            Controller.Move(displacement);
    }

    //========== 공격 전진 ==========

    public void HandleRootMotion(Vector3 deltaPosition, Quaternion deltaRotation)
    {
        CheckKnockbackAnimation();
        if (player.StateMachine.CurrentState is PlayerAttackState attackState)
            attackState.AssistCounterReach(ref deltaPosition);

        AnimPush(deltaPosition);
        Controller.Move(deltaPosition);
        transform.rotation *= deltaRotation;
    }

    //========== 공격 적중 후 밀기 (AnimPush) ==========

    protected override bool CanStartAnimPush => player.StateMachine?.CurrentState is PlayerAttackState attack && attack.CanStartAnimPush;

    //========== 피격 후 밀림 (AnimPush) ==========

    protected override bool CanReceiveAnimPush(Vector3 hitDirection, DefenseType defense)
    {
        if (!player.CanAct)
            return false;

        PlayerState currentState = player.StateMachine?.CurrentState;
        if (defense == DefenseType.None)
            return currentState is PlayerHitState || (currentState is PlayerGuardState guardState && guardState.IsRecoveringFromHit);

        return currentState is PlayerGuardState && DefenseRules.IsFrontAttack(transform.forward, hitDirection, player.Combat.GuardAngle);
    }

    internal override void ApplyAnimPush(Vector3 displacement) => Controller.Move(displacement);

    //========== 넉백 ==========

    protected override int TrackedAnimationHash => player.AnimatorController.TrackedAnimationHash;

    //========== 이동 및 회전 ==========

    public void SetMoveVelocity(Vector3 velocity) => inputVelocity = velocity;

    public void ApplyMovement()
    {
        if (IsGrounded && verticalSpeed < 0f)
            verticalSpeed = groundedGravity;
        else
            verticalSpeed += gravity * (verticalSpeed < 0f ? fallMultiplier : 1f) * Time.deltaTime;

        Vector3 velocity = inputVelocity;
        velocity.y += verticalSpeed;

        Controller.Move(velocity * Time.deltaTime);
        inputVelocity = Vector3.zero;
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
        StopAnimPush();

        Controller.enabled = false;
        transform.SetPositionAndRotation(position, rotation);
        Controller.enabled = true;
    }

    //========== 점프 및 지면 판정 ==========

    internal void Jump() => verticalSpeed = Mathf.Abs(gravity) * timeToJump;

    /// <summary>지면 체크</summary>
    public void HandleGroundCheck()
    {
        if (!Controller.enabled || verticalSpeed > 0f)
        {
            IsGrounded = false;
            return;
        }

        float radius = Controller.radius * 0.9f;
        float probeOffset = Controller.skinWidth + 0.05f;
        Vector3 sphereStart = transform.position + Vector3.up * (radius + probeOffset);
        float castDistance = probeOffset + groundedDistance;

        IsGrounded = Physics.SphereCast(sphereStart, radius, Vector3.down, out RaycastHit hit, castDistance, groundLayer, QueryTriggerInteraction.Ignore)
            && Vector3.Angle(hit.normal, Vector3.up) <= Controller.slopeLimit;
    }
}

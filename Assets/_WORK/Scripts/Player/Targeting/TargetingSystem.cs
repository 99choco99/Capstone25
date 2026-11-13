using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(PlayerExecution))]
public class TargetingSystem : MonoBehaviour
{
    [Header("검색 레이어")]
    [SerializeField] private LayerMask targetLayer;
    [Tooltip("장애물")]
    [SerializeField] private LayerMask obstacleLayer;

    [Header("락온 검색")]
    [Tooltip("락온을 허용하는 반각")]
    [SerializeField, Range(0f, 180f)] private float lockOnHalfAngle = 45f;
    [Tooltip("락온 최대 거리")]
    [SerializeField, Min(0.1f)] private float lockOnRange = 10f;

    [Header("타겟 전환")]
    [SerializeField, Min(0f)] private float targetChangeCooldown = 0.25f;
    [SerializeField, Min(0f)] private float minimumChangeAngle = 2f;
    [Tooltip("타겟 변경 요구 마우스 이동량(px)")]
    [SerializeField, Min(0f)] private float targetChangePixels = 60f;

    [Header("락온 유지")]
    [Tooltip("락온을 유지하는 거리 배율")]
    [SerializeField, Min(1f)] private float unlockRangeMultiplier = 1.15f;
    [Tooltip("락온을 유지하는 시간")]
    [SerializeField, Min(0f)] private float occlusionTime = 1f;

    private Enemy currentTarget;

    public Enemy CurrentTarget => currentTarget == null ? null : currentTarget;
    public bool HasTarget => CurrentTarget != null;

    private readonly Collider[] overlapBuffer = new Collider[20];
    private readonly HashSet<Enemy> checkedDeathblowTargets = new();

    private UnityEngine.Camera mainCamera;
    private Transform cameraTransform;
    private PlayerExecution playerExecution;
    private float lastChangeTime;
    private float occludedDuration;
    private bool canChangeTarget = true;
    private float totalMouseMoveX;

    [Header("인살 UI 갱신")]
    [SerializeField, Min(0f)] private float deathblowUiRefreshInterval = 0.12f;
    private DeathblowPlan cachedUiPlan;

    private float lastDeathblowUiCheckTime = float.NegativeInfinity;

    private void Awake()
    {
        ConnectCamera();
        playerExecution = GetComponent<PlayerExecution>();
    }

    private void Update()
    {
        if (!ReferenceEquals(currentTarget, null))
            ValidateCurrentTarget();
    }

    /// <summary>
    /// 현재 타켓이 유효한지 장애물 및 거리 검사. 
    /// </summary>
    private void ValidateCurrentTarget()
    {
        Enemy target = CurrentTarget;

        if (target == null || target.IsDead)
        {
            DeselectTarget();
            return;
        }

        float unlockRange = lockOnRange * unlockRangeMultiplier;
        float maxSqrDistance = unlockRange * unlockRange;
        float sqrDistance = (transform.position - target.transform.position).sqrMagnitude;
        if (sqrDistance > maxSqrDistance)
        {
            DeselectTarget();
            return;
        }

        if (!ConnectCamera())
            return;

        if (!IsOccluded(target))
        {
            occludedDuration = 0f;
            return;
        }

        occludedDuration += Time.deltaTime;
        if (occludedDuration >= occlusionTime)
            DeselectTarget();
    }

    /// <summary>
    /// 락온 on/off 함수
    /// </summary>
    public void ToggleTarget()
    {
        if (CurrentTarget != null)
        {
            DeselectTarget();
            return;
        }

        Enemy target = FindBestTarget(0f);
        if (target != null)
            SelectTarget(target);
    }

    /// <summary>
    /// 타겟 변경
    /// 마우스 이동을 누적하고, 정지하거나 방향을 바꾼 뒤 다음 전환을 허용
    /// </summary>
    public void UpdateTargetChange(float mouseInputX)
    {
        if (mouseInputX == 0f)
        {
            totalMouseMoveX = 0f;
            canChangeTarget = true;
            return;
        }

        if (totalMouseMoveX != 0f && Mathf.Sign(mouseInputX) != Mathf.Sign(totalMouseMoveX))
        {
            totalMouseMoveX = 0f;
            canChangeTarget = true;
        }

        totalMouseMoveX += mouseInputX;

        if (CurrentTarget == null || !canChangeTarget)
            return;
        if (Mathf.Abs(totalMouseMoveX) < targetChangePixels)
            return;

        canChangeTarget = false;
        if (Time.time < lastChangeTime + targetChangeCooldown)
            return;

        Enemy nextTarget = FindBestTarget(Mathf.Sign(totalMouseMoveX));
        if (nextTarget != null)
            SelectTarget(nextTarget);
    }

    /// <summary>
    /// 락온 후보를 검사하면서 가장 적합한 타겟 선정
    /// </summary>
    private Enemy FindBestTarget(float changeDirection)
    {
        if (!ConnectCamera())
            return null;

        int hitCount = Physics.OverlapSphereNonAlloc(transform.position, lockOnRange, overlapBuffer, targetLayer, QueryTriggerInteraction.Collide);
        Enemy bestTarget = null;
        float nearestDistance = float.PositiveInfinity;

        Vector3 cameraForward = cameraTransform.forward;
        cameraForward.y = 0f;
        cameraForward.Normalize();

        float currentAngle = 0f;
        if (changeDirection != 0f && CurrentTarget != null)
        {
            Vector3 currentDirection = CurrentTarget.transform.position - cameraTransform.position;
            currentDirection.y = 0f;
            currentAngle = Vector3.SignedAngle(cameraForward, currentDirection, Vector3.up);
        }

        float minimumViewDot = Mathf.Cos(lockOnHalfAngle * Mathf.Deg2Rad);
        for (int i = 0; i < hitCount; i++)
        {
            Collider candidateCollider = overlapBuffer[i];
            if (candidateCollider == null)
                continue;

            candidateCollider.TryGetComponent(out Enemy target);
            if (target == null || target.IsDead)
                continue;

            if (!GetDirection(target, minimumViewDot, out Vector3 direction))
                continue;

            if (target == CurrentTarget)
                continue;

            // 전환할 때는 카메라 중앙이 아니라 현재 대상의 좌우를 기준
            if (changeDirection != 0f)
            {
                float angle = Vector3.SignedAngle(cameraForward, direction, Vector3.up);
                angle = Mathf.DeltaAngle(currentAngle, angle);

                if (changeDirection > 0f && angle < minimumChangeAngle)
                    continue;
                if (changeDirection < 0f && angle > -minimumChangeAngle)
                    continue;
            }

            float distance = direction.magnitude;
            if (distance >= nearestDistance)
                continue;

            nearestDistance = distance;
            bestTarget = target;
        }

        return bestTarget;
    }

    /// <summary>
    /// 락온 타겟으로 선택
    /// </summary>
    public void SelectTarget(Enemy target)
    {
        if (target == null || target.IsDead || CurrentTarget == target)
            return;

        currentTarget = target;
        lastChangeTime = Time.time;
        occludedDuration = 0f;
        canChangeTarget = false;
        lastDeathblowUiCheckTime = float.NegativeInfinity;
    }

    /// <summary>
    /// 락온 지정 해제
    /// </summary>
    public void DeselectTarget()
    {
        if (ReferenceEquals(currentTarget, null))
            return;

        currentTarget = null;
        occludedDuration = 0f;
        canChangeTarget = true;
        totalMouseMoveX = 0f;
        lastDeathblowUiCheckTime = float.NegativeInfinity;
    }

    //==================인살 관련 타겟팅 =============================

    /// <summary>
    /// 인살 계획 반환
    /// 화면 안의 현재 락온 대상 우선, 아니면 인살 가능한 적 중 락온 우선순위로 선택
    /// </summary>
    public bool GetDeathblowPlan(out DeathblowPlan plan)
    {
        plan = default;
        if (playerExecution.IsExecuting || !ConnectCamera())
            return false;

        //락온 적이 있으면 바로 반환
        Enemy lockedEnemy = CurrentTarget;
        if (lockedEnemy != null && IsOnScreen(lockedEnemy) && playerExecution.CanDeathblowPlan(lockedEnemy, out plan))
            return true;

        float searchRange = Mathf.Min(lockOnRange, playerExecution.MaxExecutionDistance);
        int hitCount = Physics.OverlapSphereNonAlloc(transform.position, searchRange, overlapBuffer, targetLayer, QueryTriggerInteraction.Collide);
        checkedDeathblowTargets.Clear();

        float minimumViewDot = Mathf.Cos(lockOnHalfAngle * Mathf.Deg2Rad);
        float nearestDistance = float.PositiveInfinity;
        for (int i = 0; i < hitCount; i++)
        {
            Collider candidateCollider = overlapBuffer[i];
            if (candidateCollider == null)
                continue;

            Enemy target = candidateCollider.GetComponentInParent<Enemy>();
            if (target == null || target.IsDead || target == lockedEnemy || !checkedDeathblowTargets.Add(target))
                continue;

            if (!IsOnScreen(target) || !GetDirection(target, minimumViewDot, out Vector3 direction))
                continue;

            float distance = direction.magnitude;
            if (distance >= nearestDistance)
                continue;

            if (!playerExecution.CanDeathblowPlan(target, out DeathblowPlan candidate))
                continue;

            nearestDistance = distance;
            plan = candidate;
        }

        return plan.IsValid;
    }

    /// <summary>
    /// UI에 표시할 인살 대상 반환
    /// </summary>
    public Enemy GetDeathblowTargetForUI()
    {
        if (Time.time - lastDeathblowUiCheckTime >= deathblowUiRefreshInterval)
        {
            GetDeathblowPlan(out cachedUiPlan);
            lastDeathblowUiCheckTime = Time.time;
        }
        return cachedUiPlan.IsValid ? cachedUiPlan.Target : null;
    }

    //================유틸리티=======================

    /// <summary>
    /// 카메라 연결
    /// </summary>
    private bool ConnectCamera()
    {
        if (mainCamera != null)
            return true;

        mainCamera = UnityEngine.Camera.main;
        if (mainCamera == null)
            return false;

        cameraTransform = mainCamera.transform;
        return true;
    }

    /// <summary>
    /// 화면안에 있는지
    /// </summary>
    private bool IsOnScreen(Enemy target)
    {
        Transform point = target.LockOnPoint != null ? target.LockOnPoint : target.transform;
        Vector3 viewport = mainCamera.WorldToViewportPoint(point.position);
        return viewport.z >= mainCamera.nearClipPlane && viewport.z <= mainCamera.farClipPlane
            && viewport.x >= 0f && viewport.x <= 1f && viewport.y >= 0f && viewport.y <= 1f;
    }

    /// <summary>
    /// 적 방향 반환
    /// </summary>
    private bool GetDirection(Enemy target, float minimumViewDot, out Vector3 direction)
    {
        //시야 범위 외 제외
        direction = target.transform.position - cameraTransform.position;
        if (Vector3.Dot(cameraTransform.forward, direction.normalized) < minimumViewDot)
            return false;

        //장애물 있을 시 제외
        if (IsOccluded(target))
            return false;

        direction.y = 0f;
        return true;
    }

    /// <summary>장애물이 있는지 검사</summary>
    private bool IsOccluded(Enemy target)
    {
        Transform targetPoint = target.LockOnPoint != null ? target.LockOnPoint : target.transform;
        if (Vector3.Distance(cameraTransform.position, targetPoint.position) <= 0.0001f)
            return false;

        return Physics.Linecast(cameraTransform.position, targetPoint.position, obstacleLayer, QueryTriggerInteraction.Ignore);
    }

}

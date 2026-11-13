using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.InputSystem;


[DefaultExecutionOrder(-50)]
[DisallowMultipleComponent]
[RequireComponent(typeof(CinemachineCamera))]
public class DeathblowCamera : MonoBehaviour
{
    [Header("연결")]
    [SerializeField] private CinemachineBrain cameraBrain;
    [SerializeField] private CombatCamera combatCamera;

    [Header("우선순위")]
    [SerializeField] private int activePriority = 100;
    [SerializeField] private int idlePriority = 0;

    [Header("샷 구도")]
    [Tooltip("뒤쪽으로 물러나는 거리")]
    [SerializeField, Min(0.1f)] private float cameraBackDistance = 2f;
    [Tooltip("옆으로 떨어지는 거리")]
    [SerializeField, Min(0f)] private float cameraSideDistance = 1.8f;
    [Tooltip("시선점보다 카메라를 올리는 높이")]
    [SerializeField] private float cameraHeightOffset = 0.45f;
    [Tooltip("0은 공격자, 1은 피격자를 중심으로 프레이밍")]
    [SerializeField, Range(0f, 1f)] private float enemyLookWeight = 0.8f;

    [Header("카메라 움직임")]
    [Tooltip("위치하는데 걸리는 시간")]
    [SerializeField, Min(0f)] private float positionDampTime = 0.5756463f;
    [Tooltip("회전하는데 걸리는 시간")]
    [SerializeField, Min(0f)] private float rotationDampTime = 0.3837642f;

    [Header("충돌")]
    [SerializeField] private LayerMask collisionLayers = 1;
    [SerializeField, Min(0f)] private float cameraRadius = 0.2f;
    [SerializeField, Min(0f)] private float collisionPadding = 0.1f;

    private readonly RaycastHit[] collisionHits = new RaycastHit[16];

    private CinemachineCamera cinemachineCam;
    private Player player;
    private PlayerInput playerInput;
    private PlayerExecution playerExecution;
    private BossDeathblow bossDeathblow;

    private Enemy groggyEnemy; //체간 붕괴된 적
    private Enemy target;      //준비 구도와 인살 실행 동안 촬영할 적

    private Vector3 cameraOffset;
    private float extraCameraHoldDistance;
    private bool isCameraActive;

    //=========================================== 주요 로직 ========================================

    /// <summary>인살 구도의 유지 조건을 확인하고, 이번 프레임에 카메라를 어디로 움직일지 정한다.</summary>
    private void LateUpdate()
    {
        if (!isCameraActive)
        {
            if (player != null)
                CalcDeathblowCamera(player.TargetingSystem.CurrentTarget);
            return;
        }

        if (player == null || target == null || (!playerExecution.IsExecuting && !IsValidTarget(groggyEnemy, extraCameraHoldDistance)))
        {
            StopDeathblowCamera();
            return;
        }

        bool isFinalBossExecution = bossDeathblow != null && bossDeathblow.IsActive;
        float deltaTime = !playerExecution.IsExecuting || isFinalBossExecution ? Time.unscaledDeltaTime : Time.deltaTime;

        Vector3 cameraLookPosition = GetCameraLookPosition();
        UpdateCameraPositionAndRotation(cameraLookPosition, deltaTime);
    }

    //================================== 카메라 관련 초기화 및 세팅들 =================================

    private void Awake()
    {
        cinemachineCam = GetComponent<CinemachineCamera>();
        cinemachineCam.Priority = idlePriority;
    }

    private void OnEnable()
    {
        Player.OnPlayerSpawned += BindPlayer;
        Enemy.OnDeathblowReady += CalcDeathblowCamera;
        CinemachineCore.BlendCreatedEvent.AddListener(HandleCameraBlend);
        BindPlayer(Player.Instance);
    }

    private void OnDisable()
    {
        Player.OnPlayerSpawned -= BindPlayer;
        Enemy.OnDeathblowReady -= CalcDeathblowCamera;
        CinemachineCore.BlendCreatedEvent.RemoveListener(HandleCameraBlend);
        UnsubscribeExecutionEvents();

        ResetDeathblowCamera();
        player = null;
        playerInput = null;
        playerExecution = null;
        bossDeathblow = null;
    }


    /// <summary>
    /// 인살 카메라 전환 시 블렌드 시간을 0 으로 바꿈
    /// </summary>
    private void HandleCameraBlend(CinemachineCore.BlendEventParams data)
    {
        if (ReferenceEquals(data.Origin, cameraBrain) && ReferenceEquals(data.Blend.CamB, cinemachineCam)
            && (groggyEnemy != null || bossDeathblow != null && bossDeathblow.IsActive))
            data.Blend.Duration = 0f;
    }

    /// <summary>플레이어를 연결하고 인살 시작, 종료 이벤트를 구독</summary>
    private void BindPlayer(Player spawnedPlayer)
    {
        if (spawnedPlayer == null)
            return;

        UnsubscribeExecutionEvents();

        if (player != spawnedPlayer)
            ResetDeathblowCamera();

        player = spawnedPlayer;
        playerInput = spawnedPlayer.GetComponent<PlayerInput>();

        playerExecution = spawnedPlayer.Execution;
        bossDeathblow = spawnedPlayer.GetComponent<BossDeathblow>();

        playerExecution.OnExecuteStart += HandleExecutionStarted;
        playerExecution.OnExecuteEnd += StopDeathblowCamera;
    }

    private void UnsubscribeExecutionEvents()
    {
        if (playerExecution == null)
            return;

        playerExecution.OnExecuteStart -= HandleExecutionStarted;
        playerExecution.OnExecuteEnd -= StopDeathblowCamera;
    }


    //============================== 체간 붕괴 없이 인살 시 카메라 이동 ===========================

    /// <summary>체간붕괴 없이 인살 시 카메라 이동</summary>
    private void HandleExecutionStarted(DeathblowPlan plan)
    {
        if (groggyEnemy == plan.Target)
            return;

        groggyEnemy = null;

        SetDeathblowCamera(plan.Target, plan.PlayerPose.rotation * Vector3.forward);
    }



    //================================ 체간 붕괴시 인살 구도 준비 및 종료 =====================================

    /// <summary>인살 가능한 적이 화면에 들어와 있는지 검사</summary>
    private void CalcDeathblowCamera(Enemy enemy)
    {
        if (isCameraActive || player == null || playerExecution.IsExecuting || !IsValidTarget(enemy)
            || !CinemachineCore.IsLive(combatCamera.GetComponent<CinemachineCamera>()))
            return;

        CameraState cameraState = cameraBrain.State;
        Vector3 enemyInCameraSpace = Quaternion.Inverse(cameraState.GetFinalOrientation()) * (enemy.LockOnPoint.position - cameraState.GetFinalPosition());

        //화면의 절반 높이 구해서, 적이 화면 밖에 있는지 검사
        float halfViewHeight = enemyInCameraSpace.z * Mathf.Tan(cameraState.Lens.FieldOfView * 0.5f * Mathf.Deg2Rad);
        if (enemyInCameraSpace.z <= 0f || Mathf.Abs(enemyInCameraSpace.y) > halfViewHeight || Mathf.Abs(enemyInCameraSpace.x) > halfViewHeight * cameraState.Lens.Aspect)
            return;

        Vector3 playerToEnemyDirection = enemy.transform.position - player.transform.position;
        playerToEnemyDirection.y = 0f;

        groggyEnemy = enemy;
        SetDeathblowCamera(enemy, playerToEnemyDirection.normalized);
    }

    /// <summary>적의 상태와 거리를 확인</summary>
    private bool IsValidTarget(Enemy enemy, float extraDistance = 0f)
    {
        if (enemy == null || !enemy.isActiveAndEnabled || enemy.IsDead || !enemy.IsDeathblowReady || player.Stats.IsDead
            || playerInput.currentActionMap?.name == PlayerInputHandler.UIActionMapName)
            return false;

        Enemy currentTarget = player.TargetingSystem.CurrentTarget;
        if (currentTarget != null && currentTarget != enemy)
            return false;

        //허용 거리 안인지?
        Vector3 playerToEnemy = enemy.transform.position - player.transform.position;
        playerToEnemy.y = 0f;
        float playerEnemyDistance = playerToEnemy.magnitude;
        return playerEnemyDistance > 0.01f && playerEnemyDistance <= playerExecution.MaxExecutionDistance + extraDistance;
    }

    /// <summary>현재 화면에서 출발해 촬영할 쪽과 기준 거리, 시야각을 정한다.</summary>
    private void SetDeathblowCamera(Enemy enemy, Vector3 playerToEnemyDirection)
    {
        target = enemy;
        extraCameraHoldDistance = player.Motor.Controller.radius + enemy.Motor.BodyRadius;

        // 기존 카메라에서 인계받는 과정
        if (!isCameraActive)
        {
            CameraState cameraState = cameraBrain.State;
            transform.SetPositionAndRotation(cameraState.GetFinalPosition(), cameraState.GetFinalOrientation());

            LensSettings lens = cinemachineCam.Lens;
            lens.FieldOfView = cameraState.Lens.FieldOfView;
            cinemachineCam.Lens = lens;
        }

        //카메라의 현재 위치로 방향 정하기
        Vector3 cameraLookPosition = GetCameraLookPosition();
        Vector3 cameraSideDirection = Vector3.Cross(Vector3.up, playerToEnemyDirection);
        float currentCameraSide = Vector3.Dot(transform.position - cameraLookPosition, cameraSideDirection);
        if (currentCameraSide < -0.001f)
            cameraSideDirection = -cameraSideDirection;

        //시선점에서 얼마나 떨어질지
        cameraOffset = -playerToEnemyDirection * cameraBackDistance + cameraSideDirection * cameraSideDistance + Vector3.up * cameraHeightOffset;

        //넘겨주기
        isCameraActive = true;
        cinemachineCam.Priority = activePriority;
    }


    /// <summary>현재 화면의 마지막 위치와 회전을 전투 카메라에 넘기기</summary>
    private void StopDeathblowCamera()
    {
        if (!isCameraActive)
            return;

        CameraState cameraState = cameraBrain.State;
        combatCamera.ReturnToCombatCamera(cameraState.GetFinalPosition(), cameraState.GetFinalOrientation());
        ResetDeathblowCamera();
    }

    /// <summary>
    /// 설정 정리
    /// </summary>
    private void ResetDeathblowCamera()
    {
        isCameraActive = false;
        groggyEnemy = null;
        cinemachineCam.Priority = idlePriority;
        target = null;
    }

    //================================ 시선점과 구도 계산 ========================================

    /// <summary>인살 시 카메라가 바라볼 지점 구하기</summary>
    private Vector3 GetCameraLookPosition()
    {
        return Vector3.Lerp(combatCamera.GetCameraLookPosition(), target.LockOnPoint.position, enemyLookWeight);
    }

    //================================ 카메라 적용 및 충돌 =======================================

    /// <summary>위치와 회전을 보간하고 벽 충돌을 반영</summary>
    private void UpdateCameraPositionAndRotation(Vector3 cameraLookPosition, float deltaTime)
    {
        float positionMoveRatio = Damper.Damp(1f, positionDampTime, deltaTime);
        float rotationMoveRatio = Damper.Damp(1f, rotationDampTime, deltaTime);

        // 이동 후보를 먼저 만든 뒤 벽 앞에 놓을 수 있는 위치로 보정
        Vector3 nextCameraPosition = Vector3.Lerp(transform.position, cameraLookPosition + cameraOffset, positionMoveRatio);
        transform.position = GetPositionBeforeObstacle(cameraLookPosition, nextCameraPosition);


        //이제 회전
        Vector3 lookDirection = cameraLookPosition - transform.position;
        if (lookDirection.sqrMagnitude > 0.0001f)
        {
            Quaternion targetRotation = Quaternion.LookRotation(lookDirection, Vector3.up);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation, rotationMoveRatio);
        }
    }

    /// <summary>가장 가까운 장애물 앞에 카메라를 둔다.</summary>
    private Vector3 GetPositionBeforeObstacle(Vector3 cameraLookPosition, Vector3 nextCameraPosition)
    {
        Vector3 directionToCamera = nextCameraPosition - cameraLookPosition;
        float distanceToCamera = directionToCamera.magnitude;
        if (distanceToCamera <= 0.001f)
            return nextCameraPosition;

        directionToCamera.Normalize();
        int hitCount = Physics.SphereCastNonAlloc(cameraLookPosition, cameraRadius, directionToCamera, collisionHits, distanceToCamera, collisionLayers, QueryTriggerInteraction.Ignore);

        Transform playerTransform = player.transform;
        float nearestObstacleDistance = float.PositiveInfinity;
        for (int i = 0; i < hitCount; i++)
        {
            RaycastHit hit = collisionHits[i];
            Transform hitTransform = hit.collider.transform;

            // 캐릭터와 이미 찾은 장애물보다 먼 충돌은 제외
            if (hitTransform.IsChildOf(playerTransform) || hitTransform.IsChildOf(target.transform)
                || hit.distance >= nearestObstacleDistance)
                continue;

            nearestObstacleDistance = hit.distance;
            float cameraStopDistance = Mathf.Max(0.1f, nearestObstacleDistance - collisionPadding);
            nextCameraPosition = cameraLookPosition + directionToCamera * cameraStopDistance;
        }

        return nextCameraPosition;
    }

}

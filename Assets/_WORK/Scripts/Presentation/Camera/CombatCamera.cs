using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>

/// </summary>
[DefaultExecutionOrder(-100)]
[DisallowMultipleComponent]
[RequireComponent(typeof(CinemachineCamera))]
[RequireComponent(typeof(CinemachineOrbitalFollow))]
[RequireComponent(typeof(CinemachineRotationComposer))]
[RequireComponent(typeof(CinemachineInputAxisController))]
public class CombatCamera : MonoBehaviour
{
    [Header("FreeCam & LockOn 공통 구도")]
    [Tooltip("플레이어 루트에서 위로 올린 고정 LookAt 높이")]
    [SerializeField, Min(0f)] private float cameraLookHeight = 1.3f;

    [Header("LockOn 구도")]
    [Tooltip("락온 중 LookAt을 적 쪽으로 옮기는 비율")]
    [SerializeField, Range(0f, 1f)] private float lockTargetFramingWeight = 0.15f;

    [Header("LockOn 수평 궤도")]
    [Tooltip("적의 반대편으로 공전하는 최대 각속도")]
    [SerializeField, Min(0f)] private float maxYawSpeed = 240f;

    [Header("LockOn 공통 반응")]
    [Tooltip("속도 제한이 없을 때 남은 각도가 처음의 1%로 줄어드는 시간(초)입니다.")]
    [SerializeField, Min(0f)] private float orbitDampTime = 0.576f;

    [Header("LockOn 수직 구도")]
    [Tooltip("화면에서 적 락온점이 플레이어 시선점보다 위에 놓일 목표 각도")]
    [SerializeField, Range(0f, 30f)] private float targetVerticalAngleGap = 12f;
    [SerializeField, Range(0f, 90f)] private float maxLockOnPitchAngle = 30f;
    [Tooltip("Sphere 위를 오르내리는 최대 각속도")]
    [SerializeField, Min(0f)] private float maxPitchSpeed = 90f;

    private CinemachineCamera cinemachineCam;
    private CinemachineOrbitalFollow orbitalFollow;
    private CinemachineInputAxisController inputController;
    private CinemachineImpulseListener impulseListener;

    private Player player;
    private Transform cameraLookPoint;

    //=========================================== 주요 로직 ========================================

    /// <summary>
    /// 프레임 갱신
    /// 락온 상태에 맞춰 궤도 제어권을 전환하고 시선을 갱신
    /// </summary>
    private void LateUpdate()
    {
        if (player == null || cinemachineCam.Follow == null)
            return;

        Enemy currentTarget = player.TargetingSystem.CurrentTarget;
        SetCameraInputEnabled(!player.IsLockOn);

        Vector3 playerAimPosition = GetCameraLookPosition();
        if (currentTarget != null)
        {
            Vector3 lockOnPosition = GetLockOnPosition(currentTarget);
            cameraLookPoint.position = Vector3.Lerp(playerAimPosition, lockOnPosition, lockTargetFramingWeight);
            UpdateYaw(lockOnPosition);
            UpdatePitch(lockOnPosition, playerAimPosition);
        }
        else
        {
            cameraLookPoint.position = playerAimPosition;
        }
    }

    //================================== 카메라 관련 초기화 및 세팅들 =================================

    private void Awake()
    {
        cinemachineCam = GetComponent<CinemachineCamera>();
        orbitalFollow = GetComponent<CinemachineOrbitalFollow>();
        inputController = GetComponent<CinemachineInputAxisController>();
        impulseListener = GetComponent<CinemachineImpulseListener>();


        inputController.ReadControlValueOverride = ReadCameraInput;

        cinemachineCam.StandbyUpdate = CinemachineVirtualCameraBase.StandbyUpdateMode.Always;

        GameObject lookPointObject = new("CombatCamera_LookPoint")
        {
            hideFlags = HideFlags.DontSave
        };
        cameraLookPoint = lookPointObject.transform;
        cinemachineCam.LookAt = cameraLookPoint;
    }

    /// <summary>마우스 입력에 설정창의 감도를 적용</summary>
    private float ReadCameraInput(InputAction action, IInputAxisOwner.AxisDescriptor.Hints hint, Object context, CinemachineInputAxisController.Reader.ControlValueReader readValue)
    {
        float value = readValue(action, hint, context, null);
        if (action.activeControl?.device is Mouse && SettingManager.Instance != null)
            value *= SettingManager.Instance.MouseSensitivity / SettingManager.DefaultMouseSensitivity;
        return value;
    }

    /// <summary>플레이어 바인딩</summary>
    private void OnEnable()
    {
        Player.OnPlayerSpawned += BindPlayer;

        if (Application.isPlaying)
            BindPlayer(Player.Instance);
    }

    private void OnDisable()
    {
        Player.OnPlayerSpawned -= BindPlayer;
        if (player != null)
            player.InputHandler.OnCursorStateChanged -= HandleCursorState;

        SetCameraInputEnabled(allowOrbitInput: false, forceResetInput: true);
    }

    private void OnDestroy()
    {
        if (cameraLookPoint != null)
            Destroy(cameraLookPoint.gameObject);
    }

    /// <summary>플레이어를 연결, 추적 기준점, 초기 시선, 입력 상태를 맞추기</summary>
    private void BindPlayer(Player spawnedPlayer)
    {
        if (spawnedPlayer == null || !spawnedPlayer.IsInitialized)
            return;

        if (player != null)
            player.InputHandler.OnCursorStateChanged -= HandleCursorState;

        player = spawnedPlayer;
        player.InputHandler.OnCursorStateChanged += HandleCursorState;


        cinemachineCam.Follow = player.cameraRoot;
        cameraLookPoint.position = GetCameraLookPosition();

        HandleCursorState(player.GetComponent<PlayerInput>().currentActionMap?.name == PlayerInputHandler.UIActionMapName);
    }



    //================================ 사용자 카메라 조작 입력 여부 ====================================

    /// <summary>UI 입력 차단도 카메라의 입력 제어와 같은 곳에서 처리합니다.</summary>
    private void HandleCursorState(bool isUIOpen)
    {
        inputController.enabled = !isUIOpen;
        SetCameraInputEnabled(!player.IsLockOn, forceResetInput: true);
    }

    /// <summary>플레이어의 카메라 조작을 켜거나 끄고 forceResetInput으로 이전 입력을 지우기도 함.</summary>
    private void SetCameraInputEnabled(bool allowOrbitInput, bool forceResetInput = false)
    {
        bool canUseOrbitInput = allowOrbitInput
            && inputController.enabled
            && CinemachineCore.IsLive(cinemachineCam)
            && (player == null || !player.Execution.IsExecuting);

        foreach (var controller in inputController.Controllers)
        {
            //controller는 축 하나를 맡는 항목(ex : X축)
            if (controller == null || controller.Owner != orbitalFollow)
                continue;

            if (controller.Enabled != canUseOrbitInput)
            {
                controller.Enabled = canUseOrbitInput;
            }
            else if (!forceResetInput)
            {
                continue;
            }

            //속도가 0 인 Driver로 교체해서 이전 속도가 남지 않게 하기.
            var oldDriver = controller.Driver;
            controller.Driver = new DefaultInputAxisDriver
            {
                AccelTime = oldDriver.AccelTime,
                DecelTime = oldDriver.DecelTime
            };
            controller.InputValue = 0f;
        }
    }


    //============================ 기준점 반환 함수 ==============================

    /// <summary>락온 지점의 위치를 구하기</summary>
    private Vector3 GetLockOnPosition(Enemy enemy)
    {
        Vector3 lockOnPosition = enemy.LockOnPoint.position;

        EnemyAttackData attack = enemy.Combat.CurrentAttack;
        if (attack == null || !attack.TrackAnimatedBody)
            return lockOnPosition;

        Animator animator = enemy.AnimationController.Animator;
        if (animator == null || !animator.isHuman)
            return lockOnPosition;

        //점프 공격처럼 콜라이더와 애니메이터가 분리되는 경우 쫓기 위함.
        Transform bodyBone = animator.GetBoneTransform(HumanBodyBones.Chest);
        if (bodyBone != null)
            lockOnPosition.y = Mathf.Max(lockOnPosition.y, bodyBone.position.y);
        return lockOnPosition;
    }

    /// <summary>플레이어 기준 시선점 반환</summary>
    public Vector3 GetCameraLookPosition()
    {
        return player.transform.position + Vector3.up * cameraLookHeight;
    }

    //================================ 카메라 궤도 계산 주요 로직들 ==========================

    /// <summary>수평궤도 조절</summary>
    private void UpdateYaw(Vector3 enemyLockPosition)
    {
        Vector3 dir = enemyLockPosition - player.transform.position;
        dir.y = 0;
        if (dir.sqrMagnitude <= 0.001f * 0.001f)
            return;

        float targetYaw = Vector3.SignedAngle(Vector3.forward, dir, Vector3.up);
        float currentYaw = orbitalFollow.HorizontalAxis.Value;
        float remainingYaw = Mathf.DeltaAngle(currentYaw, targetYaw);
        float yawChangeThisFrame = CalculateOrbitAngleChange(remainingYaw, maxYawSpeed, Time.deltaTime);

        //반영
        orbitalFollow.HorizontalAxis.Value = orbitalFollow.HorizontalAxis.ClampValue(currentYaw + yawChangeThisFrame);
    }

    /// <summary>플레이어 시선점과 락온점의 수직 각도 차이로 궤도 높이를 조절</summary>
    private void UpdatePitch(Vector3 enemyLockPosition, Vector3 playerLookPosition)
    {
        if (!cinemachineCam.PreviousStateIsValid)
            return;

        CameraState cameraState = cinemachineCam.State;
        Vector3 cameraPosition = cameraState.GetFinalPosition();

        bool hasActiveImpulse = impulseListener != null
            && CinemachineImpulseManager.Instance.GetImpulseAt(
                cameraPosition,
                impulseListener.Use2DDistance,
                impulseListener.ChannelMask, out _, out _);
        if (hasActiveImpulse)
            return;

        //카메라 좌표계로 변환
        Quaternion inverseCameraRotation = Quaternion.Inverse(cameraState.GetFinalOrientation());
        Vector3 playerView = inverseCameraRotation * (playerLookPosition - cameraPosition);
        Vector3 enemyView = inverseCameraRotation * (enemyLockPosition - cameraPosition);

        if (playerView.z <= 0.001f || enemyView.z <= 0.001f)
            return;
        
        //카메라 기준 각도
        float playerAngle = Mathf.Atan2(playerView.y, playerView.z) * Mathf.Rad2Deg;
        float enemyAngle = Mathf.Atan2(enemyView.y, enemyView.z) * Mathf.Rad2Deg;
        float currentVerticalAngleGap = enemyAngle - playerAngle;
        float currentPitch = orbitalFollow.VerticalAxis.Value;

        //플레이어 기준 각도
        Vector3 distance = enemyLockPosition - playerLookPosition;
        float heightDifference = distance.y;
        distance.y = 0f;
        float horizontalDistance = distance.magnitude;
        float enemyVerticalAngle = Mathf.Atan2(heightDifference, horizontalDistance) * Mathf.Rad2Deg;
        float maximumPitch = Mathf.Clamp(maxLockOnPitchAngle - enemyVerticalAngle, orbitalFollow.VerticalAxis.Range.x, orbitalFollow.VerticalAxis.Range.y);


        //최종 계산
        float remainingPitch = Mathf.Min(targetVerticalAngleGap - currentVerticalAngleGap, maximumPitch - currentPitch);
        float pitchChangeThisFrame = CalculateOrbitAngleChange(remainingPitch, maxPitchSpeed, Time.deltaTime);

        //반영
        orbitalFollow.VerticalAxis.Value = orbitalFollow.VerticalAxis.ClampValue(currentPitch + pitchChangeThisFrame);
    }

    /// <summary>
    /// 락온 시 이번 프레임에 적용할 축의 각도 변화량을 계산후 반환
    /// </summary>
    private float CalculateOrbitAngleChange(float remainingAngle, float maxSpeed, float deltaTime)
    {
        if (remainingAngle == 0f || deltaTime <= 0f)
            return 0f;

        float requestedStep = Damper.Damp(remainingAngle, orbitDampTime, deltaTime);
        float maximumStep = Mathf.Max(0f, maxSpeed) * deltaTime;

        return Mathf.Clamp(requestedStep, -maximumStep, maximumStep);
    }

    //============================= 인살 카메라 복귀 ========================================

    /// <summary>
    /// 연출 카메라의 마지막 출력 방향을 FreeCam 궤도에 인계
    /// </summary>
    public void ReturnToCombatCamera(Vector3 outputPosition, Quaternion outputRotation)
    {
        if (cinemachineCam == null || cinemachineCam.Follow == null)
            return;

        cinemachineCam.ForceCameraPosition(outputPosition, outputRotation);
        orbitalFollow.HorizontalAxis.CancelRecentering();
        orbitalFollow.VerticalAxis.CancelRecentering();
        SetCameraInputEnabled(player == null || !player.IsLockOn, forceResetInput: true);
    }
}

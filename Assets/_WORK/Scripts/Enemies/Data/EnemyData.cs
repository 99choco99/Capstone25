using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(fileName = "EnemyData", menuName = "Scriptable Objects/EnemyData")]
public class EnemyData : ScriptableObject
{
    public int id;

    [Header("생존 수치")]
    public float hp;
    public float posture;
    [Tooltip("목숨이 하나인 적이 HP 0에서 인살을 기다리는 시간(초). 0이면 인살 없이는 죽지 않습니다."), Min(0f)]
    public float deathblowGraceTime = 2f;

    public int exp;

    [Header("보스 마지막 인살")]
    [Tooltip("마무리 베기 전에 공격 입력을 한 번 더 기다립니다.")]
    public bool waitForFinalCutInput;

    [Header("거리 판단")]
    [Tooltip("교전 거리")]
    [Min(0.1f)] public float combatRange = 3f;
    [Tooltip("교전 종료 거리 = 교전 거리 × 이 배율.")]
    [Min(1f)] public float combatExitRangeMultiplier = 1.2f;
    [Tooltip("공격 준비 시 접근할 거리의 기준. 타격 범위는 바꾸지 않습니다.")]
    [InspectorName("최소 접근 거리"), Min(0f)] public float minimumApproachDistance = 1.35f;
    [InspectorName("거리 조정 정체 제한 시간"), Min(0f)] public float approachRetryDelay = 1.2f;
    [Tooltip("공격을 고른 뒤 시작하기까지의 제한 시간. 접근 중에도 유지됩니다.")]
    [InspectorName("공격 준비 전체 제한 시간"), Min(0.1f)] public float Timeout = 2.5f;
    [InspectorName("추격 재시도 대기"), Min(0.1f)] public float chaseRetryDelay = 2f;

    [Tooltip("공격 대기 중 옆걸음 대신 추격을 선택하는 거리입니다.")]
    [InspectorName("원거리 진입 거리"), Min(0.5f)] public float rangedAttackDistance = 3.6f;

    /// <summary>5m를 기준으로 공방 판단에 쓰는 거리 배율을 계산</summary>
    public float DistanceScale => Mathf.Max(0.1f, rangedAttackDistance / 5f);

    /// <summary>제자리 근접 공격과 후퇴 중단에 쓰는 거리. 원거리 진입 거리의 60%</summary>
    public float ClosePressureDistance => DistanceScale * 3f;

    [Header("공격 패턴")]
    public List<EnemyAttackData> pattern = new();
    [InspectorName("후퇴 동작")] public EnemyAttackData retreat;
    [Tooltip("확보할 수 있는 후퇴 거리가 이 값 이상이면 뒷점프할 수 있습니다.")]
    [InspectorName("최소 후퇴 도약 거리"), Min(0.1f)] public float minimumRetreatJumpDistance = 1.25f;

    [Header("방어")]
    [Tooltip("첫 패링 확률")]
    [Range(0f, 1f)] public float parryChance;
    [Tooltip("일반 가드 확률")]
    [Range(0f, 1f)] public float normalGuardChance = 1f;
    [Tooltip("공격 확정 감지 후 첫 방어까지의 시간. 가드 중에는 적용하지 않습니다.")]
    [InspectorName("첫 방어 반응 시간"), Min(0f)] public float defenseReactionTime = 0.14f;
    [InspectorName("가드 시작 모션의 방어 가능 프레임"), Min(0)] public int guardFrame = 4;
    [Tooltip("일반 가드를 연속으로 성공할 때마다 패링 확률에 더하는 값.")]
    [InspectorName("연속 가드당 패링 확률 추가"), Range(0f, 1f)] public float ParryIncrement = 0.5f;
    [Tooltip("예상 타격보다 가드를 먼저 올리는 시간.")]
    [Min(0f)] public float guardLeadTime = 0.11f;
    [Tooltip("공격을 막을 수 있는 전체 각도")]
    [Range(0f, 180f)] public float guardAngle = 90f;

    [Header("피격 복귀")]
    [Tooltip("피격 복귀 중 체간 회복과 가드 상태 이탈을 보류하는 시간. 방어 판정은 가드 모션을 따릅니다.")]
    [InspectorName("피격 후 복귀 유지 (초)"), Min(0f)] public float hitGuardRecoveryDuration = 0.12f;

    [Header("위협 판정")]
    [Min(0.1f)] public float reactionRange = 2.5f;
    [Range(0f, 180f)] public float threatAngle = 180f;

    [Header("회전")]
    [Min(0f)] public float combatRotationSpeed = 15f;
    [Min(0f)] public float chaseAngularSpeed = 400f;

    [Header("이동 속도")]
    [Min(0f)] public float chaseSpeed = 3f;
    [Min(0f)] public float strafeSpeed = 0.5f;
    [Tooltip("상대를 보며 물러나는 속도.")]
    [InspectorName("간격 확보 속도"), Min(0f)] public float spacingSpeed = 2.5f;
    [Tooltip("돌진·접근 패턴을 예약하고 사거리를 좁힐 때 씁니다. 0이면 일반 추격 속도를 사용합니다.")]
    [InspectorName("돌진·접근 패턴 추격 속도"), Min(0f)] public float burstApproachSpeed;
    [InspectorName("돌진·접근 패턴 추격 가속도"), Min(0f)] public float burstApproachAcceleration = 24f;

    [Header("이동 애니메이션 기준 속도")]
    [Tooltip("걷기 모션의 기준 속도. 실제 이동 속도로 걷기와 달리기를 섞습니다.")]
    [Min(0.01f)] public float locomotionWalkSpeed = 2.54f;
    [Min(0.02f)] public float locomotionRunSpeed = 3.75f;


    [Header("교전 위치 보정")]
    [Tooltip("상대와 대치할 때 유지하려는 거리.")]
    [InspectorName("관찰 거리"), Min(0.1f)] public float observationDistance = 4.4f;
    [Tooltip("옆걸음 한 번의 목표 거리. 몸통 폭과 이동 공간에 따라 달라집니다.")]
    [InspectorName("횡이동 한 번 거리"), Min(0.1f)] public float strafeStepDistance = 1.2f;
    [Tooltip("한 번의 짧은 옆걸음에서 허용할 최대 각도")]
    [Range(5f, 60f)] public float strafeArcAngle = 24f;
    [Tooltip("간격 조절의 기본 제한 시간. 이동 거리에 따라 늘어날 수 있습니다.")]
    [Range(0f, 10f)] public float maxStrafeTime = 3.5f;
    [Tooltip("옆걸음 사이에 쉬는 시간.")]
    [InspectorName("횡이동 사이 정지 시간"), Min(0f)] public float strafePauseTime = 0.25f;
    [Tooltip("옆걸음 목적지를 다시 잡기까지의 최소 시간.")]
    [Min(0.05f)] public float strafeRefreshTime = 0.25f;
    [Min(0f)] public float strafeSampleDistance = 1.5f;
    [Min(0f)] public float strafeRetryTime = 0.5f;

    private void OnValidate()
    {
        if (parryChance + normalGuardChance >= 1f)
        {
            normalGuardChance = 1f - parryChance;
        }
    }
}

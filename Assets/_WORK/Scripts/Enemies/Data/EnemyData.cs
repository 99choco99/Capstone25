using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(fileName = "EnemyData", menuName = "Scriptable Objects/EnemyData")]
public class EnemyData : ScriptableObject
{
    [Header("적 식별과 처치 보상")]
    public int id;
    [InspectorName("처치 경험치")]
    public int exp;

    [Header("체력과 체간")]
    public float hp;
    public float posture;

    [Header("인살 대기와 보스 마무리")]
    [Tooltip("목숨이 하나인 적이 HP 0에서 인살을 기다리는 시간(초). 0이면 인살 없이는 죽지 않습니다."), Min(0f)]
    public float deathblowGraceTime = 2f;
    [Tooltip("마무리 베기 전에 공격 입력을 한 번 더 기다립니다.")]
    public bool waitForFinalCutInput;

    [Header("공격 패턴과 반격 예약")]
    public List<EnemyAttackData> pattern = new();
    [Tooltip("예약한 반격을 실행할 수 있는 시간(초)")]
    [InspectorName("반격 예약 유효 시간"), Min(0.1f)] public float Timeout = 2.5f;

    [Header("플레이어 공격 감지와 방어 타이밍")]
    [InspectorName("플레이어의 공격 위협 각도"), Range(0f, 180f)] public float threatAngle = 180f;
    [Tooltip("공격 확정 감지 후 첫 방어까지의 시간. 가드 중에는 적용하지 않습니다.")]
    [InspectorName("첫 방어 반응 시간"), Min(0f)] public float defenseReactionTime = 0.14f;
    [Tooltip("예상 타격보다 가드를 먼저 올리는 시간.")]
    [Min(0f)] public float guardLeadTime = 0.11f;
    [InspectorName("가드 시작 모션의 방어 가능 프레임"), Min(0)] public int guardFrame = 4;
    [Tooltip("공격을 막을 수 있는 전체 각도")]
    [Range(0f, 180f)] public float guardAngle = 90f;

    [Header("가드·패링 선택 확률")]
    [Tooltip("첫 패링 확률")]
    [Range(0f, 1f)] public float parryChance;
    [Tooltip("일반 가드 확률")]
    [Range(0f, 1f)] public float guardChance = 1f;
    [Tooltip("일반 가드를 연속으로 성공할 때마다 패링 확률에 더하는 값.")]
    [InspectorName("연속 가드당 패링 확률 추가"), Range(0f, 1f)] public float ParryIncrement = 0.5f;

    [Header("피격 후 가드 유지")]
    [Tooltip("피격 복귀 중 체간 회복과 가드 상태 이탈을 보류하는 시간. 방어 판정은 가드 모션을 따릅니다.")]
    [InspectorName("가드 상태 유지 시간 (초)"), Min(0f)] public float guardHoldDuration = 0.12f;

    [Header("추격")]
    [Tooltip("시야에서 놓친 플레이어의 마지막 위치와 유지할 거리 (m)")]
    [Min(0.1f)] public float combatRange = 3f;
    [Tooltip("추격 실패 후 다시 시도하기까지 기다리는 시간 (초)")]
    [InspectorName("추격 재시도 대기"), Min(0.1f)] public float chaseRetryDelay = 2f;
    [Tooltip("추격할 때의 이동 속도 (m/s)")]
    [Min(0f)] public float chaseSpeed = 3f;
    [Tooltip("추격 중 NavMeshAgent가 경로를 따라 도는 최대 속도 (도/초)")]
    [Min(0f)] public float chaseAngularSpeed = 400f;

    [Header("대치 거리와 옆걸음")]
    [Tooltip("옆걸음을 멈추는 거리 (m). 플레이어 첫 평타와 적 단타 중 더 긴 사거리가 기준입니다.")]
    [InspectorName("근접 압박 거리 (m)"), Min(0.3f)] public float CloseCombatDistance = 2.525f;
    [Tooltip("관찰 거리 밖에서도 옆걸음을 유지하는 추가 거리 (m)")]
    [InspectorName("옆걸음 중 추격 전환 여유 (m)"), Min(0.1f)] public float strafeChaseMargin = 1.2f;
    [Tooltip("옆걸음 목적지 주변에서 NavMesh를 찾는 반경 (m)")]
    [Min(0f)] public float strafeSampleDistance = 1.5f;
    [Tooltip("플레이어를 바라보며 옆으로 걷는 속도 (m/s)")]
    [Min(0f)] public float strafeSpeed = 0.5f;

    [Header("전투 회전과 이동 애니메이션")]
    [Tooltip("값이 클수록 전투 중 플레이어 쪽으로 빠르게 돌아섭니다.")]
    [Min(0f)] public float combatRotationSpeed = 15f;
    [Tooltip("걷기 모션만 재생하는 기준 속도 (m/s)")]
    [Min(0.01f)] public float locomotionWalkSpeed = 2.54f;
    [Tooltip("달리기 모션만 재생하는 기준 속도 (m/s)")]
    [Min(0.02f)] public float locomotionRunSpeed = 3.75f;

    /// <summary>일반 교전의 첫 공격 중 가장 긴 시작 거리를 1m 단위로 올립니다. 대치는 근접 압박 범위 밖에서 시작합니다.</summary>
    public float GetObservationGap()
    {
        float longestStartDistance = 0f;
        foreach (EnemyAttackData attack in pattern)
        {
            if (attack == null || !attack.CanStartPattern(EnemyAttackSituation.Normal)
                || !attack.HasHitWindow || attack.IsRetreat)
                continue;

            longestStartDistance = Mathf.Max(longestStartDistance, attack.StartMaxDistance);
        }

        return Mathf.Max(Mathf.Ceil(longestStartDistance), Mathf.Floor(CloseCombatDistance) + 1f);
    }

    private void OnValidate()
    {
        if (parryChance + guardChance >= 1f)
        {
            guardChance = 1f - parryChance;
        }
    }
}

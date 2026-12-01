using System;
using UnityEngine;

[Flags]
public enum EnemyAttackSituation
{
    Neutral = 1,
    AfterBlock = 2,
    AfterParry = 4,
    Counter = 8 // 적이 패링에 성공한 뒤 고를 수 있는 반격 후보
}

public enum EnemyAttackPatternType
{
    [InspectorName("연계 동작 / 미지정")] None,
    [InspectorName("단일 공격")] Single,
    [InspectorName("연속 공격")] Combo,
    [InspectorName("돌진 공격")] Rush,
    [InspectorName("위협 공격")] Perilous,
    [InspectorName("엇박자 공격")] Delayed,
    [InspectorName("후퇴 후 재진입")] Retreat,
    [InspectorName("빠른 반격")] Counter,
    [InspectorName("접근 동작")] Approach
}

[CreateAssetMenu(fileName = "EnemyAttackData", menuName = "Scriptable Objects/EnemyAttackData")]
public class EnemyAttackData : AttackData
{
    [Header("다음 공격 데이터")]
    public EnemyAttackData NextComboAttack;
    public EnemyAttackData NextAttackIfBlocked;
    public EnemyAttackData NextAttackIfParried;
    [InspectorName("다음 공격 연결 프레임 (0 = 회수 시작)"), Min(0f)]
    public float NextComboStartFrame;
    [InspectorName("빗나가면 연격 종료")] public bool RequireContactForCombo;

    [Tooltip("이 공격이 패링당해 반동이 생기면, 공통 반동 시간과 이 값 중 긴 쪽을 사용합니다.")]
    [InspectorName("이 기술의 회수 기회 (초)"), Min(0f)] public float ResponseOpportunityDuration = 0.7f;

    [SerializeField, Min(0)] private int weaponGroup;

    [Tooltip("-1은 저항 없음, 0은 준비 동작 시작부터, 양수는 지정한 프레임부터 피격 경직에 저항합니다. 피해와 체간 피해, 패링 반동, 마지막 회수의 빈틈은 유지합니다.")]
    [InspectorName("준비 경직 저항 시작 프레임"), Min(-1f)] public float WindUpResistanceStartFrame = -1f;

    [Header("재생 속도 곡선")]
    [Tooltip("X: 공격 진행도 0~1, Y: 기본 재생 속도에 곱할 값. 판정도 같은 속도로 진행합니다.")]
    public AnimationCurve playSpeed = AnimationCurve.Linear(0f, 1f, 1f, 1f);

    [Header("AI 선택 조건")]
    [Tooltip("패턴 진입에 지정하는 특징. 연계의 두 번째 이후 동작은 미지정으로 두어 한 패턴을 중복 집계하지 않습니다.")]
    [InspectorName("패턴 특징"), SerializeField] private EnemyAttackPatternType patternType;
    [InspectorName("공격 시작 최소 거리"), SerializeField, Min(0f)] private float minStartDistance;
    [Tooltip("새 패턴을 시작할 최대 거리입니다. 0이면 기존 최대 사거리를 사용하며, 이미 시작한 연속공격의 연결 거리는 바꾸지 않습니다.")]
    [InspectorName("패턴 시작 최대 거리 (0 = 최대 사거리)"), SerializeField, Min(0f)] private float maxStartDistance;
    [InspectorName("거리 조정 목표 (0 = 범위 중앙)"), SerializeField, Min(0f)] private float preferredStartDistance;
    [Tooltip("최소/최대 시작 거리의 경계 여유. 목표 거리의 한 점에 도착하지 않아도 이 범위 안에서 공격합니다.")]
    [InspectorName("공격 시작 거리 여유"), SerializeField, Min(0f)] private float startRangeMargin;
    [Tooltip("선택 가중치")]
    [SerializeField, Range(0f, 100f)] private float attackWeight = 50f;

    [Tooltip("이 공격을 선택할 수 있는 상황")]
    [SerializeField] private EnemyAttackSituation allowedSituations = EnemyAttackSituation.Neutral | EnemyAttackSituation.AfterBlock | EnemyAttackSituation.AfterParry;

    [Header("후퇴 루트모션")]
    [Tooltip("후퇴 동작의 수평 이동량. 0이면 원본 이동을 사용합니다.")]
    [InspectorName("후퇴 이동량"), SerializeField, Min(0f)] private float retreatDistance;
    [Tooltip("현재 Override 모션의 연결 프레임까지 측정한 수평 후퇴량. 후퇴 이동량을 바꿔도 높이와 회전은 원본을 사용합니다.")]
    [InspectorName("후퇴 모션 기준 이동량"), SerializeField, Min(0f)] private float retreatClipDistance;

    [Header("타격 구간")]
    [Tooltip("단타는 구간 하나, 후퇴처럼 타격 없는 동작은 빈 목록을 사용합니다. 각 구간은 대상당 한 번만 타격하며, 다른 구간은 독립적으로 가드·패링할 수 있습니다.")]
    public AttackHitWindow[] hitWindows = Array.Empty<AttackHitWindow>();
    internal int HitWindowCount => hitWindows?.Length ?? 0;
    public override bool HasHitWindow => HitWindowCount > 0;

    public override float ActiveStartFrame => TryGetHitWindowRange(out float start, out _) ? start : base.ActiveStartFrame;
    public override float RecoveryStartFrame => TryGetHitWindowRange(out _, out float end) ? end : base.RecoveryStartFrame;

    private bool TryGetHitWindowRange(out float start, out float end)
    {
        start = float.PositiveInfinity;
        end = float.NegativeInfinity;
        if (!HasHitWindow)
            return false;

        foreach (AttackHitWindow window in hitWindows)
        {
            if (window == null || !window.IsValid)
                continue;
            start = Mathf.Min(start, window.startFrame);
            end = Mathf.Max(end, window.endFrame);
        }

        return start < end;
    }

    [Header("점프 공격 카메라")]
    [Tooltip("락온 중 실제 몸의 상승 높이를 따라갑니다. 카메라 반경·수평 축·FOV는 바꾸지 않습니다.")]
    public bool TrackAnimatedBody;


    /// <summary>
    /// 판정구간 가져오기
    /// </summary>
    internal AttackHitWindow GetHitWindow(float frame, WeaponSlot slot)
    {
        if (!HasHitWindow)
            return null;
        foreach (AttackHitWindow window in hitWindows)
            if (window != null && window.Includes(frame, slot))
                return window;
        return null;
    }

    public float SelectionWeight => attackWeight;
    public EnemyAttackPatternType PatternType => patternType;
    public float StartMinDistance => Mathf.Max(0f, minStartDistance - startRangeMargin);
    private float BaseMaxStartDistance => maxStartDistance > 0f ? Mathf.Clamp(maxStartDistance, minStartDistance, MaxDistance) : MaxDistance;
    public float StartMaxDistance => BaseMaxStartDistance + startRangeMargin;
    public float PreferredStartDistance => Mathf.Clamp(preferredStartDistance > 0f ? preferredStartDistance : (minStartDistance + BaseMaxStartDistance) * 0.5f, minStartDistance, BaseMaxStartDistance);
    public int WeaponGroup => weaponGroup;
    public float RetreatDistance => retreatDistance;
    public float RetreatClipDistance => retreatClipDistance;

    public bool CanUseInSituation(EnemyAttackSituation situation) => (allowedSituations & situation) != 0;

    public float GetPlaySpeed(float normalizedTime) => Mathf.Max(0.05f, playSpeed.Evaluate(Mathf.Clamp01(normalizedTime)));

    public float GetStartupTime()
    {
        float firstHitFrame = ActiveStartFrame;
        float slowestSpeed = float.PositiveInfinity;
        for (int i = 0; i <= 8; i++)
        {
            float normalizedTime = firstHitFrame * i / (8f * Mathf.Max(1f, totalFrames));
            slowestSpeed = Mathf.Min(slowestSpeed, GetPlaySpeed(normalizedTime));
        }
        return firstHitFrame / (FramesPerSecond * slowestSpeed);
    }

    public bool IsInStartRange(float distance) => distance >= StartMinDistance && distance <= StartMaxDistance;
}

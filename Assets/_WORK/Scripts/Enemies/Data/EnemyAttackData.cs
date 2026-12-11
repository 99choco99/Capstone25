using System;
using UnityEngine;

[Flags]
public enum EnemyAttackSituation
{
    Normal = 1,
    AfterGuard = 2,
    Counter = 4 // 적이 패링에 성공한 뒤 고를 수 있는 반격 후보
}

public enum EnemyAttackPatternType
{
    [InspectorName("연계 동작 / 미지정")] None,
    [InspectorName("단일 공격")] Single,
    [InspectorName("연속 공격")] Combo,
    [InspectorName("돌진 공격")] Rush,
    [InspectorName("위협 공격")] Special,
    [InspectorName("엇박자 공격")] Delayed,
    [InspectorName("후퇴 후 재진입")] Retreat,
    [InspectorName("빠른 반격")] Counter,
    [InspectorName("접근 동작")] Approach
}

[CreateAssetMenu(fileName = "EnemyAttackData", menuName = "Scriptable Objects/EnemyAttackData")]
public class EnemyAttackData : AttackData
{
    [Header("AI 패턴 선택")]
    [InspectorName("패턴 타입"), SerializeField] private EnemyAttackPatternType patternType;
    [Tooltip("이 공격을 선택할 수 있는 상황")]
    [SerializeField] private EnemyAttackSituation allowedSituations = EnemyAttackSituation.Normal | EnemyAttackSituation.AfterGuard | EnemyAttackSituation.Counter;
    [Tooltip("선택 가중치")]
    [SerializeField, Range(0f, 100f)] private float attackWeight = 50f;

    [Header("AI 공격 시작 거리 (m)")]
    [InspectorName("공격 시작 최소 거리"), SerializeField, Min(0f)] private float minStartDistance;
    private float preferredStartDistance;
    [InspectorName("공격 시작 거리 여유"), SerializeField, Min(0f)] private float startRangeMargin;

    [Header("공격 준비 중 경직 저항")]
    public bool ResistWindUpHit;

    [Header("재생 속도 곡선")]
    public AnimationCurve playSpeed = AnimationCurve.Linear(0f, 1f, 1f, 1f);

    [Header("무기 선택과 타격 구간")]
    [InspectorName("사용할 무기 그룹"), SerializeField, Min(0)] private int weaponGroup;
    public AttackHitWindow[] hitWindows = Array.Empty<AttackHitWindow>();

    [Header("콤보 연결")]
    public EnemyAttackData NextComboAttack;
    [InspectorName("다음 공격 연결 프레임 (0 = 회수 시작)"), Min(0f)]
    public float NextComboStartFrame;
    public float ComboLinkFrame => Mathf.Max(RecoveryStartFrame, NextComboStartFrame);
    [InspectorName("빗나가면 연격 종료")] public bool RequireContactForCombo;

    [Header("후퇴 루트모션")]
    [InspectorName("후퇴 모션 기준 이동량"), SerializeField, Min(0f)] private float retreatMotionDistance;

    [Header("점프 공격 카메라")]
    public bool TrackAnimatedBody;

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

    /// <summary>판정구간 가져오기</summary>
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
    public float MinDistance => HasHitWindow ? minStartDistance : Mathf.Max(0f, minStartDistance - startRangeMargin);
    public float StartMaxDistance => HasHitWindow ? defaultStartDistance : MaxDistance + startRangeMargin;
    public float defaultStartDistance => !HasHitWindow && preferredStartDistance > 0f
        ? Mathf.Clamp(preferredStartDistance, minStartDistance, MaxDistance)
        : (float)Math.Round((minStartDistance + MaxDistance) * 0.5f, 4);
    public int WeaponGroup => weaponGroup;
    public float RetreatMotionDistance => retreatMotionDistance;
    public bool IsRetreat => patternType == EnemyAttackPatternType.Retreat;

    /// <summary>후보에 넣을 수 있는 공격인지 확인</summary>
    public bool CanStartPattern(EnemyAttackSituation situation) =>
        patternType != EnemyAttackPatternType.None && attackWeight > 0f && (allowedSituations & situation) != 0;

    public float GetPlaySpeed(float normalizedTime) => ApplySpeedMultiplier(playSpeed.Evaluate(Mathf.Clamp01(normalizedTime)));

    public float GetStartupTime()
    {
        float firstHitFrame = ActiveStartFrame;
        float slowestSpeed = float.PositiveInfinity;
        for (int i = 0; i <= 8; i++)
        {
            float normalizedTime = firstHitFrame * i / (8f * Mathf.Max(1f, totalFrames));
            slowestSpeed = Mathf.Min(slowestSpeed, GetPlaySpeed(normalizedTime));
        }
        return firstHitFrame / (FrameRate * slowestSpeed);
    }

    public bool IsInStartRange(float gap) => gap >= MinDistance && gap <= StartMaxDistance;
}

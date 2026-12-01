using UnityEngine;

/// <summary>플레이어 판정 효과의 유효 구간. 입력 버퍼, 타이머 등을 처리하는 클래스</summary>
public sealed class PlayerGuardTiming
{
    private const int MaxParryPresses = 3;

    private int pressCount;
    private float parryUntil = float.NegativeInfinity;
    private float repeatUntil = float.NegativeInfinity;
    private float nextPressTime = float.NegativeInfinity;

    public float StartTime { get; private set; } = float.NegativeInfinity;

    /// <summary>
    /// 가드 첫 진입시
    /// </summary>
    public void TimerStart(float time) => StartTime = time;

    /// <summary>
    /// 가드 입력을 받을 수 있는지?
    /// </summary>
    public bool CanAcceptPress(float time) => time >= nextPressTime;

    /// <summary>
    /// 일정시간 내 가드 재진입 시 입력횟수를 기록하기 위해 다르게 진입하는 함수
    /// 가드 타이머 시작.
    /// </summary>
    internal void ApplyPress(float time, CombatSettings settings, float elapsedTime)
    {
        pressCount = time < repeatUntil ? Mathf.Min(pressCount + 1, MaxParryPresses + 1) : 1;
        StartTime = time;
        float parryDuration = pressCount <= MaxParryPresses ? settings.ParryWindow / pressCount : 0f;
        parryUntil = time + Mathf.Max(0f, parryDuration - elapsedTime);
        repeatUntil = time + Mathf.Max(0f, settings.GuardRepeatEffectDuration);
        nextPressTime = time + settings.GuardRepeatInputStartTime;
    }

    /// <summary>
    /// GuardHit 판정 이후 타이머들 처리하는 함수
    /// </summary>
    public void AfterGuardHit(float time, in DamageResult result, CombatSettings settings)
    {
        // 한 번 눌러 막거나 패링에 성공하면 다음 타는 정상 패링 창을 준다. 연타 끝의 일반 가드는 기록을 유지한다.
        if (result.DefenseType == DefenseType.Parry || pressCount <= 1)
        {
            pressCount = 0;
            repeatUntil = float.NegativeInfinity;
        }

        parryUntil = float.NegativeInfinity;
        nextPressTime = time + settings.GetGuardReinputDelay(result);
    }

    /// <summary>
    /// 방어의 결정 결과를 반환
    /// </summary>
    public DefenseType GetAvailableDefense(float time, bool held)
    {
        // 가드 판정이 열려있는지?
        if (time >= StartTime && time < parryUntil)
            return DefenseType.Parry;

        // 가드가 가능한 상태인지
        if (StartTime != float.NegativeInfinity && held)
            return DefenseType.NormalGuard;

        return DefenseType.None;
    }

    /// <summary>
    /// 가드 끝
    /// </summary>
    public void End()
    {
        StartTime = float.NegativeInfinity;
        parryUntil = float.NegativeInfinity;
    }

    /// <summary>
    /// 타이머 및 각 설정 초기화
    /// </summary>
    public void Reset()
    {
        End();
        pressCount = 0;
        repeatUntil = float.NegativeInfinity;
        nextPressTime = float.NegativeInfinity;
    }
}

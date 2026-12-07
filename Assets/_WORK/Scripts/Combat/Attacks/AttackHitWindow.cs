using System;
using UnityEngine;

public enum WeaponSlot
{
    Any,
    MainHand,
    OffHand
}

/// <summary>한 모션 안에 판정 구간을 지정하는 클래스</summary>
[Serializable]
public sealed class AttackHitWindow
{
    [InspectorName("사용 무기")] public WeaponSlot weapon;
    [InspectorName("판정 시작 프레임"), Min(0f)] public float startFrame;
    [InspectorName("판정 종료 프레임"), Min(0f)] public float endFrame;
    [InspectorName("타격 피해 배율"), Min(0f)] public float damageMultiplier = 1f;

    /// <summary>
    /// 유효한 판정인지?
    /// </summary>
    public bool IsValid => startFrame >= 0f && endFrame > startFrame && !float.IsInfinity(endFrame);

    /// <summary>
    /// 이 프레임에 이 손의 검이 타격 구간 안에 있나?
    /// </summary>
    public bool Includes(float frame, WeaponSlot slot) =>
        IsValid && (weapon == WeaponSlot.Any || weapon == slot) && frame >= startFrame && frame < endFrame;

    public static bool GetHitCheckRange(float previousFrame, float currentFrame, float startFrame, float endFrame,
        out float startRatio, out float endRatio)
    {
        if (currentFrame <= previousFrame || previousFrame >= endFrame || currentFrame < startFrame)
        {
            startRatio = endRatio = 0f;
            return false;
        }

        startRatio = Mathf.InverseLerp(previousFrame, currentFrame, startFrame);
        endRatio = Mathf.InverseLerp(previousFrame, currentFrame, endFrame);
        return true;
    }
}

using System;
using UnityEngine;

public enum WeaponSlot
{
    Any,
    MainHand,
    OffHand
}

/// <summary>한 모션 안에서 한 번 타격할 무기와 판정 구간을 지정합니다.</summary>
[Serializable]
public sealed class AttackHitWindow
{
    [InspectorName("사용 무기")] public WeaponSlot weapon;
    [InspectorName("판정 시작 프레임"), Min(0f)] public float startFrame;
    [InspectorName("판정 종료 프레임"), Min(0f)] public float endFrame;
    [Tooltip("이 타격창의 체력·체간 피해에 함께 적용합니다. 예: 0.5는 각각 절반입니다.")]
    [InspectorName("타격 피해 배율"), Min(0f)] public float damageMultiplier = 1f;

    internal bool IsValid => startFrame >= 0f && endFrame > startFrame && !float.IsInfinity(endFrame);

    internal bool UsesWeaponSlot(WeaponSlot slot) => weapon == WeaponSlot.Any || weapon == slot;

    public bool Includes(float frame, WeaponSlot slot) =>
        IsValid && frame >= startFrame && frame < endFrame && UsesWeaponSlot(slot);

    public static bool TryGetSweepRatios(float previousFrame, float currentFrame, float startFrame, float endFrame,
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

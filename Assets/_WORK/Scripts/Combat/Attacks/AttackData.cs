using UnityEngine;

/// <summary>일반공격은 가드·패링 가능, 특수공격은 둘 다 불가</summary>
public enum AttackType
{
    Normal = 0,
    Special = 1
}

/// <summary>공격이 캐릭터에 미치는 넉백 등급</summary>
public enum ImpactLevel
{
    None = 0,
    Light = 1,
    Medium = 2,
    Heavy = 3
}

/// <summary>공격이 패링됐을 때 공격 애니메이션을 어떻게 이어갈지 결정</summary>
public enum ParryResponse
{
    Rebound,
    Continue
}

public enum AttackPhase
{
    WindUp,
    Active,
    Recovery,
    Rebound
}

public class AttackData : ScriptableObject
{
    public const float FrameRate = 60f;
    private const float MinAnimationSpeed = 0.01f;

    [Header("타격 정보")]
    [Tooltip("피해량. 플레이어 공격은 공격력 1 기준이며, 공격력 배율을 적용합니다.")]
    [Min(0f)]
    public float damage;
    [Tooltip("직접 피격과 일반 가드의 체간 피해량. 패링에 성공한 수비자는 절반만 받습니다. 플레이어 공격은 공격력 1 기준입니다.")]
    [Min(0f)]
    public float postureDamage;

    [Header("패링당한 공격자의 체간 피해")]
    [Tooltip("패링당한 공격자에게 쌓이는 기본 체간 피해입니다. 공격자의 레벨 보정 대신 패링한 플레이어의 공격력 배율을 적용합니다.")]
    [Min(0f)] public float ReflectedPostureDamage;

    [Header("피격 반응")]
    [Tooltip("밀림·경직·방어 반동의 기본 등급입니다. Heavy는 준비 동작이 분명한 묵직한 공격에 지정하며, 플레이어가 직접 맞으면 다운됩니다. None은 밀림 없이 Light 연출을 사용합니다.")]
    [InspectorName("피격 강도"), SerializeField] private ImpactLevel impactLevel = ImpactLevel.Light;
    public ImpactLevel ImpactLevel => impactLevel;

    [Tooltip("기본기 최대 사거리를 올림한 뒤 1m를 더한 밀림량입니다. 강공격을 가드·패링한 수비자에게만 적용합니다. 직격에는 사용하지 않습니다.")]
    [InspectorName("강공격 방어 밀림 거리 (0 = 공통값)"), SerializeField, Min(0f)] private float heavyGuardKnockbackDistance;
    public float HeavyGuardKnockbackDistance => heavyGuardKnockbackDistance;

    [Header("공격 종류")]
    [Tooltip("Normal: 가드·패링 가능 / Special: 가드·패링 불가")]
    [SerializeField] private AttackType type = AttackType.Normal;
    public AttackType Type => type;
    public bool CanGuard => Type == AttackType.Normal;

    [Header("패링당했을 때")]
    [Tooltip("일반 타격에만 적용합니다. 강공격은 패링당해도 모션을 끝까지 재생하고, 위협공격은 패링할 수 없습니다.")]
    [SerializeField] private ParryResponse parryResponse = ParryResponse.Rebound;
    public bool CanRebound => CanGuard && ImpactLevel != ImpactLevel.Heavy && parryResponse == ParryResponse.Rebound;

    [Header("사거리 (0 = 미설정)")]
    [Tooltip("최대 거리")]
    [SerializeField, Min(0f)] private float maxDistance;
    public float MaxDistance => maxDistance;

    [Header("애니메이션")]
    public AnimationClip animationClip;
    public string animationStateName;
    public int AnimationHash => Animator.StringToHash(animationStateName);

    [Tooltip("애니메이션 재생 속도")]
    [SerializeField, Min(MinAnimationSpeed)] private float animationSpeed = 1f;

    public float AnimationSpeed => ApplySpeedMultiplier(1f);
    protected float ApplySpeedMultiplier(float multiplier) => Mathf.Max(MinAnimationSpeed, animationSpeed * multiplier);

    /// <summary>60fps 기준 클립에 재생 속도를 적용한 초당 진행 프레임 수. 게임 FPS와는 별개입니다.</summary>
    public float FramesPerSecond => FrameRate * AnimationSpeed;

    [Header("타이밍 설정 (프레임 단위 입력)")]
    [Tooltip("애니메이션의 전체 프레임 수")]
    [Min(1f)]
    public float totalFrames = 60f;

    [Tooltip("타격 판정이 켜지는 프레임")]
    public float activeStartFrame = 15f;
    [Tooltip("Recovery 시작 프레임")]
    public float recoveryStartFrame = 45f;

    public virtual float ActiveStartFrame => activeStartFrame;
    public virtual float RecoveryStartFrame => recoveryStartFrame;

    /// <summary>플레이어 공격은 항상 타격창이 있고, 적은 등록된 타격 구간이 있을 때만 판정합니다.</summary>
    public virtual bool HasHitWindow => true;
}

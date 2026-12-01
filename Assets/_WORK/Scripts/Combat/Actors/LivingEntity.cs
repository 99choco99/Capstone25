using System;
using UnityEngine;

public abstract class LivingEntity : MonoBehaviour, IDamageable
{
    public abstract Faction TargetFaction { get; }

    //======= =스탯= ====
    public float MaxHp { get; protected set; }
    public float MaxPosture { get; protected set; }
    public float CurrentPosture { get; protected set; }
    public float CurrentHp { get; protected set; }

    //======== 상태 변수====
    public bool IsDead { get; private set; }
    public bool IsInvincible { get; set; }
    public bool IsHealthDepleted => CurrentHp <= 0f;
    public bool IsPostureBroken { get; private set; }
    /// <summary>생존 상태이고 HP가 남아 있으며 체간이 무너지지 않았을 때만 행동할 수 있다.</summary>
    public bool CanAct => !IsDead && !IsHealthDepleted && !IsPostureBroken;

    //==== 이벤트 ====
    public event Action<float, float> OnHpChanged;
    public event Action<float, float> OnPostureChanged;
    public event Action OnHealthDepleted;
    public event Action OnPostureBroken;
    public event Action<DamageResult> OnDamage;
    public event Action OnDeath;

    private float currentRecoveryTimer;
    private int lastPostureDamageFrame = -1;

    protected virtual IDefenser Defenser => null;
    protected virtual float DeflectPostureMultiplier => 1f;
    protected virtual PostureRecoveryMode CurrentPostureRecoveryMode => PostureRecoveryMode.Disabled;
    protected abstract CombatSettings.PostureRecovery PostureRecovery { get; }

    protected virtual void Awake()
    {
        MaxHp = 100f;
        MaxPosture = 100f;
    }

    protected virtual void LateUpdate() => PostureAutoRecovery();

    /// <summary>
    /// 체간 자동 회복
    /// </summary>
    private void PostureAutoRecovery()
    {
        if (IsDead || CurrentPosture <= 0f)
            return;

        PostureRecoveryMode recoveryMode = CurrentPostureRecoveryMode;
        if (recoveryMode == PostureRecoveryMode.HitReaction)
        {
            currentRecoveryTimer = PostureRecovery.Delay;
            return;
        }

        if (currentRecoveryTimer > 0f)
        {
            currentRecoveryTimer = Mathf.Max(0f, currentRecoveryTimer - Time.deltaTime);
            return;
        }

        if (lastPostureDamageFrame == Time.frameCount || recoveryMode == PostureRecoveryMode.Disabled)
            return;

        float hpPercentage = MaxHp > 0f ? CurrentHp / MaxHp : 0f;
        float dynamicRecoveryRate = MaxPosture * PostureRecovery.RateRatio * PostureRecovery.GetHealthMultiplier(hpPercentage);

        if (recoveryMode == PostureRecoveryMode.GuardBoosted)
            dynamicRecoveryRate *= PostureRecovery.GuardMultiplier;

        if (dynamicRecoveryRate <= 0f)
            return;

        RestorePosture(dynamicRecoveryRate * Time.deltaTime);
    }

    /// <summary>
    /// 모든 공격을 계산하고 피해를 입히는 함수. 데미지 파이프라인 두번째 지점
    /// </summary>
    public bool ReceiveDamage(in DamageRequest request, out DamageResult result)
    {
        if (!CanReceiveDamage())
        {
            result = default;
            return false;
        }

        DefenseType defense = Defenser?.DecideDefense(request) ?? DefenseType.None;
        bool parried = defense == DefenseType.Parry;

        float distance = float.PositiveInfinity;
        if (request.Attacker != null)
        {
            Vector3 direction = transform.position - request.Attacker.transform.position;
            direction.y = 0f;
            distance = direction.magnitude;
        }
        result = new DamageResult(request, defense, distance, IsPostureBroken);

        DamagePayload payload = request.GetDamage(defense);

        float previousHp = CurrentHp;
        CurrentHp = Mathf.Max(0f, CurrentHp - payload.HealthDamage);

        if (CurrentHp < previousHp)
            OnHpChanged?.Invoke(CurrentHp, MaxHp);

        // 완벽 패링도 체간 피해는 받지만 체간이 붕괴되진 않음.
        bool postureBrokenNow = ApplyPostureDamage(payload.PostureDamage, !parried);
        bool healthDepletedNow = previousHp > 0f && IsHealthDepleted;

        if (healthDepletedNow)
        {
            OnHealthDepleted?.Invoke();
            HandleHealthDepleted();
        }
        else if (postureBrokenNow)
            OnPostureBroken?.Invoke();

        OnDamage?.Invoke(result);

        //체간 반사
        if (parried)
            ApplyDeflectPosture(request);

        return true;
    }

    /// <summary>
    /// 체간 피해만 적용
    /// </summary>
    public void ReceivePostureDamage(float postureDamage)
    {
        if (CanReceiveDamage() && ApplyPostureDamage(postureDamage, true))
            OnPostureBroken?.Invoke();
    }

    /// <summary>데미지를 받을 수 있는 상태인지</summary>
    protected virtual bool CanReceiveDamage() => !IsDead && !IsInvincible && !IsHealthDepleted;

    /// <summary>
    /// 피가 0이 될 때 호출되는 함수
    /// <para>기본적으로 목숨이 없으면 Die함수 호출</para>
    /// </summary>
    protected virtual void HandleHealthDepleted() => Die();

    /// <summary>
    /// 체간 데미지 적용
    /// </summary>
    /// <returns>이번 체간 피해로 실제 체간 붕괴 조건을 처음 만족했다면 true.</returns>
    private bool ApplyPostureDamage(float postureDamage, bool canBreak)
    {
        postureDamage = Mathf.Max(0f, postureDamage);
        if (postureDamage <= 0f)
            return false;

        float maxPosture = Mathf.Max(0f, MaxPosture);
        if (maxPosture <= 0f)
            return false;

        float previousPosture = CurrentPosture;
        CurrentPosture = Mathf.Min(previousPosture + postureDamage, maxPosture);

        currentRecoveryTimer = PostureRecovery.Delay;
        lastPostureDamageFrame = Time.frameCount;
        OnPostureChanged?.Invoke(CurrentPosture, maxPosture);

        bool brokeNow = canBreak && !IsPostureBroken && previousPosture + postureDamage >= maxPosture;

        if (brokeNow)
            IsPostureBroken = true;

        return brokeNow;
    }

    /// <summary>
    /// 패링 성공 시 체간 피해를 반사
    /// </summary>
    private void ApplyDeflectPosture(in DamageRequest request)
    {
        if (request.Attacker == null)
            return;

        float postureDamage = request.DeflectedPostureDamage * DeflectPostureMultiplier;
        if (postureDamage <= 0f)
            return;

        if (!request.Attacker.TryGetComponent(out IDamageable attacker) || attacker.TargetFaction == Faction.PlayerTeam)
            return;

        attacker.ReceivePostureDamage(postureDamage);
    }

    /// <summary>
    /// 죽음 처리
    /// </summary>
    public virtual void Die()
    {
        if (IsDead)
            return;

        IsDead = true;
        OnDeath?.Invoke();
    }

    /// <summary>
    /// 체력 회복
    /// </summary>
    public virtual void RestoreHealth(float heal)
    {
        CurrentHp = Mathf.Min(CurrentHp + Mathf.Max(0f, heal), MaxHp);
        OnHpChanged?.Invoke(CurrentHp, MaxHp);
    }

    /// <summary>현재 쌓인 체간 피해를 지정량만큼 회복</summary>
    public void RestorePosture(float amount)
    {
        if (IsDead || amount <= 0f)
            return;

        float previousPosture = CurrentPosture;
        CurrentPosture = Mathf.Max(0f, CurrentPosture - amount);
        if (!Mathf.Approximately(previousPosture, CurrentPosture))
            OnPostureChanged?.Invoke(CurrentPosture, MaxPosture);
    }

    /// <summary>
    /// 체간 초기화
    /// </summary>
    public virtual void ResetPosture()
    {
        CurrentPosture = 0f;
        IsPostureBroken = false;
        currentRecoveryTimer = 0f;
        OnPostureChanged?.Invoke(CurrentPosture, MaxPosture);
    }
}

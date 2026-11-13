using UnityEngine;
using SoundEffectManager;

/// <summary>
/// 적의 무기 판정과 방어 판정을 담당
/// </summary>
public class EnemyCombat : MonoBehaviour, IWeaponOwner, IDefenser
{
    private Enemy owner;

    public Faction OwnerFaction => Faction.EnemyTeam;
    public bool HasProcessedTarget(IDamageable target) => CurrentAttack != null && !CurrentAttack.HasSeparateHitWindows
        && hitTargets.HasProcessedTarget(target);
    public EnemyAttackData CurrentAttack { get; private set; }
    private DefenseType currentDefense;
    private int defenseAttackVersion;

    /// <summary>
    /// TargetingUI는 이 값이 true인 동안 적 위에 경고를 표시
    /// </summary>
    public bool IsSpecialAttack { get; private set; }

    private EnemyData data;

    private Weapon[] weapons;
    private int[] weaponHitWindows;
    private HitTargetTracker[] windowHitTargets = System.Array.Empty<HitTargetTracker>();
    // 같은 대상을 중복 타격하지 않도록 기록
    private readonly HitTargetTracker hitTargets = new();

    private void Awake()
    {
        owner = GetComponent<Enemy>();
        data = GetComponent<EnemyStats>().Data;
        weapons = GetComponentsInChildren<Weapon>();
        weaponHitWindows = new int[weapons.Length];
        System.Array.Fill(weaponHitWindows, -1);
    }

    /// <summary>새 공격을 시작할 때 공격 원본 데이터를 등록</summary>
    public void SetAttackData(EnemyAttackData attackData)
    {
        owner.Motor.StopAttackPressure();
        CurrentAttack = attackData;
        hitTargets.Clear();
        if (attackData != null && attackData.HasSeparateHitWindows)
        {
            if (windowHitTargets.Length < attackData.hitWindows.Length)
            {
                int previousLength = windowHitTargets.Length;
                System.Array.Resize(ref windowHitTargets, attackData.hitWindows.Length);
                for (int i = previousLength; i < windowHitTargets.Length; i++)
                    windowHitTargets[i] = new HitTargetTracker();
            }
            foreach (HitTargetTracker targets in windowHitTargets)
                targets.Clear();
            System.Array.Fill(weaponHitWindows, -1);
        }
        IsSpecialAttack = attackData != null && attackData.Type != AttackType.Normal;
        if (attackData != null && attackData.HasHitWindow)
            foreach (Weapon weapon in weapons)
                if (weapon.HitGroup == attackData.HitGroup && weapon.ReadCurrentHitPoints())
                    weapon.RememberHitPoints();
    }

    /// <summary>
    /// 무기가 상대에게 닿았을 때 데미지 파이프라인 시작점
    /// </summary>
    public void OnWeaponHit(
        IDamageable target,
        Collider targetCollider,
        Weapon weapon,
        Vector3 hitPoint)
    {
        if (CurrentAttack == null || target == null || targetCollider == null || weapon == null)
            return;

        Vector3 hitDirection = targetCollider.transform.position - transform.position;

        HitTargetTracker targets = hitTargets;
        float healthScale = 1f, postureScale = 1f;
        if (CurrentAttack.HasSeparateHitWindows)
        {
            int weaponIndex = System.Array.IndexOf(weapons, weapon);
            int windowIndex = weaponIndex >= 0 ? weaponHitWindows[weaponIndex] : -1;
            if (windowIndex < 0)
                return;
            AttackHitWindow window = CurrentAttack.hitWindows[windowIndex];
            targets = windowHitTargets[windowIndex];
            healthScale = window.damageMultiplier;
            postureScale = window.postureMultiplier;
        }
        DamageRequest request = DamageRequest.AttackDamage(weapon, CurrentAttack, hitPoint, hitDirection,
            attackerScale: owner.Stats.DamageMultiplier, healthScale: healthScale, postureScale: postureScale);

        if (targets.RequestDamage(target, request, out DamageResult result))
        {
            IsSpecialAttack = false;

            Player playerTarget = targetCollider.GetComponentInParent<Player>();
            owner.Motor.RecordAttackContact(playerTarget, result);
            if (KnockBackPolicy.CanApplyAttackPressure(result))
                owner.Motor.StartAttackPressure(playerTarget, result);
            else
                owner.Motor.StopAttackPressure();

            if (HitStopManager.Instance != null)
                HitStopManager.Instance.HitStop(result);

            owner.StateMachine?.CurrentState?.HandleAttackAccepted(result);

            //넉백
            if (result.IsParryRebound && !owner.Stats.IsDead
                && !owner.Stats.IsHealthDepleted && !owner.Stats.IsPostureBroken && !owner.IsBeingExecuted)
                owner.Motor.StartKnockback(-result.HitDirection, KnockBackPolicy.AttackerKnockBack(result));
        }
    }


    /// <summary>
    /// 피해를 적용하기 전에 방어 가능한지 확인하는 함수
    /// </summary>
    public DefenseType DecideDefense(in DamageRequest request)
    {
        // 가드 모션이 남아 있어도 다른 공격에는 이전 방어 판정을 적용하지 않습니다.
        if (currentDefense == DefenseType.None
            || !owner.AttackObserver.IsCurrentAttack(request.Attacker, defenseAttackVersion))
            return DefenseType.None;

        return DefenseResolver.Resolve(currentDefense, request, transform.forward, data.guardAngle);
    }

    public bool CanReceiveAttackPressure(Vector3 hitDirection, DefenseType defense)
    {
        if (!owner.CanBeAttackMovementTarget)
            return false;

        if (defense == DefenseType.None)
            return owner.StateMachine?.CurrentState is EnemyHitState;

        return owner.StateMachine?.CurrentState is EnemyGuardState && IsAttackFromFront(hitDirection);
    }

    /// <summary>
    /// 현재 방어 타입 세팅
    /// </summary>
    public void SetDefense(DefenseType defense, int attackVersion)
    {
        currentDefense = defense;
        defenseAttackVersion = attackVersion;
    }

    /// <summary>
    /// 현재 방어 타입 초기화
    /// </summary>
    public void ClearDefense()
    {
        currentDefense = DefenseType.None;
    }

    /// <summary>지난 자세부터 현재 자세까지, 각 무기의 타격창과 겹치는 부분만 검사합니다.</summary>
    internal void UpdateAttackHitWindows(float previousFrame, float frame)
    {
        EnemyAttackData attack = CurrentAttack;
        if (attack == null || frame <= previousFrame)
            return;

        previousFrame = Mathf.Max(0f, previousFrame);
        bool opened = false;
        for (int i = 0; i < weapons.Length; i++)
        {
            Weapon weapon = weapons[i];
            if (weapon.HitGroup != attack.HitGroup || !weapon.ReadCurrentHitPoints())
                continue;

            int previousWindow = weaponHitWindows[i];
            int currentWindow = attack.GetHitWindowIndex(frame, weapon.Slot);
            if (currentWindow != previousWindow)
            {
                weapon.CloseHitWindow();
                if (currentWindow >= 0)
                {
                    weapon.OpenHitWindow(resetHitPoints: false);
                    if (!opened && SoundManager.Instance != null)
                        SoundManager.Instance.Play(SfxKeys.Attack, transform.position);
                    opened = true;
                }
            }

            int count = attack.HasSeparateHitWindows ? attack.hitWindows.Length : 1;
            for (int index = 0; index < count; index++)
            {
                AttackHitWindow window = attack.HasSeparateHitWindows ? attack.hitWindows[index] : null;
                if (attack.HasSeparateHitWindows && (window == null || !window.Includes(window.startFrame, weapon.Slot)))
                    continue;

                float start = window?.startFrame ?? attack.ActiveStartFrame;
                float end = window?.endFrame ?? attack.RecoveryStartFrame;
                if (previousFrame >= end || frame < start)
                    continue;

                // 진입·유지·이탈·통과 모두 같은 타격 구간으로 잘라서 검사합니다.
                weaponHitWindows[i] = index;
                float startRatio = Mathf.InverseLerp(previousFrame, frame, start);
                float endRatio = Mathf.InverseLerp(previousFrame, frame, end);
                weapon.CheckHits(startRatio, endRatio);
                if (CurrentAttack != attack)
                    return;
            }
            weaponHitWindows[i] = currentWindow;
            weapon.RememberHitPoints();
        }
    }

    /// <summary>
    /// 공격판정 종료
    /// </summary>
    public void CloseAttackHitWindow(bool preservePressure = false)
    {
        if (!preservePressure)
            owner.Motor.StopAttackPressure();
        foreach (Weapon weapon in weapons)
            weapon.CloseHitWindow();

        // Awake에서 무기 수에 맞춰 생성한 배열은 공격 종료 때 값만 초기화합니다.
        System.Array.Fill(weaponHitWindows, -1);
        IsSpecialAttack = false;
    }

    /// <summary>
    /// 공격 취소
    /// </summary>
    public void CancelAttack()
    {
        CloseAttackHitWindow();
        hitTargets.Clear();
        CurrentAttack = null;
    }

    /// <summary>
    /// 앞에서 맞은건가 뒤로 맞은건가 판정
    /// </summary>
    private bool IsAttackFromFront(Vector3 hitDirection)
    {
        return DefenseResolver.IsAttackFromFront(transform.forward, hitDirection, data.guardAngle);
    }
}

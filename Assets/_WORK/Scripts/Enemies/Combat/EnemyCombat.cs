using System;
using System.Collections.Generic;
using UnityEngine;
using SoundEffectManager;

/// <summary>
/// 적의 무기 판정과 방어 판정을 담당
/// </summary>
public class EnemyCombat : MonoBehaviour, IWeaponOwner, IDefenser
{
    private Enemy owner;
    private EnemyData data;

    public Faction OwnerFaction => Faction.EnemyTeam;
    public EnemyAttackData CurrentAttack { get; private set; }

    /// <summary>
    /// TargetingUI는 이 값이 true인 동안 적 위에 경고를 표시
    /// </summary>
    public bool IsSpecialAttack { get; private set; }

    private Weapon[] weapons;
    private AttackHitWindow[] hitWindowByWeapon;
    private int checkingWindowIndex = -1;
    // 같은 대상을 타격 구간별로 중복 타격하지 않도록 기록 (단일 타격창은 0번 인덱스 사용)
    private readonly List<HashSet<IDamageable>> hitTargetsByWindow = new();

    private DefenseType currentDefense;
    private int defenseVersion;
    internal bool HasPlannedDefense => currentDefense != DefenseType.None
        && owner.AttackObserver.IsCurrentAttack(defenseVersion);

    private void Awake()
    {
        owner = GetComponent<Enemy>();
        data = GetComponent<EnemyStats>().Data;
        weapons = GetComponentsInChildren<Weapon>();
        hitWindowByWeapon = new AttackHitWindow[weapons.Length];
    }

    //============ 공격 준비와 타격창 ============

    /// <summary>새 공격을 시작할 때 공격 원본 데이터를 등록</summary>
    public void SetAttackData(EnemyAttackData attackData)
    {
        CloseAttackHitWindow();

        CurrentAttack = attackData;
        while (hitTargetsByWindow.Count < attackData.HitWindowCount)
            hitTargetsByWindow.Add(new HashSet<IDamageable>());

        ClearHitTargets();

        IsSpecialAttack = attackData.Type != AttackType.Normal;
        owner.Motor.BeginAttackReach(attackData);
        if (attackData.HasHitWindow)
        {
            foreach (Weapon weapon in weapons)
                if (weapon.WeaponGroup == attackData.WeaponGroup)
                    weapon.ResetHitPoints();
        }
    }

    /// <summary>
    /// 피격정보 초기화
    /// </summary>
    private void ClearHitTargets()
    {
        foreach (var targets in hitTargetsByWindow)
            targets.Clear();
    }

    /// <summary>각 무기의 판정을 update 시키는 함수</summary>
    internal void UpdateAttackHits(float previousFrame, float currentFrame)
    {
        EnemyAttackData attack = CurrentAttack;
        if (attack == null || !attack.HasHitWindow || currentFrame <= previousFrame)
            return;

        previousFrame = Mathf.Max(0f, previousFrame);
        bool soundPlayed = false;
        for (int weaponIndex = 0; weaponIndex < weapons.Length; weaponIndex++)
        {
            Weapon weapon = weapons[weaponIndex];
            if (weapon.WeaponGroup != attack.WeaponGroup || !weapon.ReadCurrentHitPoints())
                continue;

            AttackHitWindow hitWindow = attack.GetHitWindow(currentFrame, weapon.Slot);
            UpdateHitWindowEffects(weaponIndex, hitWindow, ref soundPlayed);
            if (!CheckWeaponHitWindows(weapon, attack, previousFrame, currentFrame))
                return;

            weapon.RememberHitPoints();
        }
    }

    /// <summary>
    /// 검 잔상과 휘두르는 소리를 타격창에 맞추는 함수
    /// </summary>
    private void UpdateHitWindowEffects(int weaponIndex, AttackHitWindow hitWindow, ref bool soundPlayed)
    {
        if (hitWindow == hitWindowByWeapon[weaponIndex])
            return;

        hitWindowByWeapon[weaponIndex] = hitWindow;
        Weapon weapon = weapons[weaponIndex];
        weapon.CloseHitWindow();
        if (hitWindow == null)
            return;
                
        weapon.OpenHitWindow();
        if (!soundPlayed && SoundManager.Instance != null)
            SoundManager.Instance.Play(SfxKeys.Attack, transform.position);
        soundPlayed = true;
    }

    /// <summary>
    /// 무기 판정 처리 검사
    /// </summary>
    private bool CheckWeaponHitWindows(Weapon weapon, EnemyAttackData attack, float previousFrame, float currentFrame)
    {
        for (int index = 0; index < attack.hitWindows.Length; index++)
        {
            AttackHitWindow window = attack.hitWindows[index];
            if (window == null || !window.IsValid || !window.UsesWeaponSlot(weapon.Slot))
                continue;

            checkingWindowIndex = index;
            weapon.CheckHitWindow(previousFrame, currentFrame, window.startFrame, window.endFrame);
            // 접촉 처리 중 반동이나 공격 교체로 창이 닫혔다면, 남은 창과 다른 손도 검사하지 않는다.
            if (checkingWindowIndex < 0)
                return false;
            checkingWindowIndex = -1;
        }
        return true;
    }

    //============ 무기 접촉 처리 ============

    public bool HasProcessedTarget(IDamageable target) =>
        checkingWindowIndex >= 0 && hitTargetsByWindow[checkingWindowIndex].Contains(target);

    /// <summary>
    /// 무기가 상대에게 닿았을 때 데미지 파이프라인 시작점
    /// </summary>
    public void OnWeaponHit(IDamageable target, Collider targetCollider, Weapon weapon, Vector3 hitPoint)
    {
        if (CurrentAttack == null || checkingWindowIndex < 0 || target == null || targetCollider == null || weapon == null)
            return;

        AttackHitWindow window = CurrentAttack.hitWindows[checkingWindowIndex];
        Vector3 hitDirection = targetCollider.transform.position - transform.position;
        DamageRequest request = new DamageRequest(weapon, CurrentAttack, hitPoint, hitDirection, 1f, window.damageMultiplier);

        // 양손이 같은 타격창을 쓰면 한 번만 소비하고, 별도 타격창이면 다시 맞을 수 있다.
        if (!hitTargetsByWindow[checkingWindowIndex].Add(target))
            return;

        if (!target.ReceiveDamage(request, out DamageResult result))
            return;

        IsSpecialAttack = false;

        Player player = targetCollider.GetComponentInParent<Player>();
        owner.Motor.ApplyAttackContact(player, result);

        if (HitStopManager.Instance != null)
            HitStopManager.Instance.HitStop(result);

        owner.StateMachine?.CurrentState?.AttackAccepted(result);
    }

    //============ 공격 종료와 취소 ============

    /// <summary>
    /// 공격판정 종료
    /// </summary>
    public void CloseAttackHitWindow(bool preservePressure = false)
    {
        if (!preservePressure)
            owner.Motor.StopAttackPressure();
        foreach (Weapon weapon in weapons)
            weapon.CloseHitWindow();

        Array.Fill(hitWindowByWeapon, null);
        checkingWindowIndex = -1;
        IsSpecialAttack = false;
    }

    /// <summary>
    /// 공격 취소
    /// </summary>
    public void CancelAttack()
    {
        CloseAttackHitWindow();
        owner.Motor.ClearAttackReach();
        ClearHitTargets();
        CurrentAttack = null;
    }

    //=================== 방어 등록과 접촉 판정 ========================

    /// <summary>
    /// 사용할 방어를 세팅
    /// </summary>
    public void SetDefense(DefenseType defense)
    {
        currentDefense = defense;
        defenseVersion = owner.AttackObserver.CurrentAttackVersion;
    }

    /// <summary>
    /// 현재 방어 타입 초기화
    /// </summary>
    public void ClearDefense()
    {
        currentDefense = DefenseType.None;
    }

    /// <summary>
    /// 피해를 적용하기 전에 방어 가능한지 확인하는 함수
    /// </summary>
    public DefenseType DecideDefense(in DamageRequest request)
    {
        if (!HasPlannedDefense || !owner.AttackObserver.IsObservedPlayer(request.Attacker))
            return DefenseType.None;

        if (!owner.AnimationController.IsEnemyGuardReady(data.guardFrame))
            return DefenseType.None;

        return DefenseRules.GetDefenseResult(currentDefense, request, transform.forward, data.guardAngle);
    }

    public bool CanReceiveAttackPressure(Vector3 hitDirection, DefenseType defense)
    {
        if (!owner.CanBeAttackMovementTarget)
            return false;

        if (defense == DefenseType.None)
            return owner.StateMachine?.CurrentState is EnemyHitState;

        return owner.StateMachine?.CurrentState is EnemyGuardState
            && DefenseRules.IsFrontAttack(transform.forward, hitDirection, data.guardAngle);
    }
}

using System;
using System.Collections.Generic;
using SoundEffectManager;
using UnityEngine;

[RequireComponent(typeof(Player))]
public class PlayerCombat : MonoBehaviour, IWeaponOwner, IDefender
{
    private Player player;

    public Faction OwnerFaction => Faction.PlayerTeam;

    public Weapon CurrentWeapon { get; private set; }

    [Header("공격 데이터")]
    public PlayerAttackData FirstAttackData;
    public PlayerAttackData SprintAttackData;
    public PlayerAttackData CurrentAttack { get; private set; }

    [Header("방어 설정")]
    [SerializeField, Range(0f, 180f)] private float guardAngle = 120f;
    internal float GuardAngle => guardAngle;

    private readonly HashSet<IDamageable> hitTargets = new();
    private float nextAttackTime;

    public bool IsAttackCommitted { get; private set; }
    public bool CanStartAttack => Time.time >= nextAttackTime;

    public event Action<float> AttackCommitted;
    public event Action AttackEnded;

    private void Awake()
    {
        player = GetComponent<Player>();
        CurrentWeapon = GetComponentInChildren<Weapon>();
    }

    private void OnDisable() => nextAttackTime = 0f;

    //===================== 공격 준비와 시작 =======================

    public void PrepareAttack(PlayerAttackData attackData)
    {
        CloseHitWindow();
        CurrentAttack = attackData;
        CurrentWeapon.ResetHitPoints();
    }

    /// <summary>
    /// 공격 확정. 검 판정이 열릴 시간을 적에게 알려줌
    /// </summary>
    public void CommitAttack(float currentFrame)
    {
        PlayerAttackData attack = CurrentAttack;
        if (attack == null || IsAttackCommitted || currentFrame < attack.commitFrame)
            return;

        float remainingUntilActive = Mathf.Max(0f, (attack.ActiveStartFrame - currentFrame) / attack.FramesPerSecond);
        IsAttackCommitted = true;
        AttackCommitted?.Invoke(Time.time + remainingUntilActive);
    }

    public void OpenAttackHitWindow()
    {
        hitTargets.Clear();
        CurrentWeapon.OpenHitWindow();
        if (SoundManager.Instance != null)
            SoundManager.Instance.Play(SfxKeys.Attack, CurrentWeapon.transform.position);
    }

    internal void UpdateAttackHitWindow(float previousFrame, float currentFrame)
    {
        PlayerAttackData attack = CurrentAttack;
        if (attack == null || !CurrentWeapon.ReadCurrentHitPoints())
            return;

        if (IsAttackCommitted)
            CurrentWeapon.CheckHitWindow(previousFrame, currentFrame, attack.ActiveStartFrame, attack.RecoveryStartFrame);

        if (CurrentAttack == attack)
            CurrentWeapon.RememberHitPoints();
    }

    //======================== 공격 접촉과 반응 ===========================

    /// <summary>넉백 뒤 첫타가 닿을 거리. 패링 반동도 평타 첫타의 기본 사거리를 쓴다.</summary>
    internal static float GetFirstAttackGap()
    {
        Player player = Player.Instance;
        PlayerAttackData firstAttack = player != null ? player.Combat.FirstAttackData : null;
        return firstAttack != null ? firstAttack.PreferredStartDistance : 0f;
    }

    /// <summary>무기가 상대에게 닿았을 때 데미지 파이프라인 시작점</summary>
    public void OnWeaponHit(IDamageable target, Collider targetCollider, Weapon weapon, Vector3 hitPoint)
    {
        if (CurrentAttack == null)
            return;

        Vector3 hitDirection = targetCollider.transform.position - transform.position;
        DamageRequest request = new (weapon, CurrentAttack, hitPoint, hitDirection, CurrentAttack.TargetGap, attackMultiplier: player.Stats.DamageRatio);

        if (!hitTargets.Add(target))
            return;

        if (!target.ReceiveDamage(request, out DamageResult result))
            return;

        Enemy enemy = targetCollider.GetComponentInParent<Enemy>();
        player.Motor.PrepareAnimPush(enemy != null ? enemy.Motor : null, result);

        if (HitStopManager.Instance != null)
            HitStopManager.Instance.HitStop(result);

        player.StateMachine?.CurrentState?.AttackAccepted(result);
    }

    public bool HasProcessedTarget(IDamageable target) => hitTargets.Contains(target);

    //============ 공격 종료와 재공격 대기 ============

    private void CloseHitWindow(bool keepAnimPush = false)
    {
        if (!keepAnimPush)
            player.Motor.StopAnimPush();
        if (CurrentWeapon != null)
            CurrentWeapon.CloseHitWindow();

        bool notify = CurrentAttack != null && IsAttackCommitted;
        IsAttackCommitted = false;
        if (notify)
            AttackEnded?.Invoke();
    }

    public void EndAttack(bool keepAnimPush = false)
    {
        CloseHitWindow(keepAnimPush);
        CurrentAttack = null;
    }

    /// <summary>평캔 방지. 평타 -> 가드 -> 평타 때 남은 공격 딜레이를 기억</summary>
    public void KeepAttackDelay(PlayerAttackData attackData, float currentFrame)
    {
        float remainingFrames = Mathf.Max(0f, attackData.comboStartFrame - currentFrame);
        nextAttackTime = Mathf.Max(nextAttackTime, Time.time + remainingFrames / attackData.FramesPerSecond);
    }

    //============ 방어와 압박 수신 ============

    /// <summary>방어를 어떻게 할건지 정함</summary>
    public DefenseType DecideDefense(in DamageRequest request)
    {
        if (player.StateMachine?.CurrentState is not PlayerGuardState guardState)
            return DefenseType.None;

        return DefenseRules.GetDefenseResult(guardState.GetDefense(), request, transform.forward, guardAngle);
    }
}

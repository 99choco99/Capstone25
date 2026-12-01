using System;
using System.Collections.Generic;
using SoundEffectManager;
using UnityEngine;

[RequireComponent(typeof(Player))]
public class PlayerCombat : MonoBehaviour, IWeaponOwner, IDefenser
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
        player.Motor.PrepareAttackReach(attackData);
        CurrentWeapon.ResetHitPoints();
    }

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

    /// <summary>
    /// 무기가 상대에게 닿았을 때 데미지 파이프라인 시작점
    /// </summary>
    public void OnWeaponHit(IDamageable target, Collider targetCollider, Weapon weapon, Vector3 hitPoint)
    {
        if (CurrentAttack == null)
            return;

        Vector3 hitDirection = targetCollider.transform.position - transform.position;
        DamageRequest request = new (weapon, CurrentAttack, hitPoint, hitDirection, player.Stats.DamageScale);

        if (!hitTargets.Add(target))
            return;

        if (!target.ReceiveDamage(request, out DamageResult result))
            return;

        Enemy enemy = targetCollider.GetComponentInParent<Enemy>();
        player.Motor.ApplyAttackContact(enemy, result);

        if (HitStopManager.Instance != null)
            HitStopManager.Instance.HitStop(result);

        player.StateMachine?.CurrentState?.AttackAccepted(result);
    }

    public bool HasProcessedTarget(IDamageable target) => hitTargets.Contains(target);

    //============ 공격 종료와 재공격 대기 ============

    public void CloseHitWindow(bool preservePressure = false)
    {
        if (!preservePressure)
            player.Motor.StopAttackPressure();
        if (CurrentWeapon != null)
            CurrentWeapon.CloseHitWindow();

        bool notify = CurrentAttack != null && IsAttackCommitted;
        IsAttackCommitted = false;
        if (notify)
            AttackEnded?.Invoke();
    }

    public void EndAttack(bool preservePressure = false)
    {
        player.Motor.StopAttackReach();
        CloseHitWindow(preservePressure);
        CurrentAttack = null;
    }

    /// <summary>평캔 방지. 평타 -> 가드 -> 평타 때 남은 공격 딜레이를 기억</summary>
    public void KeepAttackDelay(PlayerAttackData attackData, float currentFrame)
    {
        float remainingFrames = Mathf.Max(0f, attackData.comboStartFrame - currentFrame);
        nextAttackTime = Mathf.Max(nextAttackTime, Time.time + remainingFrames / attackData.FramesPerSecond);
    }

    //============ 방어와 압박 수신 ============

    public DefenseType DecideDefense(in DamageRequest request)
    {
        if (player.StateMachine?.CurrentState is not PlayerGuardState guardState)
            return DefenseType.None;

        return DefenseRules.GetDefenseResult(guardState.GetDefense(), request, transform.forward, guardAngle);
    }

    public bool CanReceiveAttackPressure(Vector3 hitDirection, DefenseType defense)
    {
        if (!player.isActiveAndEnabled || !player.Motor.Controller.enabled || !player.Stats.CanAct || player.Stats.IsInvincible || player.Execution.IsExecuting)
            return false;

        PlayerState currentState = player.StateMachine?.CurrentState;
        if (defense == DefenseType.None)
            return currentState is PlayerHitState || (currentState is PlayerGuardState guardState && guardState.IsRecoveringFromHit);

        return currentState is PlayerGuardState && DefenseRules.IsFrontAttack(transform.forward, hitDirection, guardAngle);
    }
}

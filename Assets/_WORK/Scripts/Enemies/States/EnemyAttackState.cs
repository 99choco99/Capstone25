using UnityEngine;

using SoundEffectManager;
/// <summary>AI가 선택한 공격 데이터를 소비 후 WindUp -> Active -> Recovery 순으로 실행</summary>
public class EnemyAttackState : EnemyState
{
    private EnemyAttackData nextAttack;
    private bool hasAttackContact;
    private AttackPhase phase;
    private float prevFrame;
    private float reboundEndTime;
    private bool completed;
    private Vector3 attackForward;
    private float remainingAssistDistance;

    private EnemyAttackData Attack => enemy.Combat.CurrentAttack;
    internal bool IsRebounding => phase == AttackPhase.Rebound;
    private bool HasWindUpResistance => Attack.WindUpResistanceStartFrame == 0f
        || (Attack.WindUpResistanceStartFrame > 0f && enemy.AnimationController.GetFrame(Attack.AnimationHash, out float frame) && frame >= Attack.WindUpResistanceStartFrame);

    //============ 외부에서 읽는 공격 상태 ============

    public override bool UseRootMotion => !IsRebounding;
    public bool CanStartAnimPush => phase == AttackPhase.Active;

    public override bool CanEnterHitState => IsRebounding || Attack == null
        || (phase == AttackPhase.Recovery && nextAttack == null)
        || (phase == AttackPhase.WindUp && !enemy.AIController.IsCounterAttack && !HasWindUpResistance);

    public EnemyAttackState(Enemy enemy, EnemyStateMachine stateMachine) : base(enemy, stateMachine) { }

    //============ 공격 진입과 준비 ============

#if UNITY_EDITOR
    public void PreviewForReach(EnemyAttackData attack) => EnterWith(attack);
#endif

    internal void EnterWith(EnemyAttackData attack)
    {
        nextAttack = attack;
        stateMachine.TransitionTo(this);
    }

    public override void Enter()
    {
        enemy.Motor.Stop();
        completed = false;
        EnemyAttackData attack = nextAttack;

        if (attack == null)
        {
            stateMachine.TransitionTo(stateMachine.EnemyGroundedState);
            return;
        }

        ReadyAttack(attack, true);
    }

    /// <summary>공격 준비 완료</summary>
    private void ReadyAttack(EnemyAttackData attack, bool startsPattern)
    {
        //이번 후속타에서 추가로 전진할 수 있는 거리를 정하기.
        remainingAssistDistance = 0f;
        if (hasAttackContact && attack.HasHitWindow)
        {
            attackForward = Vector3.ProjectOnPlane(enemy.transform.forward, Vector3.up).normalized;
            Vector3 enemyToPlayer = enemy.Sense.PlayerInfo.LastPosition - enemy.transform.position;
            float forwardGap = Vector3.Dot(enemyToPlayer, attackForward);
            float maxAssistDistance = attack.defaultStartDistance - attack.StartMinDistance;
            remainingAssistDistance = Mathf.Clamp(forwardGap - attack.StartMinDistance, 0f, maxAssistDistance);
        }

        //공격 정보 세팅
        nextAttack = attack.NextComboAttack;
        prevFrame = -1f;
        phase = AttackPhase.WindUp;


        //anim 재생
        float playSpeed = attack.GetPlaySpeed(0f);
        if (!enemy.AnimationController.PlayActionInSeconds(attack.AnimationHash, AnimationController.AttackTransitionDuration, playSpeed))
        {
            stateMachine.TransitionTo(stateMachine.EnemyGroundedState);
            return;
        }

        //실제 공격
        enemy.Combat.PreparePattern(attack);
        if (attack.IsRetreat)
            enemy.Motor.PrepareRetreat(attack.RetreatMotionDistance);

        ResetAttackContact();
        enemy.AIController.AttackStart(attack, startsPattern);

        if (attack.Type == AttackType.Special && SoundManager.Instance != null)
            SoundManager.Instance.Play(SfxKeys.SpecialAttackWarning, enemy.transform.position);
    }

    /// <summary>후속타 보정</summary>
    internal void AssistComboReach(ref Vector3 deltaPosition)
    {
        if (remainingAssistDistance <= 0f || phase is not (AttackPhase.WindUp or AttackPhase.Active))
            return;

        float forwardDistance = Vector3.Dot(deltaPosition, attackForward);
        float assistDistance = Mathf.Clamp(forwardDistance, 0f, remainingAssistDistance);
        deltaPosition += attackForward * assistDistance;
        remainingAssistDistance -= assistDistance;
    }

    //============ 공격 진행과 후속타 ============

    public override void Update()
    {
        if (Attack == null)
            return;

        if (IsRebounding)
        {
            if (IsReboundComplete())
            {
                completed = true;
                stateMachine.TransitionTo(stateMachine.EnemyGroundedState);
            }
            return;
        }

        // 공격 준비 구간에 마지막 목격 위치를 향해 회전
        if (phase == AttackPhase.WindUp)
        {
            EnemySenseInfo playerInfo = enemy.Sense.PlayerInfo;
            if (playerInfo.HasPlayerPosition)
                enemy.Motor.RotateToTarget(playerInfo.LastPosition);
        }
    }

    /// <summary>공격 애니메이션 속 phase별 관리</summary>
    public void UpdateAnimation()
    {
        if (IsRebounding || Attack == null
            || !enemy.AnimationController.GetProgress(Attack.AnimationHash, out float currentFrame, out float attackProgress))
            return;

        enemy.AnimationController.Animator.speed = Attack.GetPlaySpeed(attackProgress);

        float lastFrame = prevFrame;
        prevFrame = currentFrame;

        bool hasHitWindow = Attack.HasHitWindow;
        if (phase == AttackPhase.WindUp && currentFrame >= Attack.ActiveStartFrame)
            phase = hasHitWindow ? AttackPhase.Active : AttackPhase.Recovery;

        if (hasHitWindow && phase is AttackPhase.WindUp or AttackPhase.Active)
        {
            enemy.Combat.UpdateAttackHits(lastFrame, currentFrame);
            if (IsRebounding || stateMachine.CurrentState != this)
                return;
        }

        if (phase == AttackPhase.Active && currentFrame >= Attack.RecoveryStartFrame)
        {
            phase = AttackPhase.Recovery;
            enemy.Combat.CloseAttackHitWindow(true);
        }

        if (phase == AttackPhase.Recovery && !TryNextCombo(currentFrame) && currentFrame >= Attack.totalFrames)
        {
            completed = true;
            stateMachine.TransitionTo(stateMachine.EnemyGroundedState);
        }
    }

    /// <summary>후속타 시도</summary>
    private bool TryNextCombo(float currentFrame)
    {
        if (nextAttack == null || currentFrame < Attack.ComboLinkFrame)
            return false;

        EnemyAttackData comboAttack = nextAttack;
        nextAttack = null;

        if (!CanContinueCombo(comboAttack))
        {
            enemy.Motor.StopAnimPush();
            return false;
        }

        ReadyAttack(comboAttack, false);
        return true;
    }

    /// <summary>현재 모션의 접촉 조건과 후속타가 닿을 거리를 확인한다.</summary>
    private bool CanContinueCombo(EnemyAttackData comboAttack)
    {
        EnemySenseInfo playerInfo = enemy.Sense.PlayerInfo;
        if (!playerInfo.HasPlayerPosition || !playerInfo.CanSeePlayer)
            return false;

        if (Attack.RequireContactForCombo && !hasAttackContact)
            return false;

        // 타격창 없는 후속 동작은 거리와 무관하게 이어진다.
        return !comboAttack.HasHitWindow
            || playerInfo.Gap <= comboAttack.MaxDistance + CombatSettings.Current.EnemyDistanceMargin;
    }

    //============ 공격 접촉과 패링 반동 ============

    internal void ResetAttackContact() => hasAttackContact = false;

    /// <summary>공격이 상대에게 닿아 결과가 확정됐을 때</summary>
    public override void AttackAccepted(in DamageResult result)
    {
        remainingAssistDistance = 0f;
        hasAttackContact = true;

        if (Attack != null && result.IsParryRebound)
            BeginRebound(result);
    }

    internal float TargetGap => nextAttack != null && nextAttack.HasHitWindow ? nextAttack.defaultStartDistance : 0f;

    /// <summary>현재 공격을 중단하고 패링 반동 상태로 전환</summary>
    private void BeginRebound(in DamageResult result)
    {
        reboundEndTime = Time.time + Attack.ReboundHoldTime;
        nextAttack = null;
        phase = AttackPhase.Rebound;

        enemy.Combat.CloseAttackHitWindow();
        enemy.Motor.Stop();

        enemy.AnimationController.PlayActionInSeconds(AnimHash.AttackRebound, track: true);
        if (enemy.CanAct)
            enemy.Motor.StartRebound(result);
    }

    /// <summary>패링 반동 완료처리</summary>
    private bool IsReboundComplete()
    {
        if (Time.time < reboundEndTime)
            return false;
        if (enemy.AnimationController.TrackedAnimationHash != AnimHash.AttackRebound)
            return true;

        return enemy.AnimationController.GetProgress(AnimHash.AttackRebound, out float reboundProgress)
            && reboundProgress >= CombatSettings.Current.EnemyReboundExitProgress;
    }

    //============ 공격 종료 ============

    public override void Exit()
    {
        enemy.AnimationController.Animator.speed = 1f;
        ResetAttackContact();
        enemy.AIController.FinishAttack(completed);
        enemy.Combat.CancelAttack();
        nextAttack = null;
        phase = AttackPhase.WindUp;
    }
}

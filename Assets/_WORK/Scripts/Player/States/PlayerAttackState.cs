using UnityEngine;

public class PlayerAttackState : PlayerState
{
    // 적에게 패링당했을 때 반동 시간
    private float DeflectReboundDuration => CombatSettings.Current.PlayerParriedRecoveryDuration;

    private PlayerAttackData currentAttackData;
    private AttackPhase currentPhase;
    private float reboundTimer;
    private bool hasAcceptedContact;

    private bool HasAttackWithHitWindow => currentAttackData != null && currentAttackData.HasHitWindow;

    public bool IsRebounding => currentPhase == AttackPhase.Rebound;
    public override bool UseRootMotion => !IsRebounding;
    public bool CanApplyAttackPressure => currentPhase == AttackPhase.Active;
    public bool CanMaintainAttackPressure => !IsRebounding && HasAttackWithHitWindow;
    public bool CanAssistAttackReach => !IsRebounding && HasAttackWithHitWindow
        && player.AnimatorController.TryGetAttackProgress(currentAttackData.AnimationHash, out float frame, out _)
        && frame < currentAttackData.RecoveryStartFrame;
    public bool HasAttackContinuation
    {
        get
        {
            if (!HasAttackWithHitWindow)
                return false;

            // 적 AI는 준비 중인 공격과 회수 중에 입력한 다음 콤보를 위협으로 봅니다.
            if (currentPhase == AttackPhase.WindUp)
                return player.InputBuffer.ReadBufferedCommand() != ActionCommand.Guard;

            return currentPhase == AttackPhase.Recovery
                && !player.InputHandler.GuardInput
                && currentAttackData.NextComboAttack != null
                && currentAttackData.NextComboAttack.HasHitWindow
                && player.InputBuffer.ReadBufferedCommand() == ActionCommand.Attack;
        }
    }

    /// <summary>실제 타격 구간을 헛친 공격의 현재 회수 시간을 반환합니다. 피격·패링·취소는 제외합니다.</summary>
    public bool TryGetWhiffRecovery(out float elapsed, out float remaining)
    {
        elapsed = remaining = 0f;
        if (hasAcceptedContact || currentPhase != AttackPhase.Recovery
            || !HasAttackWithHitWindow
            || !player.AnimatorController.TryGetAttackProgress(currentAttackData.AnimationHash, out float frame, out _)
            || frame < currentAttackData.RecoveryStartFrame || frame >= currentAttackData.totalFrames)
            return false;

        elapsed = (frame - currentAttackData.RecoveryStartFrame) / currentAttackData.FramesPerSecond;
        remaining = (currentAttackData.totalFrames - frame) / currentAttackData.FramesPerSecond;
        return true;
    }

    public PlayerAttackState(Player player, PlayerStateMachine stateMachine) : base(player, stateMachine)
    {
    }

    public override void Enter()
    {
        player.Motor.SetMovement(Vector3.zero);
        player.AnimatorController.UpdateLocomotion(0, 0);

        currentAttackData = stateMachine.RequestedAttackData;
        stateMachine.RequestedAttackData = null;

        ExecuteAttackData();
    }

    public override void Update()
    {
        if (!IsRebounding)
        {
            //공격 취소 시도 검사
            CancelAttack();
            return;
        }

        reboundTimer += Time.deltaTime;
        player.Motor.SetMovement(Vector3.zero);

        bool reboundFinished = reboundTimer >= DeflectReboundDuration;
        if (!reboundFinished)
            return;

        // 반동이 끝났을 때 누르고 있거나 아직 유효한 가드 입력만 받습니다.
        if (player.InputHandler.GuardInput || player.InputBuffer.ReadBufferedCommand() == ActionCommand.Guard)
            stateMachine.PlayerGuardState.EnterFromRebound();
        else
            stateMachine.TransitionTo(stateMachine.PlayerGroundedState);
    }

    public void UpdateAnimation()
    {
        if (IsRebounding || currentAttackData == null
            || !player.AnimatorController.TryGetAttackProgress(currentAttackData.AnimationHash, out float currentFrame, out _))
            return;

        if (currentFrame < currentAttackData.commitFrame)
            return;

        AttackCommit(currentFrame); // 공격을 확정
        UpdatePhase(currentFrame); // 시간에 따른 페이즈 전환
        if (stateMachine.CurrentState != this)
            return;
        HandleCombatInput(currentFrame); // 현재 페이즈에 따른 유저 입력 처리
    }

    /// <summary>
    /// 공격 확정 전 공격 취소
    /// </summary>
    private void CancelAttack()
    {
        if (currentPhase != AttackPhase.WindUp || player.Combat.IsAttackCommitted)
            return;

        ActionCommand cmd = player.InputBuffer.ReadBufferedCommand();
        if (cmd != ActionCommand.Guard && cmd != ActionCommand.Dodge)
            return;

        player.InputBuffer.Clear();
        stateMachine.TransitionTo(cmd == ActionCommand.Guard
            ? stateMachine.PlayerGuardState
            : stateMachine.PlayerDodgeState);
    }

    /// <summary>
    /// Attack을 확정짓는 순간. Enemy에게 이벤트 발송, 더이상 공격 취소 불가
    /// </summary>
    private void AttackCommit(float currentFrame)
    {
        if (player.Combat.IsAttackCommitted || currentPhase != AttackPhase.WindUp)
        {
            return;
        }

        float remainingFrames = currentAttackData.ActiveStartFrame - currentFrame;
        float remainingUntilActive = Mathf.Max(0f, remainingFrames / currentAttackData.FramesPerSecond);

        player.Combat.CommitCurrentAttack(Time.time + remainingUntilActive);
    }

    /// <summary>
    /// 시간에 따라 공격 페이즈 변경
    /// </summary>
    private void UpdatePhase(float currentFrame)
    {
        if (currentPhase == AttackPhase.WindUp && currentFrame >= currentAttackData.ActiveStartFrame)
        {
            currentPhase = AttackPhase.Active;
            player.Combat.OpenAttackHitWindow();
        }
        if (currentPhase == AttackPhase.Active && currentFrame >= currentAttackData.RecoveryStartFrame)
        {
            currentPhase = AttackPhase.Recovery;
            player.Combat.EndAttack(preservePressure: CanMaintainAttackPressure);
        }
        if (currentPhase == AttackPhase.Recovery && currentFrame >= currentAttackData.totalFrames)
        {
            stateMachine.TransitionTo(stateMachine.PlayerGroundedState);
        }
    }

    /// <summary>
    /// attack중 인풋 저장 
    /// </summary>
    private void HandleCombatInput(float currentFrame)
    {
        if (currentPhase != AttackPhase.Recovery)
        {
            return;
        }

        ActionCommand cmd = player.InputBuffer.ReadBufferedCommand();
        if (player.InputHandler.GuardInput || cmd == ActionCommand.Guard)
        {
            player.Combat.PreserveAttackRecovery(currentAttackData, currentFrame);
            stateMachine.TransitionTo(stateMachine.PlayerGuardState);
            return;
        }

        if (currentFrame < currentAttackData.comboStartFrame)
        {
            return;
        }

        if (cmd == ActionCommand.Attack)
        {
            bool canDeathblow = player.TargetingSystem.GetDeathblowPlan(out DeathblowPlan opportunity);
            PlayerAttackData nextComboAttack = currentAttackData.NextComboAttack;
            // 인살도 콤보도 시작할 수 없으면 공격 입력을 소비하지 않습니다.
            if (!canDeathblow && nextComboAttack == null)
                return;

            player.InputBuffer.Clear();
            if (canDeathblow)
            {
                stateMachine.EnterDeathblow(opportunity);
                return;
            }

            currentAttackData = nextComboAttack;
            ExecuteAttackData();
        }
        else if (cmd == ActionCommand.Dodge)
        {
            player.InputBuffer.Clear();
            stateMachine.TransitionTo(stateMachine.PlayerDodgeState);
        }
    }

    /// <summary>
    /// attackData 사용, 실질적인 공격 시작
    /// </summary>
    private void ExecuteAttackData()
    {
        if (currentAttackData == null)
        {
            stateMachine.TransitionTo(stateMachine.PlayerGroundedState);
            return;
        }

        player.Motor.PrepareAttackReach(currentAttackData);
        currentPhase = AttackPhase.WindUp;
        hasAcceptedContact = false;
        player.AnimatorController.PlayAttack(currentAttackData.AnimationHash, currentAttackData.AnimationSpeed);
        player.Combat.SetCurrentAttackData(currentAttackData);
    }

    /// <summary>
    /// 공격이 상대에게 닿아 결과가 확정됐을 때
    /// </summary>
    public override void HandleAttackAccepted(in DamageResult result)
    {
        // TryResolve가 성공한 승인 결과만 전달됩니다.
        hasAcceptedContact = true;

        if (!result.IsParryRebound)
            return;

        reboundTimer = 0f;
        currentPhase = AttackPhase.Rebound;

        //판정 닫기
        player.Combat.EndAttack();
        player.Motor.StopAttackReach();
        player.Motor.SetMovement(Vector3.zero);

        player.AnimatorController.PlayReaction(AnimHash.AttackRebound);
    }

    /// <summary>
    /// WindUp 동안 공격 방향을 조절
    /// </summary>
    public void RotateDuringWindUp()
    {
        if (currentPhase != AttackPhase.WindUp)
            return;

        RotateToTargetOrMove(player.IsLockOn ? Vector3.zero : player.GetDesiredMoveDirection());
    }

    public override void Exit()
    {
        player.Motor.StopAttackReach();
        currentAttackData = null;
        currentPhase = AttackPhase.WindUp;
        reboundTimer = 0f;
        hasAcceptedContact = false;
        player.Combat.EndAttack();
    }
}

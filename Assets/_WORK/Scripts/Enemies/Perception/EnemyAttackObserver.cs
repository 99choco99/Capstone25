using UnityEngine;

[RequireComponent(typeof(EnemySense))]
public class EnemyAttackObserver : MonoBehaviour
{
    private Player player;
    private EnemySense sense;
    private EnemyData data;

    /// <summary>플레이어가 공격 중인지 여부</summary>
    public bool IsPlayerAttacking => AttackCommittedTime != float.NegativeInfinity;

    /// <summary>현재 몇 번째 공격인지 구분하는 버전 식별자</summary>
    public int CurrentAttackVersion { get; private set; }

    public float AttackCommittedTime { get; private set; } = float.NegativeInfinity;

    /// <summary>예상 타격 시간</summary>
    private float expectedHitStartTime;
    public float DefenseStartTime => expectedHitStartTime - data.guardLeadTime;

    //========================== 플레이어 연결 =========================

    private void Awake()
    {
        sense = GetComponent<EnemySense>();
        data = GetComponent<EnemyStats>().Data;
    }

    private void OnEnable()
    {
        Player.OnPlayerSpawned += BindPlayer;
        BindPlayer(Player.Instance);
    }

    private void OnDisable()
    {
        Player.OnPlayerSpawned -= BindPlayer;
        UnbindPlayer();
    }

    private void BindPlayer(Player spawnedPlayer)
    {
        if (spawnedPlayer == null || player == spawnedPlayer)
            return;

        UnbindPlayer();

        player = spawnedPlayer;
        player.Combat.AttackCommitted += HandleAttackCommitted;
        player.Combat.AttackEnded += HandleAttackEnd;
    }

    /// <summary>공격 이벤트와 감지 상태를 해제</summary>
    private void UnbindPlayer()
    {
        if (player != null && player.Combat != null)
        {
            player.Combat.AttackCommitted -= HandleAttackCommitted;
            player.Combat.AttackEnded -= HandleAttackEnd;
        }

        player = null;
        HandleAttackEnd();
    }

    //========================== 공격 시작과 종료 ======================

    /// <summary>player의 attackCommit을 듣고 실행. 방어자의 첫번째 단계</summary>
    private void HandleAttackCommitted(float expectedActiveAt)
    {
        AttackCommittedTime = Time.time;
        expectedHitStartTime = expectedActiveAt;
        CurrentAttackVersion++;
    }

    /// <summary>감지 상태와 예상 타격 시각을 초기화</summary>
    private void HandleAttackEnd()
    {
        AttackCommittedTime = float.NegativeInfinity;
        expectedHitStartTime = 0f;
    }

    //============ 공격 번호와 방어 거리 확인 ============

    internal bool IsCurrentAttack(int attackVersion) =>
        IsPlayerAttacking && CurrentAttackVersion == attackVersion && player != null;

    internal bool IsObservedPlayer(GameObject attacker) => player != null && attacker == player.gameObject;

    /// <summary>player공격이 닿을만한가?</summary>
    public bool IsAttackInRange() => IsPlayerAttacking && player != null && IsInReactionRange(player.Combat.CurrentAttack);

    /// <summary>가드를 유지할 상황인지 확인</summary>
    public bool HasContinuingAttackThreat()
    {
        if (player == null || player.StateMachine?.CurrentState is not PlayerAttackState attackState)
            return false;

        return IsInReactionRange(attackState.ContinuationAttack);
    }

    /// <summary>공격에 반응할 수 있는 거리인지 및 서로 마주보고 있는지 체크</summary>
    private bool IsInReactionRange(PlayerAttackData attack)
    {
        if (attack == null || attack.enemyReactionRange <= 0f || !sense.CanSeePlayer)
            return false;

        Vector3 playerToEnemy = transform.position - player.transform.position;
        playerToEnemy.y = 0f;

        float reactionRange = attack.enemyReactionRange;
        if (playerToEnemy.sqrMagnitude > reactionRange * reactionRange)
            return false;

        bool isEnemyFacingPlayer = DefenseRules.IsFrontAttack(transform.forward, playerToEnemy, data.guardAngle);
        if (!isEnemyFacingPlayer)
            return false;

        bool isPlayerFacingEnemy = DefenseRules.IsFrontAttack(player.transform.forward, -playerToEnemy, data.threatAngle);
        return isPlayerFacingEnemy;
    }
}

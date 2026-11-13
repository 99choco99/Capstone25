using UnityEngine;
using UniversalGraph;

/// <summary>적의 최종 사망 결과를 기존 보상·상태 전환·퀘스트·충돌 정리 순서로 처리합니다.</summary>
public sealed class EnemyDeathHandler
{
    private readonly Enemy enemy;

    public EnemyDeathHandler(Enemy enemy)
    {
        this.enemy = enemy;
    }

    /// <summary>
    /// 죽었을 때 호출되는 함수
    /// </summary>
    public void HandleDeath()
    {
        try
        {
            if (Player.Instance != null)
                Player.Instance.Stats.AddExp(enemy.Stats.ExpReward);
        }
        catch (System.Exception exception)
        {
            Debug.LogException(exception, enemy);
        }

        bool killedByDeathblow = enemy.StateMachine.CurrentState is EnemyExecuteState;
        enemy.StateMachine.EnemyDeadState.SetPlayDeathAnimation(!killedByDeathblow);
        enemy.StateMachine.TransitionTo(enemy.StateMachine.EnemyDeadState);

        QuestManager.ProcessObjectivesByEvent(
            GameManager.Instance.QuestController,
            QuestEventKeys.Kill,
            enemy.Stats.EnemyId,
            1);

        foreach (Collider col in enemy.GetComponentsInChildren<Collider>())
            col.enabled = false;
    }
}

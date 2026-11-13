using UnityEngine;
using UnityEngine.Playables;

public class BossRoomTrigger : MonoBehaviour
{
    private bool isLocked = false;
    private Player introPlayer;

    [SerializeField] private Enemy Boss;
    [SerializeField] private GameObject[] Boundaries;
    [SerializeField] private Transform playerIntroPoint;
    [SerializeField] private PlayableDirector introDirector;
    [SerializeField] private PlayableDirector victoryDirector;

    private void OnTriggerEnter(Collider other)
    {
        if (!isActiveAndEnabled || isLocked || Boss == null || Boss.IsDead || !other.TryGetComponent(out Player player)
            || player.Stats.IsDead || player.Execution.IsExecuting)
            return;

        SetRoomLocked(true);
        introPlayer = player;
        introDirector.stopped += OnIntroStopped;
        Boss.Stats.OnDeath += ClearBossRoom;

        player.InputHandler.SetInputEnabled(false);
        player.StateMachine.TransitionTo(player.StateMachine.PlayerGroundedState);
        player.Motor.SetTransform(playerIntroPoint.position, playerIntroPoint.rotation);
        introDirector.Play();
    }


    private void OnDisable()
    {
        if (Boss != null && Boss.Stats != null)
            Boss.Stats.OnDeath -= ClearBossRoom;

        if (introDirector != null)
            introDirector.stopped -= OnIntroStopped;

        Player player = introPlayer;
        introPlayer = null;
        if (player != null && player.InputHandler != null)
            player.InputHandler.SetInputEnabled(true);

        if (isLocked)
            SetRoomLocked(false);
    }


    /// <summary>
    /// 보스 연출 끝날 때
    /// </summary>
    private void OnIntroStopped(PlayableDirector director)
    {
        director.stopped -= OnIntroStopped;
        Player player = introPlayer;
        introPlayer = null;

        if (player == null)
            return;

        if (player.InputHandler != null)
            player.InputHandler.SetInputEnabled(true);

        if (!isActiveAndEnabled || player != Player.Instance || Boss == null || Boss.IsDead
            || GameManager.Instance != null && GameManager.Instance.IsChangingScene)
            return;

        Boss.Sense.enabled = true;
        Boss.Sense.Alert(player.transform.position);
    }

    /// <summary>
    /// 보스방 잠금 상태와 투명벽 활성화
    /// </summary>
    private void SetRoomLocked(bool locked)
    {
        isLocked = locked;
        if (Boundaries == null || Boundaries.Length == 0)
        {
            Debug.LogError("설정된 블록이 없음");
            return;
        }
        foreach (var boundary in Boundaries)
        {
            if (boundary != null)
                boundary.SetActive(isLocked);
        }
    }

    /// <summary>
    /// 보스룸 세팅 초기화
    /// </summary>
    private void ClearBossRoom()
    {
        if (!isActiveAndEnabled || !isLocked)
            return;

        Boss.Stats.OnDeath -= ClearBossRoom;
        SetRoomLocked(false);
        victoryDirector.Play();
    }
}

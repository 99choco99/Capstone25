using System.Collections;
using TMPro;
using UnityEngine;
using UniversalGraph;

public class NPC : MonoBehaviour, IInteractable
{
    [SerializeField] private QuestContainer questContainer;
    [SerializeField] private DialogueEntryPoint acceptEntryPoint;
    [SerializeField] private DialogueEntryPoint InprogressEntryPoint;
    [SerializeField] private DialogueEntryPoint reportEntryPoint;
    [SerializeField] private int reportTargetId = 1;
    [SerializeField, Min(0.01f)] private float rotationDuration = 1f; // 회전 시간

    [SerializeField] TextMeshProUGUI NPCName;

    public string InteractionPrompt => NPCName.text;

    //============ 초기화 ============

    private void Start()
    {
        NPCName.text = transform.name;
    }

    //============ 상호작용과 대화 준비 ============

    public virtual void Interact(GameObject interactor)
    {
        DialogueManager dialogueManager = DialogueManager.Instance;
        if (dialogueManager.IsConversationActive || questContainer == null)
            return;

        if (!TryPrepareQuestDialogue(out DialogueEntryPoint entryPoint))
            return;

        if (entryPoint.Container != null
            && dialogueManager.StartConversation(
                entryPoint, new DialogueExecutionContext(gameObject, interactor, GameManager.Instance.QuestController)))
        {
            StartCoroutine(LookAtPlayer(interactor.transform));
        }
    }

    private bool TryPrepareQuestDialogue(out DialogueEntryPoint entryPoint)
    {
        GameManager.Instance.QuestController.QuestProgress.TryGetValue(
            questContainer.QuestId,
            out QuestProgress progress);
        QuestState state = progress?.state ?? QuestState.NotStarted;
        entryPoint = default;

        switch (state)
        {
            case QuestState.NotStarted:
                entryPoint = acceptEntryPoint;
                break;
            case QuestState.InProgress:
                entryPoint = InprogressEntryPoint;
                break;
            case QuestState.CanComplete:
                QuestManager.ProcessObjectivesByEvent(
                    GameManager.Instance.QuestController,
                    QuestEventKeys.Report,
                    reportTargetId,
                    1);
                entryPoint = reportEntryPoint;
                break;
            default:
                return false;
        }

        return true;
    }

    //============ 플레이어 바라보기 ============

    /// <summary>NPC가 player를 바라봄</summary>
    IEnumerator LookAtPlayer(Transform target)
    {
        Vector3 dir = target.position - transform.position;     // NPC가 바라볼 방향
        dir.y = 0;
        Quaternion Targetrot = Quaternion.LookRotation(dir);   // NPC가 바라볼 회전
        float ElapsedTime = 0f; // 경과된 시간

        while (ElapsedTime < rotationDuration)
        {
            float time = ElapsedTime / rotationDuration;  // 회전 보간 비율
            transform.rotation = Quaternion.Slerp(transform.rotation, Targetrot, time);
            ElapsedTime += Time.deltaTime;
            yield return null;
        }

        transform.rotation = Targetrot;
    }
}

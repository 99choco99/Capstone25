using System;
using System.Text;
using TMPro;
using UnityEngine;
using UniversalGraph;

/// <summary>퀘스트의 진행도를 표시하는 UI</summary>
public class QuestUI : MonoBehaviour
{
    [SerializeField] private QuestContainer questContainer;
    [SerializeField] private GameObject content;

    [SerializeField] private TextMeshProUGUI questName;
    [SerializeField] private TextMeshProUGUI objectives;
    [SerializeField] private TextMeshProUGUI questState;

    private QuestController controller;
    private readonly StringBuilder text = new();

    //============ 초기화와 갱신 ============

    private void Start()
    {
        controller = GameManager.Instance.QuestController;

        questName.text = questContainer.questName;
        controller.ProgressChanged += RefreshQuest;

        RefreshQuest();
    }

    private void OnDestroy()
    {
        if (controller != null)
            controller.ProgressChanged -= RefreshQuest;
    }

    //============ 퀘스트 표시 ============

    /// <summary>퀘스트 진행도 갱신</summary>
    private void RefreshQuest()
    {
        controller.QuestProgress.TryGetValue(questContainer.QuestId, out QuestProgress progress);
        QuestState state = progress?.state ?? QuestState.NotStarted;
        bool show = state == QuestState.InProgress || state == QuestState.CanComplete;
        content.SetActive(show);
        if (!show)
            return;

        questState.text = state == QuestState.CanComplete ? "완료 보고 가능" : "진행 중";

        RefreshObjectives();
    }

    //============ 목표 목록 표시 ============

    private void RefreshObjectives()
    {
        text.Clear();

        foreach (QuestObjectiveInfo objective in QuestManager.GetJournalObjectives(controller, questContainer.QuestId))
        {
            text.Append(objective.IsCompleted ? "<color=#91D890>[V] " : "[ ] ")
                .Append(objective.Description).Append("  ")
                .Append(objective.CurrentAmount).Append('/').Append(objective.RequiredAmount);
            if (objective.IsCompleted)
                text.Append("</color>");
            text.AppendLine();
        }

        string currentText = objectives.text;
        if (currentText == null || !text.Equals(currentText.AsSpan()))
            objectives.text = text.ToString();
    }
}

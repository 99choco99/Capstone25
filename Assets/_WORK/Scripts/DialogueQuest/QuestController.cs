using System;
using System.Collections.Generic;
using UnityEngine;
using UniversalGraph;

/// <summary>퀘스트 그래프 및 진행 기록 관리</summary>
[DefaultExecutionOrder(-100)]
public sealed class QuestController : MonoBehaviour, IQuestController
{
    [SerializeField] private List<QuestContainer> questContainers = new();

    public IDictionary<int, QuestProgress> QuestProgress { get; } = new Dictionary<int, QuestProgress>();

    /// <summary>퀘스트 진행 변경이나 초기화 시 UI 갱신 알림</summary>
    public event Action ProgressChanged;

    private void Awake()
    {
        // 다른 컴포넌트에서 퀘스트를 사용하기 전에 그래프 등록
        QuestManager.Initialize(questContainers);
    }

    /// <summary>퀘스트 진행 변경을 UI에 알림</summary>
    public void OnQuestProgressChanged(QuestContainer container, QuestProgress progress)
    {
        ProgressChanged?.Invoke();
    }

    /// <summary>새 게임 시작 시 퀘스트 진행 기록 초기화 및 UI 갱신</summary>
    public void ClearProgress()
    {
        QuestProgress.Clear();
        ProgressChanged?.Invoke();
    }
}

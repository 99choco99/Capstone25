using System;
using System.Collections.Generic;
using UnityEngine;
using UniversalGraph;

/// <summary>퀘스트 그래프와 진행 기록을 보관하고, 패키지의 변경 알림을 게임 UI에 전달합니다.</summary>
[DefaultExecutionOrder(-100)]
public sealed class QuestController : MonoBehaviour, IQuestController
{
    [SerializeField] private List<QuestContainer> questContainers = new();

    public IDictionary<int, QuestProgress> QuestProgress { get; } = new Dictionary<int, QuestProgress>();

    /// <summary>진행 상태·목표 수량 변경 또는 전체 기록 초기화 후 UI를 갱신하도록 알립니다.</summary>
    public event Action ProgressChanged;

    private void Awake()
    {
        // 다른 컴포넌트가 퀘스트 API를 사용하기 전에 기존 그래프 목록을 등록합니다.
        QuestManager.Initialize(questContainers);
    }

    /// <summary>패키지가 수락·목표 진행·보고·초기화 등을 처리한 뒤 호출하는 연결 지점입니다.</summary>
    public void OnQuestProgressChanged(QuestContainer container, QuestProgress progress)
    {
        ProgressChanged?.Invoke();
    }

    /// <summary>새 게임의 진행 기록을 비우고, 이전 퀘스트 표시도 함께 갱신합니다.</summary>
    public void ClearProgress()
    {
        QuestProgress.Clear();
        ProgressChanged?.Invoke();
    }
}

using System;
using UnityEngine;
using UniversalGraph;

/// <summary>대화 , 퀘스트 그래프를 게임 기능에 연결</summary>
public static class GameActions
{
    /// <summary>씬 전환</summary>
    [DialogueAction("SceneChagne")]
    public static void ChangeScene(string sceneName)
    {
        ChangeSceneAsync(sceneName);
    }

    /// <summary>씬 이동을 비동기로 진행</summary>
    private static async void ChangeSceneAsync(string sceneName)
    {
        try
        {
            await GameManager.Instance.LoadScene(sceneName);
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
        }
    }

    /// <summary>경험치 지급</summary>
    [QuestAction("AddExp", Owner = QuestMethodOwner.Global)]
    public static void GiveQuestExp(int amount)
    {
        Player.Instance.Stats.AddExp(amount);
    }
}

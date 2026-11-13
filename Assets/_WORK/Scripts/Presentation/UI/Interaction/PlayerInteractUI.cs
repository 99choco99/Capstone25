using UnityEngine;

using TMPro;

public class PlayerInteractUI : MonoBehaviour
{
    private PlayerInteraction playerInteraction; // 플레이어의 interact 참조

    [SerializeField] private GameObject uiContainer;     //전체 UI
    [SerializeField] private TextMeshProUGUI promptText; // 씬에 미리 배치한 안내 문구

    private void Awake()
    {
        Player.OnPlayerSpawned += BindPlayer;

        uiContainer.SetActive(false);

        if (Player.Instance != null)
            BindPlayer(Player.Instance);
    }

    private void OnDestroy()
    {
        Player.OnPlayerSpawned -= BindPlayer;
        Unsubscribe();
    }

    public void BindPlayer(Player spawnedPlayer)
    {
        Unsubscribe();

        playerInteraction = spawnedPlayer.Interaction;
        playerInteraction.OnSelectionChanged += RefreshPrompt;

        RefreshPrompt(playerInteraction.CurrentSelection);
    }

    private void Unsubscribe()
    {
        if (playerInteraction == null)
            return;

        playerInteraction.OnSelectionChanged -= RefreshPrompt;
    }

    /// <summary>
    /// 상호작용 안내 갱신
    /// </summary>
    void RefreshPrompt(IInteractable newSelection)
    {
        uiContainer.SetActive(newSelection != null);
        if (newSelection != null)
            promptText.text = newSelection.InteractionPrompt;
    }
}

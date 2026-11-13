using System;
using UnityEngine;

public class RestPoint : MonoBehaviour, IInteractable
{
    [Tooltip("상호작용 안내에 표시할 문구")]
    [SerializeField] private string interactionPrompt = "휴식";

    public string InteractionPrompt => interactionPrompt;

    public async void Interact(GameObject interactor)
    {
        if (interactor == null || !interactor.TryGetComponent(out Player player)
            || player.StateMachine.CurrentState is not PlayerGroundedState)
            return;

        if (GameManager.Instance == null || GameManager.Instance.IsChangingScene)
            return;
        try
        {
            await GameManager.Instance.Respawn();
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
        }
    }
}

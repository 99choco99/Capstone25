using UnityEngine;
using System;

public class DeathUI : MonoBehaviour
{
    [SerializeField] private CanvasGroup canvasGroup;
    [SerializeField] private Animator animator;

    private static readonly int hiddenState = Animator.StringToHash("Base Layer.Hidden");
    private static readonly int deathState = Animator.StringToHash("Base Layer.Death");
    private Action onCompleted;

    private void Awake() => ResetEffect();

    /// <summary>
    /// 이펙트 초기화
    /// </summary>
    public void ResetEffect()
    {
        onCompleted = null;
        animator.enabled = true;
        animator.Play(hiddenState, 0, 0f);
        animator.Update(0f);
        HideEffect();
    }

    /// <summary>
    /// 이펙트 숨기기
    /// </summary>
    private void HideEffect()
    {
        animator.enabled = false;
        canvasGroup.alpha = 0f;
    }

    /// <summary>
    /// 이펙트 재생
    /// </summary>
    public void PlayDeathEffect(Action onCompleted)
    {
        this.onCompleted = onCompleted;
        animator.enabled = true;
        animator.Play(deathState, 0, 0f);
        animator.Update(0f);
    }

    public void CancelDeathEffect()
    {
        if (onCompleted == null)
            return;

        onCompleted = null;
        HideEffect();
    }

    /// <summary>Animation Event</summary>
    public void OnDeathEffectCompleted()
    {
        Action completed = onCompleted;
        onCompleted = null;
        completed?.Invoke();
    }
}

using System.Collections;
using UnityEngine;

public class SceneWelcomeUI : MonoBehaviour
{
    [SerializeField] private CanvasGroup fadeOverlay;
    [SerializeField] private CanvasGroup caption;
    [SerializeField, Min(0.01f)] private float revealDuration = 0.45f;
    [SerializeField, Min(0f)] private float captionHoldDuration = 3f;
    [SerializeField, Min(0.01f)] private float captionFadeDuration = 0.8f;

    private IEnumerator Start()
    {
        fadeOverlay.alpha = 1f;
        caption.alpha = 0f;

        yield return null;
        yield return Fade(fadeOverlay, 1f, 0f, revealDuration);
        fadeOverlay.gameObject.SetActive(false);
        yield return Fade(caption, 0f, 1f, revealDuration);
        yield return new WaitForSecondsRealtime(captionHoldDuration);
        yield return Fade(caption, 1f, 0f, captionFadeDuration);
        caption.gameObject.SetActive(false);
    }

    private IEnumerator Fade(CanvasGroup group, float from, float to, float duration)
    {
        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.SmoothStep(0f, 1f, elapsed / duration);
            group.alpha = Mathf.Lerp(from, to, t);
            yield return null;
        }

        group.alpha = to;
    }
}

using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class LoadingScene : MonoBehaviour
{
    [SerializeField] Slider slider;
    [SerializeField] private TextMeshProUGUI sceneLabel;
    [SerializeField] private TextMeshProUGUI hintLabel;
    [SerializeField] private TextMeshProUGUI progressLabel;

    public void Init(string sceneName)
    {
        // 씬별 제목과 안내문을 함께 지정
        switch (sceneName)
        {
            case SceneName.Login:
                sceneLabel.text = "타이틀";
                hintLabel.text = "이어하기로 저장한 성장 기록을 이어갈 수 있습니다.";
                break;
            case SceneName.Combat:
                sceneLabel.text = "무너진 회랑";
                hintLabel.text = "주변을 살피며 전진하세요. 완료한 의뢰는 길잡이에게 보고할 수 있습니다.";
                break;
            default:
                sceneLabel.text = "고요한 행랑";
                hintLabel.text = "길잡이에게 다가가 F로 대화하세요. P는 능력치, O는 설정입니다.";
                break;
        }
        SetProgress(0f);
    }

    /// <summary>
    /// 로딩완료시 조금 남겨뒀다가 실행하는 함수
    /// </summary>
    public async Awaitable PlayCompletion()
    {
        const float fillDuration = 1.45f;
        float timer = 0f;
        while (timer < fillDuration)
        {
            await Awaitable.NextFrameAsync();
            timer += Time.unscaledDeltaTime;
            SetProgress(Mathf.Lerp(0.9f, 1f, timer / fillDuration));
        }
    }

    /// <summary>
    /// 진행도 실제 반영
    /// </summary>
    public void SetProgress(float progress)
    {
        slider.normalizedValue = progress;
        progressLabel.text = $"{Mathf.RoundToInt(slider.normalizedValue * 100f)}%";
    }
}

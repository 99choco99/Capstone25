using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;


public class DialogueChoiceUI : MonoBehaviour
{
    [SerializeField] private TextMeshProUGUI promptText;
    [SerializeField] private Button button;

    /// <summary>선택지 문구와 클릭 처리를 연결한 뒤 표시</summary>
    public void Show(string text, UnityAction action)
    {
        promptText.text = text;
        button.onClick.RemoveAllListeners();
        button.onClick.AddListener(action);
        gameObject.SetActive(true);
    }

    /// <summary>
    /// 이전 선택 처리를 해제하고 숨기기
    /// </summary>
    public void Hide()
    {
        button.onClick.RemoveAllListeners();
        gameObject.SetActive(false);
    }
}

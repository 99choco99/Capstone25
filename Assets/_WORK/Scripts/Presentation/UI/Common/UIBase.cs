using UnityEngine;

public abstract class UIBase : MonoBehaviour
{
    [Header("UI Settings")]
    public UIPanelType panelType;
    public bool IsOpen { get; private set; }

    /// <summary>첫 초기화 작업 </summary>
    public virtual void Initialize() { }

    /// <summary>플레이어가 생성될 때 참조와 이벤트 연결</summary>
    public virtual void BindPlayer(Player player) { }

    /// <summary>UI 닫기 요청 처리. 실행 취소가 필요한 경우 재정의</summary>
    public virtual void RequestClose()
    {
        UIPanelManager.Instance.CloseUI(panelType);
    }

    public virtual void Open()
    {
        gameObject.SetActive(true);
        IsOpen = true;
    }

    public virtual void Close()
    {
        gameObject.SetActive(false);
        IsOpen = false;
    }
}

using System;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

public class GameMenuUI : UIBase
{
    [SerializeField] private CanvasGroup menuGroup;
    private bool isLeaving;
    private UIPanelManager manager;

    public override void Initialize()
    {
        manager = UIPanelManager.Instance;
        manager.PanelsChanged += RefreshButton;
    }

    private void OnDestroy()
    {
        if (manager != null)
            manager.PanelsChanged -= RefreshButton;
    }

    /// <summary>
    /// 버튼 상태 refresh
    /// </summary>
    private void RefreshButton()
    {
        menuGroup.interactable = IsOpen && !isLeaving && !manager.IsUIOpen(UIPanelType.Setting) && !manager.IsUIOpen(UIPanelType.Profile);
    }

    /// <summary>
    /// 세팅 열기
    /// </summary>
    public void OnSettingsButtonClick()
    {
        if (isLeaving)
            return;
        manager.OpenUI(UIPanelType.Setting);
    }

    /// <summary>
    /// 타이틀로 돌아가기
    /// </summary>
    public async void OnReturnToTitleButtonClick()
    {
        if (isLeaving)
            return;
        isLeaving = true;
        menuGroup.interactable = false;
        try
        {
            await GameManager.Instance.ReturnToTitle();
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
        }
        finally
        {
            isLeaving = false;
            RefreshButton();
        }
    }

    /// <summary>
    /// 게임종료
    /// </summary>
    public void OnQuitButtonClick()
    {
        if (isLeaving)
            return;
        Application.Quit();
#if UNITY_EDITOR
        EditorApplication.isPlaying = false;
#endif
    }
}

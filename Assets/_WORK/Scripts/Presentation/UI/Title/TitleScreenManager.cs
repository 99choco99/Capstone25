using System;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
#if UNITY_EDITOR
using UnityEditor;
#endif

public class TitleScreenManager : MonoBehaviour
{
    [SerializeField] Button ContinueButton;

    [SerializeField] CanvasGroup MenuGroup;

    [SerializeField] GameObject ErrorPopupObj;
    [SerializeField] TextMeshProUGUI StatusText;

    [SerializeField] GameObject NewGamePopupObj;

    private bool isStarting;
    private UIPanelManager uiManager;

    private void Start()
    {
        uiManager = UIPanelManager.Instance;
        uiManager.PanelsChanged += RefreshMenu;
        RefreshMenu();
        ShowCursor();
    }

    private void OnDestroy()
    {
        if (uiManager != null)
        {
            uiManager.PanelsChanged -= RefreshMenu;
        }
    }

    private void Update()
    {
        if (isStarting)
            return;

        bool optionsOpen = uiManager.IsUIOpen(UIPanelType.Setting);

        Keyboard keyboard = Keyboard.current;
        if (keyboard == null)
            return;

        if (keyboard.escapeKey.wasPressedThisFrame)
        {
            if (NewGamePopupObj.activeSelf)
                OnCancelNewGameClick();
            else if (ErrorPopupObj.activeSelf)
                OnCloseErrorButtonClick();
            else if (optionsOpen)
                OnCloseOptionsButtonClick();
        }
        else if (keyboard.oKey.wasPressedThisFrame)
        {
            if (optionsOpen)
                OnCloseOptionsButtonClick();
            else if (MenuGroup.interactable)
                OnOptionsButtonClick();
        }
    }

    private void OnApplicationFocus(bool focused)
    {
        if (focused && !isStarting)
            RefreshMenu();
    }

    //================ 타이틀 버튼들 ===============================

    /// <summary>기존 기록이 있으면 초기화 경고를 표시하고 없으면 바로 새 게임을 시작</summary>
    public void OnStartButtonClick()
    {
        if (!MenuGroup.interactable)
            return;

        if (DataManager.Instance.HasLocalSave)
        {
            NewGamePopupObj.SetActive(true);
            RefreshMenu();
            return;
        }

        BeginGame(true);
    }

    /// <summary>
    /// 새 게임 시작
    /// </summary>
    public void OnConfirmNewGameClick()
    {
        if (!NewGamePopupObj.activeSelf || isStarting)
            return;
        BeginGame(true);
    }

    /// <summary>
    /// 새 게임 취소 버튼
    /// </summary>
    public void OnCancelNewGameClick()
    {
        if (isStarting)
            return;
        NewGamePopupObj.SetActive(false);
        RefreshMenu();
    }

    public void OnContinueButtonClick()
    {
        if (!MenuGroup.interactable || !ContinueButton.interactable)
            return;
        BeginGame(false);
    }

    public void OnOptionsButtonClick()
    {
        if (!MenuGroup.interactable)
            return;
        uiManager.OpenUI(UIPanelType.Setting);
        ShowCursor();
    }

    public void OnCloseOptionsButtonClick()
    {
        if (isStarting)
            return;
        uiManager.CloseUI(UIPanelType.Setting);

        ShowCursor();
    }

    public void OnQuitButtonClick()
    {
        if (!MenuGroup.interactable)
            return;
        Application.Quit();
#if UNITY_EDITOR
        EditorApplication.isPlaying = false;
#endif
    }
    
    /// <summary>
    /// 팝업 닫기 버튼
    /// </summary>
    public void OnCloseErrorButtonClick()
    {
        if (isStarting)
            return;
        ErrorPopupObj.SetActive(false);
        RefreshMenu();
    }

    //======================= 타이틀 기능들 ===========================

    /// <summary>
    /// 게임 시작.
    /// </summary>
    private async void BeginGame(bool newGame)
    {
        isStarting = true;
        NewGamePopupObj.SetActive(false);
        uiManager.CloseUI(UIPanelType.Setting);
        try
        {
            if (newGame)
                await GameManager.Instance.StartNewGame();
            else
                await GameManager.Instance.ContinueGame();
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            isStarting = false;
            ShowError($"게임 시작 실패: {exception.Message}");
            RefreshMenu();
            ShowCursor();
        }
    }


    /// <summary>
    /// 타이틀 버튼들 상태 Refresh
    /// </summary>
    private void RefreshMenu()
    {
        bool hasSavedGame = DataManager.Instance.HasSavedGame;
        ContinueButton.interactable = !isStarting && hasSavedGame;

        bool optionsOpen = uiManager != null && uiManager.IsUIOpen(UIPanelType.Setting);
        // 시작 중 차단은 여기서 반영하고, 메뉴 버튼은 interactable을 확인합니다.
        bool menuAvailable = !isStarting && !optionsOpen && !NewGamePopupObj.activeSelf && !ErrorPopupObj.activeSelf;

        MenuGroup.interactable = menuAvailable;
        MenuGroup.blocksRaycasts = menuAvailable;
    }

    /// <summary>
    /// 커서 보이기
    /// </summary>
    private static void ShowCursor()
    {
        Cursor.visible = true;
        Cursor.lockState = CursorLockMode.None;
    }

    /// <summary>
    /// 메세지 표시
    /// </summary>
    void ShowError(string message)
    {
        StatusText.text = message;
        ErrorPopupObj.SetActive(true);
    }
}

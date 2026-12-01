using UnityEngine;
using System;
using System.Collections.Generic;
using UnityEngine.SceneManagement;

public enum UIPanelType
{
    Profile = 0,
    Setting = 1,
    Dialogue = 2,
    GameMenu = 3
}

public class UIPanelManager : MonoBehaviour
{
    public static UIPanelManager Instance { get; private set; }

    [Header("패널 UI")]
    [SerializeField] private List<UIBase> uiPanels;

    private Dictionary<UIPanelType, UIBase> panelDictionary;
    [SerializeField] private List<UIPanelType> currentOpenUI = new();
    public event Action PanelsChanged;

    private PlayerInputHandler currentInput;


    //============ 초기화와 정리 ============

    private void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
            DontDestroyOnLoad(gameObject);
        }
        else
        {
            Destroy(gameObject);
            return;
        }

        // 딕셔너리에 UI 패널들을 등록
        panelDictionary = new Dictionary<UIPanelType, UIBase>();

        foreach (var panel in uiPanels)
        {
            if (panelDictionary.TryAdd(panel.panelType, panel))
            {
                panel.Initialize();
                panel.Close();
            }
            else
            {
                Debug.LogWarning($"[UIPanelManager] 중복된 패널 타입이 있습니다: {panel.panelType}");
            }
        }
    }

    private void Start()
    {
        Player.OnPlayerSpawned += BindPlayer;
        if (Player.Instance != null)
            BindPlayer(Player.Instance);
    }

    private void OnDestroy()
    {
        Player.OnPlayerSpawned -= BindPlayer;
        UnsubscribeInputEvents();
    }

    //============ 플레이어 연결과 해제 ============

    /// <summary>
    /// player정보 와 각 UI들을 연결
    /// </summary>
    private void BindPlayer(Player player)
    {
        UnsubscribeInputEvents();

        currentInput = player.InputHandler;

        CloseAllPanels();
        foreach (var panel in panelDictionary.Values)
        {
            panel.BindPlayer(player);
        }

        currentInput.OnProfilePressed += OnProfileInput;
        currentInput.OnSettingPressed += OnSettingInput;
        currentInput.OnEscapePressed += OnEscapeInput;

        UpdateCursorState();
    }

    /// <summary>
    /// 구독해제 및 cursor 상태 변경
    /// </summary>
    public void ClearPlayerUI()
    {
        CloseAllPanels();
        UnsubscribeInputEvents();
        currentInput = null;

        PanelsChanged?.Invoke();
        Cursor.visible = true;
        Cursor.lockState = CursorLockMode.None;
    }

    private void UnsubscribeInputEvents()
    {
        if (currentInput == null)
            return;

        currentInput.OnProfilePressed -= OnProfileInput;
        currentInput.OnSettingPressed -= OnSettingInput;
        currentInput.OnEscapePressed -= OnEscapeInput;
    }

    //============ 패널 열기와 닫기 ============

    /// <summary>
    /// UI를 열고 닫을 때 사용하는 통로
    /// </summary>
    public void ToggleUI(UIPanelType type)
    {
        if (IsUIOpen(type))
            CloseUI(type);
        else
            OpenUI(type);
    }

    public void OpenUI(UIPanelType type)
    {
        if (panelDictionary.TryGetValue(type, out UIBase panel))
        {
            panel.Open();
            panel.transform.SetAsLastSibling();
            currentOpenUI.Remove(type);
            currentOpenUI.Add(type);
        }
        UpdateCursorState();
    }

    public void CloseUI(UIPanelType type)
    {
        if (panelDictionary.TryGetValue(type, out UIBase panel))
        {
            panel.Close();
            currentOpenUI.Remove(type);
        }

        UpdateCursorState();
    }

    /// <summary>
    /// 모든 패널 닫기 
    /// </summary>
    private void CloseAllPanels()
    {
        foreach (var type in currentOpenUI)
        {
            panelDictionary[type].Close();
        }

        currentOpenUI.Clear();
    }

    /// <summary>
    /// 해당 tpye의 UI가  열려있는지
    /// </summary>
    public bool IsUIOpen(UIPanelType type)
    {
        return currentOpenUI.Contains(type);
    }

    //============ UI 입력 처리 ============

    private void OnProfileInput() => ToggleUI(UIPanelType.Profile);

    private void OnSettingInput() => ToggleUI(UIPanelType.Setting);

    private void OnEscapeInput()
    {
        string sceneName = SceneManager.GetActiveScene().name;
        if (sceneName == SceneName.Login || sceneName == SceneName.Loading
            || GameManager.Instance != null && GameManager.Instance.IsChangingScene)
            return;

        if (currentOpenUI.Count == 0)
        {
            OpenUI(UIPanelType.GameMenu);
            return;
        }

        UIBase panel = panelDictionary[currentOpenUI[^1]];
        panel.RequestClose();
    }

    //============ 커서와 입력 모드 변환 ============

    /// <summary>
    /// 커서 상태 변환
    /// </summary>
    private void UpdateCursorState()
    {
        if (currentInput != null)
        {
            bool shouldShowCursor = currentOpenUI.Count > 0;

            Cursor.visible = shouldShowCursor;
            Cursor.lockState = shouldShowCursor ? CursorLockMode.Confined : CursorLockMode.Locked;

            if (shouldShowCursor)
                currentInput.SwitchToUIMode();
            else
                currentInput.SwitchToGameplayMode();
        }
        PanelsChanged?.Invoke();
    }
}

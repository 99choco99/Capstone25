using System;
using UnityEngine;
using UnityEngine.SceneManagement;
using UniversalGraph;

/// <summary>게임 시작, 씬 이동, 로컬 저장을 담당</summary>
public class GameManager : MonoBehaviour
{
    public static GameManager Instance { get; private set; }

    [SerializeField] private QuestController questController;
    [SerializeField] private QuestContainer combatQuest;
    public QuestController QuestController => questController;

    [SerializeField] private GameObject playerPrefab;
    [SerializeField] private DeathUI deathUI;

    private bool isGameStarted;
    public bool IsChangingScene { get; private set; }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);

        DialogueManager.Instance.CombineAdjacentLineAndChoice = true;

        PlayerSpawner.Init(playerPrefab);
    }

    /// <summary>모든 Awake가 끝난 뒤 타이틀로 이동</summary>
    private void Start()
    {
        if (Instance == this && SceneManager.GetActiveScene().name == SceneName.Init)
            SceneManager.LoadScene(SceneName.Login);
    }

    private void Update()
    {
        if (Instance == this)
            DialogueManager.Instance.Tick(Time.deltaTime, Time.unscaledDeltaTime);
    }

    //====================== 게임 시작 및 불러오기 ===========================


    /// <summary>이어하기</summary>
    public async Awaitable ContinueGame()
    {
        ValidateSceneChange(SceneName.Main);
        DataManager.Instance.LoadSavedGame();
        await StartGame();
    }

    /// <summary>새로하기</summary>
    public async Awaitable StartNewGame()
    {
        ValidateSceneChange(SceneName.Main);
        if (questController == null)
            throw new InvalidOperationException("새 게임을 시작할 QuestController가 연결되지 않았습니다.");

        DataManager.Instance.ResetLocalData();
        questController.ClearProgress();
        await StartGame();
    }

    /// <summary>게임 시작.</summary>
    private async Awaitable StartGame()
    {
        isGameStarted = false;
        await LoadScene(SceneName.Main);
        isGameStarted = true;
        SaveGame();
    }

    internal void ShowDeathScreen(Player player)
    {
        if (deathUI != null && !IsChangingScene && player == Player.Instance)
            deathUI.PlayDeathEffect(Retry);
    }

    /// <summary>사망 연출이 끝나면 전투 퀘스트를 초기화하고 Main에서 다시 시작</summary>
    private async void Retry()
    {
        Player player = Player.Instance;
        if (IsChangingScene || player == null || !player.Stats.IsDead)
            return;

        try
        {
            ValidateSceneChange(SceneName.Main);
            QuestManager.ResetQuest(QuestController, combatQuest.QuestId);
            await LoadScene(SceneName.Main);
        }
        catch (Exception exception)
        {
            Debug.LogException(exception, this);
        }
    }

    /// <summary>휴식 시 현재 게임 씬을 다시 불러와 플레이어와 적을 재배치</summary>
    public Awaitable Respawn()
    {
        return LoadScene(SceneManager.GetActiveScene().name);
    }

    /// <summary>타이틀로 돌아가기</summary>
    public async Awaitable ReturnToTitle()
    {
        ValidateSceneChange(SceneName.Login);
        IsChangingScene = true;
        try
        {
            if (isGameStarted && !SaveGame())
                throw new InvalidOperationException("진행 기록을 저장하지 못해 타이틀 이동을 취소했습니다.");

            DialogueManager.Instance.CancelConversation();
            UIPanelManager.Instance.ClearPlayerUI();
            isGameStarted = false;
            await ChangeGameScene(SceneName.Login);
        }
        finally
        {
            IsChangingScene = false;
        }
    }

    //====================== 씬 전환  ===========================

    /// <summary>씬 전환시 사용하는 함수</summary>
    public async Awaitable LoadScene(string sceneName)
    {
        ValidateSceneChange(sceneName);

        if (sceneName != SceneName.Main && sceneName != SceneName.Combat)
            throw new ArgumentException($"플레이어를 생성할 수 있는 게임 씬이 아닙니다: {sceneName}", nameof(sceneName));

        IsChangingScene = true;
        try
        {
            if (isGameStarted)
                DataManager.Instance.CapturePlayerData();

            await ChangeGameScene(sceneName);

            DialogueManager.Instance.CancelConversation();

            Player player = PlayerSpawner.Instance.SpawnPlayer(DataManager.Instance.PlayerData);
            if (deathUI != null)
                deathUI.ResetEffect();
            player.Stats.RestoreHealth(player.Stats.MaxHp);
        }
        finally
        {
            IsChangingScene = false;
        }

        SaveGame();
    }

    /// <summary>
    /// 로딩 화면을 거쳐 실제 씬을 교체
    /// </summary>
    private async Awaitable ChangeGameScene(string sceneName)
    {
        if (deathUI != null)
            deathUI.CancelDeathEffect();

        await SceneManager.LoadSceneAsync(SceneName.Loading);

        LoadingScene loadingScene = FindFirstObjectByType<LoadingScene>();
        if (loadingScene == null)
            throw new InvalidOperationException("로딩 씬에 LoadingScene UI가 없습니다.");

        loadingScene.Init(sceneName);

        AsyncOperation op = SceneManager.LoadSceneAsync(sceneName);
        op.allowSceneActivation = false;
        try
        {
            while (op.progress < 0.9f)
            {
                loadingScene.SetProgress(op.progress);
                await Awaitable.NextFrameAsync();
            }

            await loadingScene.PlayCompletion();
        }
        finally
        {
            op.allowSceneActivation = true;
        }

        await op;
    }

    //====================== 데이터 검증 ===========================

    /// <summary>
    /// 씬 변환 가능한지 검증
    /// </summary>
    private void ValidateSceneChange(string sceneName)
    {
        if (IsChangingScene)
            throw new InvalidOperationException("이미 씬을 이동 중입니다.");
        if (!Application.CanStreamedLevelBeLoaded(sceneName))
            throw new ArgumentException($"빌드 목록에 없는 씬입니다: {sceneName}", nameof(sceneName));
    }


    //====================== 데이터 저장 ===========================

    /// <summary>현재 플레이어의 성장 기록을 저장</summary>
    public bool SaveGame()
    {
        if (!isGameStarted)
            return false;

        try
        {
            DataManager.Instance.CapturePlayerData();
            DataManager.Instance.SaveData();
            return true;
        }
        catch (Exception exception)
        {
            Debug.LogError($"로컬 저장 실패: {exception.Message}");
            return false;
        }
    }

    private void OnApplicationPause(bool paused)
    {
        if (paused)
            SaveGame();
    }

    private void OnApplicationQuit()
    {
        SaveGame();
    }

    private void OnDestroy()
    {
        if (Instance != this)
            return;

        if (deathUI != null)
            deathUI.CancelDeathEffect();
        Instance = null;
    }
}

using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class PlayerHUD : MonoBehaviour
{
    private PlayerStats playerStats;

    [Header("상태 UI")]
    public Slider PlayerHpUI;
    public Slider PostureGauge;
    public Slider ExpUI;
    public TextMeshProUGUI levelText;
    public TextMeshProUGUI ExpText;

    private void Awake()
    {
        Player.OnPlayerSpawned += BindPlayer;
    }

    private void Start()
    {
        if (playerStats == null && Player.Instance != null)
            BindPlayer(Player.Instance);
    }

    private void OnDestroy()
    {
        Player.OnPlayerSpawned -= BindPlayer;
        Unsubscribe();
    }

    private void Unsubscribe()
    {
        if (playerStats != null)
        {
            playerStats.OnHpChanged -= UpdateHp;
            playerStats.OnPostureChanged -= UpdatePostureGauge;
            playerStats.OnExpChanged -= UpdateExp;
            playerStats.OnStatsChanged -= UpdateStats;
        }
    }

    public void BindPlayer(Player player)
    {
        Unsubscribe();

        playerStats = player.Stats;

        playerStats.OnHpChanged += UpdateHp;
        playerStats.OnPostureChanged += UpdatePostureGauge;
        playerStats.OnExpChanged += UpdateExp;
        playerStats.OnStatsChanged += UpdateStats;

        // 초기값 세팅
        UpdateStats(playerStats);
        UpdateExp(playerStats.Exp, playerStats.Level);
    }

    /// <summary>
    /// 스탯 갱신
    /// </summary>
    private void UpdateStats(PlayerStats stats)
    {
        UpdateHp(stats.CurrentHp, stats.MaxHp);
        UpdatePostureGauge(stats.CurrentPosture, stats.MaxPosture);
    }

    public void UpdateHp(float currenthp, float maxHp) => PlayerHpUI.value = currenthp / maxHp;

    public void UpdateExp(int exp, int level)
    {
        float requiredExp = PlayerStats.GetRequiredExpForNextLevel(level);
        ExpUI.normalizedValue = exp / requiredExp;
        levelText.text = $"Lv. {level}";
        ExpText.text = $"{ExpUI.normalizedValue * 100:0.#}%";
    }

    public void UpdatePostureGauge(float currentPosture, float maxPosture)
    {
        PostureGauge.maxValue = maxPosture;
        PostureGauge.value = currentPosture;
    }
}

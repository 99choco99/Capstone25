using TMPro;
using UnityEngine.UI;
using UnityEngine;

public class PlayerProfileUI : UIBase
{
    [Header("UI 컴포넌트")]
    [SerializeField] private TextMeshProUGUI abilityText;
    [SerializeField] private TextMeshProUGUI healthText;
    [SerializeField] private TextMeshProUGUI postureText;
    [SerializeField] private TextMeshProUGUI attackPowerText;
    [SerializeField] private Button healthUpButton;
    [SerializeField] private Button postureUpButton;
    [SerializeField] private Button attackPowerUpButton;

    private PlayerStats stats;

    public override void Initialize()
    {
        healthUpButton.onClick.AddListener(() => UpgradeStat(PlayerStatType.Health));
        postureUpButton.onClick.AddListener(() => UpgradeStat(PlayerStatType.MaxPosture));
        attackPowerUpButton.onClick.AddListener(() => UpgradeStat(PlayerStatType.AttackPower));
    }

    public override void BindPlayer(Player player)
    {
        if (stats != null)
        {
            stats.OnStatsChanged -= UpdateUI;
        }

        stats = player.Stats;
        stats.OnStatsChanged += UpdateUI;

        UpdateUI(stats);
    }

    /// <summary>
    /// 스탯 up
    /// </summary>
    private void UpgradeStat(PlayerStatType statType)
    {
        if (stats.UpgradeStat(statType))
            GameManager.Instance.SaveGame();
    }

    private void OnDestroy()
    {
        if (stats != null)
        {
            stats.OnStatsChanged -= UpdateUI;
        }
    }

    /// <summary>
    /// ui갱신
    /// </summary>
    public void UpdateUI(PlayerStats playerStats)
    {
        abilityText.text = $"Point : {playerStats.AbilityPoint}";

        healthText.text = $"{playerStats.MaxHp}";
        postureText.text = $"{playerStats.MaxPosture}";
        attackPowerText.text = $"{playerStats.AttackPower}";

        bool canUpgrade = playerStats.AbilityPoint > 0;
        healthUpButton.interactable = canUpgrade;
        postureUpButton.interactable = canUpgrade;
        attackPowerUpButton.interactable = canUpgrade;
    }

}

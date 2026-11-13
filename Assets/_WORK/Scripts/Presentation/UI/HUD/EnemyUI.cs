using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(Canvas))]
public class EnemyUI : MonoBehaviour
{
    private EnemyStats enemyStats;

    [Header("적 상태 UI")]
    [SerializeField] private Slider postureGauge;
    [SerializeField] private Slider healthGauge;
    [SerializeField] private Transform lifeContainer;
    [SerializeField] private Image lifeIconPrefab;
    [SerializeField] private GameObject specialAttackMarker;
    [SerializeField, Range(0f, 1f)] private float spentLifeOpacity = 0.2f;

    private List<Image> lifeIcons = new();

    private Transform mainCameraTransform;
    private Enemy enemy;
    private Canvas canvas;

    private void Start()
    {
        enemy = GetComponentInParent<Enemy>();
        enemyStats = enemy.Stats;

        enemyStats.OnHpChanged += UpdateHealth;
        enemyStats.OnPostureChanged += UpdatePosture;
        enemyStats.OnLifeChanged += UpdateLife;
        enemyStats.OnDeath += Hide;

        UpdateHealth(enemyStats.CurrentHp, enemyStats.MaxHp);
        UpdatePosture(enemyStats.CurrentPosture, enemyStats.MaxPosture);
        canvas = GetComponent<Canvas>();

        UnityEngine.Camera mainCamera = UnityEngine.Camera.main;
        mainCameraTransform = mainCamera != null ? mainCamera.transform : null;

        for (int i = 0; i < enemyStats.MaxLife; i++)
        {
            Image icon = Instantiate(lifeIconPrefab, lifeContainer);
            lifeIcons.Add(icon);
        }
        UpdateLife(enemyStats.CurrentLife, enemyStats.MaxLife);
    }

    private void OnDestroy()
    {
        if (enemyStats == null)
            return;

        enemyStats.OnHpChanged -= UpdateHealth;
        enemyStats.OnPostureChanged -= UpdatePosture;
        enemyStats.OnLifeChanged -= UpdateLife;
        enemyStats.OnDeath -= Hide;
    }

    private void LateUpdate()
    {
        canvas.enabled = !enemy.IsBeingExecuted;

        if (mainCameraTransform != null)
            transform.forward = mainCameraTransform.forward;

        specialAttackMarker.SetActive(enemy.Combat.IsSpecialAttack);
    }

    /// <summary>
    /// 체간 갱신
    /// </summary>
    private void UpdatePosture(float currentPosture, float maxPosture)
    {
        postureGauge.maxValue = Mathf.Max(1f, maxPosture);
        postureGauge.value = currentPosture;
    }

    /// <summary>
    /// 체력 갱신
    /// </summary>
    private void UpdateHealth(float currentHealth, float maxHealth)
    {
        healthGauge.value = maxHealth > 0f ? currentHealth / maxHealth : 0f;
    }
    
    /// <summary>
    /// 목숨 수 갱신
    /// </summary>
    private void UpdateLife(int currentLife, int maxLife)
    {
        for (int i = 0; i < lifeIcons.Count; i++)
        {
            Color color = lifeIcons[i].color;
            color.a = i < currentLife ? 1f : spentLifeOpacity;
            lifeIcons[i].color = color;
        }
    }

    /// <summary>사망 시 적의 상태 UI를 숨기기</summary>
    private void Hide()
    {
        gameObject.SetActive(false);
    }

}

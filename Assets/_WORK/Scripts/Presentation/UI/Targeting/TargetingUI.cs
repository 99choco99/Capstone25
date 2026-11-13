using UnityEngine;
using UnityEngine.UI;

public class TargetingUI : MonoBehaviour
{
    [SerializeField] private Image lockOnMarker;
    [SerializeField] private Image deathblowMarker;

    private TargetingSystem targetingSystem;
    private BossDeathblow bossDeathblow;
    private UnityEngine.Camera mainCamera;

    private void Awake()
    {
        Player.OnPlayerSpawned += BindPlayer;
    }

    private void Start()
    {
        if (targetingSystem == null)
            BindPlayer(Player.Instance);
    }

    private void OnDestroy()
    {
        Player.OnPlayerSpawned -= BindPlayer;
    }

    private void BindPlayer(Player player)
    {
        if (player == null)
            return;

        targetingSystem = player.TargetingSystem;
        bossDeathblow = player.GetComponent<BossDeathblow>();

        HideMarkers();
    }

    private void LateUpdate()
    {
        if (mainCamera == null)
            mainCamera = UnityEngine.Camera.main;

        if (targetingSystem == null || mainCamera == null)
        {
            HideMarkers();
            return;
        }

        if (bossDeathblow != null && bossDeathblow.IsActive)
        {
            SetMarkerVisible(lockOnMarker, false);
            RefreshMarker(deathblowMarker, bossDeathblow.IsAwaitingInput ? bossDeathblow.Target : null);
            return;
        }

        Enemy deathblowTarget = targetingSystem.GetDeathblowTargetForUI();
        Enemy lockOnTarget = targetingSystem.CurrentTarget;
        RefreshMarker(lockOnMarker, lockOnTarget == deathblowTarget ? null : lockOnTarget);
        RefreshMarker(deathblowMarker, deathblowTarget);
    }

    /// <summary>
    /// 공통 표시 여부 위치 갱신
    /// </summary>
    private void RefreshMarker(Image marker, Enemy target)
    {
        if (target == null)
        {
            SetMarkerVisible(marker, false);
            return;
        }

        Transform point = target.LockOnPoint != null ? target.LockOnPoint : target.transform;
        Vector3 screenPosition = mainCamera.WorldToScreenPoint(point.position);
        bool visible = screenPosition.z > 0f;

        SetMarkerVisible(marker, visible);
        if (visible)
            marker.rectTransform.position = screenPosition;
    }

    /// <summary>
    /// 마크 숨기기
    /// </summary>
    private void HideMarkers()
    {
        SetMarkerVisible(lockOnMarker, false);
        SetMarkerVisible(deathblowMarker, false);
    }

    /// <summary>
    /// 마크 보이게하기
    /// </summary>
    private static void SetMarkerVisible(Graphic marker, bool visible)
    {
        marker.gameObject.SetActive(visible);
    }
}

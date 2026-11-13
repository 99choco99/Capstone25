using System;
using UnityEngine;

public class PlayerInteraction : MonoBehaviour
{
    [Header("상호작용 범위")]
    [SerializeField] private float interactRange = 3f;
    [SerializeField] private LayerMask layerMask;

    public bool IsDetectionPaused { get; set; } = false;

    //EnterAction
    public event Action<IInteractable> OnSelectionChanged;

    private IInteractable currentSelection;
    public IInteractable CurrentSelection
    {
        get => IsNull(currentSelection) ? null : currentSelection;
        private set => currentSelection = value;
    }

    private float detectTimer = 0f;
    private const float DetectInterval = 0.1f;

    private readonly Collider[] hitColliders = new Collider[15];

    public void ClearInteraction()
    {
        CurrentSelection = null;
        OnSelectionChanged?.Invoke(null);
    }

    /// <summary>
    /// 상호작용
    /// </summary>
    public void ExecuteInteraction() => CurrentSelection?.Interact(gameObject);

    /// <summary>
    /// 매 프레임마다가 아니라 0.1초에 한번씩 검사하도록
    /// </summary>
    void Update()
    {
        detectTimer += Time.deltaTime;

        if (detectTimer >= DetectInterval)
        {
            DetectInteractables();
            detectTimer -= DetectInterval;
        }
    }

    /// <summary>
    /// 범위 안에서 가장 가까운 하나만 선택
    /// </summary>
    private void DetectInteractables()
    {
        if (IsDetectionPaused)
            return;
        Vector3 playerPosition = transform.position;
        int hitCount = Physics.OverlapSphereNonAlloc(playerPosition, interactRange, hitColliders, layerMask);
        IInteractable closest = null;
        float closestSqrDistance = float.PositiveInfinity;

        for (int i = 0; i < hitCount; i++)
        {
            if (!hitColliders[i].TryGetComponent(out IInteractable interactable))
                continue;

            float sqrDistance = (hitColliders[i].transform.position - playerPosition).sqrMagnitude;
            if (sqrDistance < closestSqrDistance)
            {
                closest = interactable;
                closestSqrDistance = sqrDistance;
            }
        }

        if (ReferenceEquals(currentSelection, closest))
            return;

        CurrentSelection = closest;
        OnSelectionChanged?.Invoke(CurrentSelection);
    }

    /// <summary>
    /// null인지 아닌지
    /// </summary>
    private static bool IsNull(IInteractable interactable) => (interactable as UnityEngine.Object) == null;
}

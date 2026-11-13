using UnityEngine;

[DefaultExecutionOrder(-300)]
public class Weapon : MonoBehaviour
{
    [SerializeField] private LayerMask targetLayerMask;
    [SerializeField] private float hitCheckRadius = 0.15f;  // 검사할 반경
    [SerializeField] private Transform[] hitPoints;         // 검사 중심점
    [SerializeField, Min(0)] private int hitGroup;
    [SerializeField] private TrailRenderer attackTrailPrefab;

    [SerializeField] private WeaponSlot weaponSlot;

    public WeaponSlot Slot => weaponSlot;
    public int HitGroup => hitGroup;
    public float HitCheckRadius => hitCheckRadius;
    public System.Collections.Generic.IReadOnlyList<Transform> HitPoints => hitPoints;
    public GameObject OwnerObject => ownerTransform.gameObject;

    private IWeaponOwner owner;
    private Transform ownerTransform;
    private bool isHitWindowOpen;
    private bool isCheckingHits;
    private TrailRenderer attackTrail;

    private Vector3[] previousHitPoints;
    private Vector3[] currentHitPoints;

    private RaycastHit[] sphereCastHits = new RaycastHit[32];
    private Collider[] overlapColliders = new Collider[32];

    //=========================== 초기화와 비활성화 =============================

    private void Awake()
    {
        owner = GetComponentInParent<IWeaponOwner>();
        if (owner is not Component ownerComponent)
        {
            Debug.LogError("Weapon: 무기 소유자가 없습니다.", this);
            enabled = false;
            return;
        }

        ownerTransform = ownerComponent.transform;
        if (hitPoints == null || hitPoints.Length == 0)
        {
            Debug.LogError("Weapon: 무기에 hitPoint가 설정되지 않아 공격 판정을 비활성화합니다.", this);
            return;
        }

        for (int i = 0; i < hitPoints.Length; i++)
        {
            if (hitPoints[i] != null)
                continue;

            Debug.LogError($"Weapon: hitPoints[{i}]가 비어 있어 공격 판정을 비활성화합니다.", this);
            return;
        }

        previousHitPoints = new Vector3[hitPoints.Length];
        currentHitPoints = new Vector3[hitPoints.Length];

        //검 궤도
        if (attackTrailPrefab != null)
        {
            attackTrail = Instantiate(attackTrailPrefab, transform, false);
            attackTrail.transform.position = (hitPoints[0].position + hitPoints[hitPoints.Length - 1].position) * 0.5f;
            attackTrail.emitting = false;
        }
    }

    private void OnDisable()
    {
        CloseHitWindow();
        if (attackTrail != null)
            attackTrail.Clear();
    }

    //================================== 공격 판정 시작과 종료 =====================================

    /// <summary>
    /// 공격 판정 시작
    /// </summary>
    public void OpenHitWindow(bool resetHitPoints = true)
    {
        if (previousHitPoints == null)
            return;

        isHitWindowOpen = true;

        if (attackTrail != null)
        {
            attackTrail.Clear();
            attackTrail.AddPosition(attackTrail.transform.position);
            attackTrail.emitting = true;
        }

        if (resetHitPoints && ReadCurrentHitPoints())
            RememberHitPoints();
    }

    /// <summary>
    /// 판정점 닫기
    /// </summary>
    public void CloseHitWindow()
    {
        isHitWindowOpen = false;
        isCheckingHits = false;
        if (attackTrail != null)
            attackTrail.emitting = false;
    }

    /// <summary>
    /// 기존 값만 복사 Vector로 하면 참조로 됨.
    /// </summary>
    internal void RememberHitPoints()
    {
        for (int i = 0; i < currentHitPoints.Length; i++)
            previousHitPoints[i] = currentHitPoints[i];
    }

    //============ 공격 판정 실행 ============

    // Animator가 자세를 갱신한 뒤 검사하기 위해 LateUpdate
    private void LateUpdate()
    {
        if (owner is EnemyCombat || !isHitWindowOpen || !ReadCurrentHitPoints())
            return;

        CheckHits();

        if (isHitWindowOpen)
            RememberHitPoints();
    }

    /// <summary>
    /// 타격 확인
    /// </summary>
    internal void CheckHits(float startRatio = 0f, float endRatio = 1f)
    {
        isCheckingHits = true;
        for (int i = 0; i < hitPoints.Length && isCheckingHits; i++)
        {
            Vector3 previous = previousHitPoints[i];
            Vector3 current = currentHitPoints[i];
            Vector3 start = startRatio > 0f ? Vector3.Lerp(previous, current, startRatio) : previous;
            Vector3 end = endRatio < 1f ? Vector3.Lerp(previous, current, endRatio) : current;
            CheckBodyContacts(start, end);
        }
        isCheckingHits = false;
    }

    private void CheckBodyContacts(Vector3 startPoint, Vector3 endPoint)
    {
        Vector3 bladetrack = endPoint - startPoint;
        float distance = bladetrack.magnitude;

        if (distance > 0.001f)
        {
            //시작점 검사
            CheckOverlap(startPoint);
            if (!isCheckingHits)
                return;

            //시작과 끝 사이 검사
            int hitCount = Physics.SphereCastNonAlloc(startPoint, hitCheckRadius, bladetrack / distance, sphereCastHits, distance, targetLayerMask);
            for (int i = 0; i < hitCount && isCheckingHits; i++)
            {
                RaycastHit hit = sphereCastHits[i];
                if (GetHitTarget(hit.collider, out IDamageable target))
                    ProcessHit(target, hit.collider, hit.point);
            }
        }

        //끝점 검사
        if (isCheckingHits)
            CheckOverlap(endPoint);
    }

    /// <summary>
    /// OverlapSphere 로 검사. 시작점과 끝점을 검사함
    /// </summary>
    private void CheckOverlap(Vector3 point)
    {
        int hitCount = Physics.OverlapSphereNonAlloc(point, hitCheckRadius, overlapColliders, targetLayerMask);

        for (int i = 0; i < hitCount && isCheckingHits; i++)
        {
            Collider hitCollider = overlapColliders[i];
            if (GetHitTarget(hitCollider, out IDamageable target))
                ProcessHit(target, hitCollider, hitCollider.ClosestPoint(point));
        }
    }

    /// <summary>
    /// 검사된 hitCollider를 통해 target 정보 가져오기
    /// </summary>
    private bool GetHitTarget(Collider hitCollider, out IDamageable target)
    {
        target = null;
        return hitCollider != null
            && hitCollider.TryGetComponent(out target)
            && owner.OwnerFaction != target.TargetFaction
            && !owner.HasProcessedTarget(target);
    }

    /// <summary>
    /// 피해 처리
    /// </summary>
    private void ProcessHit(IDamageable target, Collider hitCollider, Vector3 hitPoint)
    {
        if (hitPoint == Vector3.zero)
            hitPoint = hitCollider.ClosestPoint(transform.position);

        Vector3 lineStart = ownerTransform.position;
        lineStart.y = hitPoint.y;
        if (Physics.Linecast(lineStart, hitPoint, CombatSettings.Current.HitObstacleLayers, QueryTriggerInteraction.Ignore))
            return;

        owner.OnWeaponHit(target, hitCollider, this, hitPoint);
    }

    /// <summary>
    /// 현재 판정점 위치 읽기
    /// </summary>
    internal bool ReadCurrentHitPoints()
    {
        if (currentHitPoints == null || !isActiveAndEnabled)
            return false;

        for (int i = 0; i < hitPoints.Length; i++)
            currentHitPoints[i] = hitPoints[i].position;
        return true;
    }


    //============ 칼날 위치와 사거리 ============

    public Vector3 GetClosestBladePoint(Vector3 point)
    {
        if (previousHitPoints == null)
            return transform.position;

        Vector3 closestPoint = hitPoints[0].position;
        float closestDistanceSquared = (point - closestPoint).sqrMagnitude;

        for (int i = 1; i < hitPoints.Length; i++)
        {
            Vector3 bladePoint = hitPoints[i].position;
            float distanceSquared = (point - bladePoint).sqrMagnitude;
            if (distanceSquared >= closestDistanceSquared)
                continue;

            closestPoint = bladePoint;
            closestDistanceSquared = distanceSquared;
        }

        return closestPoint;
    }

    public float GetForwardReach(Vector3 direction)
    {
        if (previousHitPoints == null)
            return 0f;

        Vector3 ownerPosition = ownerTransform.position;
        float reach = 0f;
        for (int i = 0; i < hitPoints.Length; i++)
            reach = Mathf.Max(reach, Vector3.Dot(hitPoints[i].position - ownerPosition, direction));
        return reach + hitCheckRadius;
    }

    //============ 판정 시각화 ============

    private void OnDrawGizmosSelected()
    {
        if (hitPoints == null)
            return;

        Gizmos.color = Color.red;
        for (int i = 0; i < hitPoints.Length; i++)
        {
            if (hitPoints[i] != null)
            {
                Gizmos.DrawWireSphere(hitPoints[i].position, hitCheckRadius);

                if (Application.isPlaying && isHitWindowOpen && previousHitPoints != null && previousHitPoints.Length > i)
                {
                    Gizmos.color = Color.yellow;
                    Gizmos.DrawLine(previousHitPoints[i], hitPoints[i].position);
                    Gizmos.color = Color.red;
                }
            }
        }
    }
}

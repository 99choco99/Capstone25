using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

[DefaultExecutionOrder(-300)]
public class Weapon : MonoBehaviour
{
    [SerializeField] private LayerMask targetLayerMask;
    [SerializeField] private float hitCheckRadius = 0.15f;  // 검사할 반경
    [SerializeField] private Transform[] hitPoints;         // 검사 중심점
    [FormerlySerializedAs("hitGroup")]
    [SerializeField, Min(0)] private int weaponGroup;
    [SerializeField] private TrailRenderer attackTrailPrefab;

    [SerializeField] private WeaponSlot weaponSlot;

    public WeaponSlot Slot => weaponSlot;
    public int WeaponGroup => weaponGroup;
    public float HitCheckRadius => hitCheckRadius;
    public IReadOnlyList<Transform> HitPoints => hitPoints;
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
    public void OpenHitWindow()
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

    internal void ResetHitPoints()
    {
        if (ReadCurrentHitPoints())
            RememberHitPoints();
    }

    /// <summary>
    /// 현재 판정 포인트를 저장. 기존 값만 복사. Vector로 하면 참조로 됨.
    /// </summary>
    internal void RememberHitPoints()
    {
        currentHitPoints.CopyTo(previousHitPoints, 0);
    }

    //============ 공격 판정 실행 ============

    /// <summary>
    /// 타격인지 확인
    /// </summary>
    internal void CheckHitWindow(float previousFrame, float currentFrame, float startFrame, float endFrame)
    {
        if (currentFrame <= previousFrame || previousFrame >= endFrame || currentFrame < startFrame)
            return;

        float startRatio = Mathf.InverseLerp(previousFrame, currentFrame, startFrame);
        float endRatio = Mathf.InverseLerp(previousFrame, currentFrame, endFrame);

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


    /// <summary>
    /// 몸에 닿은 판정들 체크
    /// </summary>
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

    /// <summary>가장 가까운 판정점, 또는 판정점 사이의 칼날까지 포함해 가장 가까운 위치를 찾는다.</summary>
    public Vector3 GetClosestBladePoint(Vector3 point, bool includeSegments = false)
    {
        Vector3 closestPoint = previousHitPoints == null ? transform.position : hitPoints[0].position;
        float closestDistanceSquared = (point - closestPoint).sqrMagnitude;

        // 거리가 같으면 기존처럼 먼저 찾은 판정점에 불꽃을 둔다.
        if (previousHitPoints != null)
            for (int i = 1; i < hitPoints.Length; i++)
                CheckPoint(hitPoints[i].position);

        if (!includeSegments || hitPoints == null)
            return closestPoint;

        for (int i = 1; i < hitPoints.Length; i++)
        {
            if (hitPoints[i - 1] == null || hitPoints[i] == null)
                continue;

            Vector3 start = hitPoints[i - 1].position;
            Vector3 segment = hitPoints[i].position - start;
            float lengthSquared = segment.sqrMagnitude;
            if (lengthSquared <= 0.000001f)
                continue;

            float t = Mathf.Clamp01(Vector3.Dot(point - start, segment) / lengthSquared);
            CheckPoint(start + segment * t);
        }

        return closestPoint;

        void CheckPoint(Vector3 candidate)
        {
            float distanceSquared = (point - candidate).sqrMagnitude;
            if (distanceSquared >= closestDistanceSquared)
                return;

            closestPoint = candidate;
            closestDistanceSquared = distanceSquared;
        }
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

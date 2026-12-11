#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;

public sealed class CombatReachBaker : MonoBehaviour
{
    private const float DistanceStep = 0.25f;

    [SerializeField, InspectorName("측정할 공격")] private AttackData selectedAttack;
    [SerializeField, InspectorName("적")] private Enemy enemyTemplate;
    [SerializeField, HideInInspector] private Player playerTemplate;
    [SerializeField, HideInInspector] private CapsuleCollider testBody;

    private bool isMeasuring;

    //============ 측정 준비 ============
    private void Awake() => Time.captureDeltaTime = 1f / AttackData.FrameRate;
    private void Start() => Measure();

    private async void Measure()
    {
        AttackData attack = selectedAttack;
        bool isPlayerAttack = attack is PlayerAttackData;
        Component attacker = isPlayerAttack ? Instantiate(playerTemplate) : Instantiate(enemyTemplate);
        isMeasuring = true;
        try
        {
            await PrepareAttacker(attacker);

            //============ 공격 실행과 궤적 기록 ============
            List<Sweep> sweeps = await RecordAttack(attacker, attack);
            if (sweeps == null)
            {
                Debug.Log("공격이 중단됐거나 마지막 타격창이 기록되지 않았습니다.");
                return;
            }

            //============ 측정 결과 출력 ============
            CharacterController playerBody = playerTemplate.GetComponent<CharacterController>();
            float minDistance = playerBody.radius + enemyTemplate.GetComponent<NavMeshAgent>().radius;
            PrepareTestBody(isPlayerAttack, playerBody);

            Debug.Log(attack.name + "\n" + MeasureReach(sweeps, minDistance), this);
        }
        finally
        {
            if (testBody != null)
                testBody.enabled = false;
            Destroy(attacker.gameObject);
            isMeasuring = false;
        }
    }

    /// <summary>
    /// 공격자 준비
    /// </summary>
    private static async Awaitable PrepareAttacker(Component attacker)
    {
        attacker.gameObject.SetActive(true);
        if (attacker is Player player)
        {
            //플레이어 기본 세팅
            player.Init(PlayerGrowthSettings.Current.CreateInitialPlayerData());
            player.InputHandler.SetInputEnabled(false);
        }

        //애니메이터 세팅
        Animator animator = attacker.GetComponentInChildren<Animator>();
        animator.enabled = false;
        await Awaitable.NextFrameAsync();
        animator.enabled = true;
        animator.Update(0f);
    }

    /// <summary>
    /// 애니메이션의 공격 궤적을 Sweep로 저장 
    /// </summary>
    private static async Awaitable<List<Sweep>> RecordAttack(Component attacker, AttackData attack)
    {
        List<Sweep> sweeps = new();
        Vector3 attackStartPosition = attacker.transform.position;
        float hitEndFrame = attack.RecoveryStartFrame;
        bool reachedHitEnd = false;

        foreach (Weapon weapon in attacker.GetComponentsInChildren<Weapon>())
            weapon.SweepChecked += RecordSweep;

        if (attacker is Player player)
            player.StateMachine.EnterAttack((PlayerAttackData)attack);
        else if (attacker is Enemy enemy)
            enemy.StateMachine.EnemyAttackState.EnterAttack((EnemyAttackData)attack);

        //기록이 끝날때 까지 대기
        float recordDeadline = Time.unscaledTime + 10f;
        while (!reachedHitEnd && Time.unscaledTime < recordDeadline)
            await Awaitable.NextFrameAsync();

        return reachedHitEnd ? sweeps : null;

        void RecordSweep(Vector3 worldFrom, Vector3 worldTo, float hitCheckRadius, float frame)
        {
            sweeps.Add(new Sweep
            {
                from = worldFrom - attackStartPosition,
                to = worldTo - attackStartPosition,
                radius = hitCheckRadius
            });

            if (frame >= hitEndFrame)
                reachedHitEnd = true;
        }
    }

    //============ 명중 거리 판정 ============

    /// <summary>명중 거리를 기록하고 중간값을 계산</summary>
    private string MeasureReach(List<Sweep> sweeps, float minDistance)
    {
        float? minHitDistance = null;
        float maxHitDistance = 0f;
        float maxSearchDistance = GetMaxSearchDistance(sweeps);

        for (float distance = 0f; ; distance += DistanceStep)
        {
            if (distance >= minDistance && HitsAtDistance(sweeps, distance))
            {
                minHitDistance ??= distance;
                maxHitDistance = distance;
            }

            if (distance >= maxSearchDistance)
                break;
        }

        if (!minHitDistance.HasValue)
            return "명중 구간 없음";

        float midpoint = (minHitDistance.Value + maxHitDistance) * 0.5f;
        return $"최소: {minHitDistance.Value:F3}m / 최대: {maxHitDistance:F3}m / 중간값: {midpoint:F4}m";
    }

    //============ 칼 궤적과 거리 구간 ============

    private struct Sweep
    {
        public Vector3 from, to;
        public float radius;
    }

    /// <summary>
    /// 콜라이더 정보 가져오기
    /// </summary>
    private void PrepareTestBody(bool isPlayerAttack, CharacterController playerBody)
    {
        CapsuleCollider enemyBody = enemyTemplate.GetComponent<CapsuleCollider>();
        testBody.center = isPlayerAttack ? enemyBody.center : playerBody.center;
        testBody.radius = isPlayerAttack ? enemyBody.radius : playerBody.radius;
        testBody.height = isPlayerAttack ? enemyBody.height : playerBody.height;
        testBody.enabled = true;
        Physics.SyncTransforms(); //Transform 위치나 회전값 변경 사항을 물리 엔진에 즉시 강제로 반영하는 함수
    }

    /// <summary>
    /// 정지한 수비자에 대해 검사할 최대 거리를 반환
    /// </summary>
    private float GetMaxSearchDistance(List<Sweep> sweeps)
    {
        float maxDistance = 0f;
        foreach (Sweep blade in sweeps)
            maxDistance = Mathf.Max(maxDistance, Mathf.Max(blade.from.z, blade.to.z) + blade.radius);
        return maxDistance + testBody.radius;
    }

    // 칼 궤적과 수비자 몸통 캡슐이 겹치는지 검사합니다.
    private bool HitsAtDistance(List<Sweep> sweeps, float testDistance)
    {
        int testBodyMask = 1 << testBody.gameObject.layer;
        Vector3 offset = Vector3.forward * testDistance;
        foreach (Sweep sweep in sweeps)
        {
            if (Physics.CheckCapsule(sweep.from - offset, sweep.to - offset, sweep.radius, testBodyMask, QueryTriggerInteraction.Collide))
                return true;
        }
        return false;
    }

    [CustomEditor(typeof(CombatReachBaker))]
    private sealed class BakerEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            CombatReachBaker baker = (CombatReachBaker)target;
            using (new EditorGUI.DisabledScope(baker.isMeasuring))
            {
                DrawDefaultInspector();
                if (Application.IsPlaying(baker) && baker.isActiveAndEnabled && GUILayout.Button("사거리 측정"))
                    baker.Measure();
            }
        }
    }
}
#endif

using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

/// <summary>선택한 공격의 명중 구간과 중간값을 에셋 변경 없이 측정합니다.</summary>
public static partial class CombatReachBaker
{
    private const float DistanceStep = 0.025f;

    internal static string MeasureAttack(GameObject attacker, GameObject defender, AttackData attack, AnimationClip clip, ISet<Transform> excludedPoints)
    {
        if (!attack.HasHitWindow || attack is EnemyAttackData { IsRetreat: true })
            return "측정할 타격창 없음";

        bool playerAttacks = attack is PlayerAttackData;
        GameObject player = playerAttacks ? attacker : defender;
        GameObject enemy = playerAttacks ? defender : attacker;
        if (!player.TryGetComponent(out CharacterController playerBody) || !enemy.TryGetComponent(out NavMeshAgent enemyAgent)
            || !Body.TryRead(defender.transform, out Body body))
            return "공격 데이터에 맞는 플레이어와 적의 루트를 지정하세요.";

        Animator animator = attacker.GetComponentInChildren<Animator>(true);
        if (animator == null) return "공격자 Animator 없음";
        if (clip == null) clip = ResolveClip(animator.runtimeAnimatorController, attack.animationStateName);

        // 한 번의 측정 동안 미리보기 씬과 복제 모델 하나를 재사용합니다.
        using PreviewRig preview = new(attacker.transform, animator);
        List<Sweep> sweeps = SampleAttack(preview, attack, clip, excludedPoints);
        TargetCapsule target = preview.CreateTargetCapsule(body);
        return MeasureReach(target, sweeps, playerBody.radius + enemyAgent.radius);
    }

    //============ 명중 거리 판정 ============

    // 설정된 최대 거리로 탐색을 자르면, 현재 설정이 너무 짧은지 알아낼 수 없다.
    /// <summary>거리마다 접촉을 검사하고, 연속으로 닿은 값을 한 구간으로 묶음</summary>
    private static string MeasureReach(TargetCapsule target, List<Sweep> sweeps, float bodyGap)
    {
        int lastStep = Mathf.CeilToInt(target.KeepReachableSweeps(sweeps) / DistanceStep);
        int start = -1, bestStart = -1, bestEnd = -1;
        List<string> bands = new();
        for (int step = Mathf.CeilToInt(bodyGap / DistanceStep); step <= lastStep + 1; step++)
        {
            if (step <= lastStep && FirstContactIsBlade(target, sweeps, step * DistanceStep))
            {
                if (start < 0) start = step;
                continue;
            }
            if (start < 0) continue;

            int end = step - 1;
            bands.Add($"{start * DistanceStep:F3}~{end * DistanceStep:F3}m");
            if (end - start >= bestEnd - bestStart)
            {
                bestStart = start;
                bestEnd = end;
            }
            start = -1;
        }
        if (bands.Count == 0) return "명중 구간 없음";
        float midpoint = (bestStart + bestEnd) * 0.5f * DistanceStep;
        return $"명중 구간: {string.Join(", ", bands)}\n대표 거리 (가장 넓은 구간의 중간값): {midpoint:F4}m";
    }

    private static bool FirstContactIsBlade(TargetCapsule target, List<Sweep> sweeps, float gap)
    {
        int contactStep = -1;
        foreach (Sweep blade in sweeps)
        {
            if (contactStep >= 0 && blade.step != contactStep) break;
            if (!target.TouchesAtDistance(blade, gap)) continue;
            if (!blade.isBlade) return false;
            contactStep = blade.step;
        }
        return contactStep >= 0;
    }

    //============ 칼 궤적과 거리 구간 ============

    private struct Sweep
    {
        public Vector3 from, to;
        public float radius;
        public int step;
        public bool isBlade;
    }

    private struct Body
    {
        public Vector3 center;
        public float radius;
        public float height;

        public static bool TryRead(Transform root, out Body body)
        {
            const int verticalCapsuleDirection = 1; // Unity CapsuleCollider.direction: X = 0, Y = 1, Z = 2
            body = default;
            Vector3 scale = root.lossyScale;
            Vector3 center;
            float radius, height;
            if (root.TryGetComponent<CharacterController>(out var controller))
            {
                center = controller.center;
                radius = controller.radius;
                height = controller.height;
            }
            else if (root.TryGetComponent<CapsuleCollider>(out var capsule) && capsule.direction == verticalCapsuleDirection)
            {
                center = capsule.center;
                radius = capsule.radius;
                height = capsule.height;
            }
            else
                return false;
            body.center = Vector3.Scale(center, scale);
            body.radius = radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z));
            body.height = Mathf.Max(height * Mathf.Abs(scale.y), 2f * body.radius);
            return body.radius > 0f;
        }
    }

    // 미리보기 씬에 수비자 몸통 캡슐을 두고, 경계 상자를 통과한 칼 경로만 물리 충돌로 검사합니다.
    private sealed class TargetCapsule
    {
        private const float BoundsEpsilon = 0.001f;

        private readonly Vector3 capsuleCenter;
        private readonly float radius;
        private readonly float halfHeight;
        private readonly PhysicsScene physicsScene;
        private readonly Collider[] hits = new Collider[1];

        public TargetCapsule(Scene scene, GameObject target, Body body)
        {
            physicsScene = scene.GetPhysicsScene();
            // 수비자는 공격자와 마주 보므로 몸통 중심의 X·Z 오프셋을 뒤집습니다.
            capsuleCenter = new Vector3(-body.center.x, body.center.y, -body.center.z);
            radius = body.radius;
            halfHeight = body.height * 0.5f;

            SceneManager.MoveGameObjectToScene(target, scene);
            CapsuleCollider capsule = target.AddComponent<CapsuleCollider>();
            capsule.center = capsuleCenter;
            capsule.radius = body.radius;
            capsule.height = body.height;
        }

        public float KeepReachableSweeps(List<Sweep> sweeps)
        {
            // 정지한 수비자(X = 0, Y = 0)의 폭과 높이에 닿을 수 있는 경로만 추리고 최대 거리를 함께 구합니다.
            sweeps.RemoveAll(blade => !OverlapsXY(blade));
            float maxDistance = 0f;
            foreach (Sweep blade in sweeps)
                maxDistance = Mathf.Max(maxDistance, Mathf.Max(blade.from.z, blade.to.z) + blade.radius + radius + Mathf.Abs(capsuleCenter.z));
            return maxDistance;
        }

        private bool OverlapsXY(in Sweep blade)
        {
            float limitX = radius + blade.radius + BoundsEpsilon;
            float limitY = halfHeight + blade.radius + BoundsEpsilon;
            return Mathf.Max(blade.from.x, blade.to.x) >= capsuleCenter.x - limitX && Mathf.Min(blade.from.x, blade.to.x) <= capsuleCenter.x + limitX
                && Mathf.Max(blade.from.y, blade.to.y) >= capsuleCenter.y - limitY && Mathf.Min(blade.from.y, blade.to.y) <= capsuleCenter.y + limitY;
        }

        public bool TouchesAtDistance(in Sweep blade, float distance)
        {
            float centerZ = capsuleCenter.z + distance;
            float limitZ = radius + blade.radius + BoundsEpsilon;
            if (Mathf.Max(blade.from.z, blade.to.z) < centerZ - limitZ || Mathf.Min(blade.from.z, blade.to.z) > centerZ + limitZ)
                return false;

            Vector3 offset = Vector3.forward * distance;
            return physicsScene.OverlapCapsule(blade.from - offset, blade.to - offset, blade.radius, hits, Physics.AllLayers, QueryTriggerInteraction.Collide) != 0;
        }
    }
}

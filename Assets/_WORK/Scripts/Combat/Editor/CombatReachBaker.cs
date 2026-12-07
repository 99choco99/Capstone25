using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>선택한 공격의 명중 거리, 가드 후속타와 프레임별 전진량을 에셋 변경 없이 측정합니다.</summary>
public static partial class CombatReachBaker
{
    private const float DistanceStep = 0.025f;

    /// <summary>공격이 닿는 시작 거리를 재서 창에 표시할 결과를 반환. 프레임별 전진량은 forwardCurve로 전달</summary>
    internal static string MeasureAttack(GameObject attacker, GameObject defender, AttackData attack, AnimationClip clip,
        out ForwardCurve forwardCurve, out string firstContactReport, float comboStartGap = 1.6f, float scanDistance = 3f)
    {
        forwardCurve = null;
        firstContactReport = null;

        PlayerAttackData playerAttack = attack as PlayerAttackData;
        EnemyAttackData enemyAttack = attack as EnemyAttackData;
        GameObject player = playerAttack != null ? attacker : defender;
        GameObject enemy = playerAttack != null ? defender : attacker;
        if ((playerAttack == null && enemyAttack == null) || !player.TryGetComponent(out PlayerCombat playerCombat) || !enemy.TryGetComponent<EnemyStats>(out _))
            return "공격자·수비자·공격 데이터 조합 불일치";
        if (!Body.TryRead(defender.transform, out Body body))
            return "수비자 루트에 몸통 없음";

        Animator animator = attacker.GetComponentInChildren<Animator>(true);
        if (animator == null)
            return "공격자 Animator 없음";

        if (enemyAttack != null && enemyAttack.IsRetreat)
            return "후퇴 동작은 측정 제외";

        EnemyAttackData nextAttackAfterGuard = GetNextAttackAfterGuard(enemyAttack);
        // 실제 후속 동작은 표시하되, 바로 타격할 수 있는 동작만 접촉을 측정합니다.
        bool measureNextAttack = nextAttackAfterGuard != null && nextAttackAfterGuard.HasHitWindow && !nextAttackAfterGuard.IsRetreat;
        GuardClip firstAttackMotion = measureNextAttack ? new GuardClip(enemyAttack.ComboLinkFrame) : null;
        bool measurePlayerCombo = playerAttack != null && playerAttack.NextComboAttack != null;
        // 칼 궤적과 전진량을 같은 클립으로 측정한다. 적 공격과 단발 공격도 자동 선택을 지원한다.
        if (clip == null)
            clip = ResolveClip(animator.runtimeAnimatorController, attack.animationStateName);

        // 한 번의 측정 동안 미리보기 씬과 복제 모델 하나를 재사용합니다.
        using PreviewRig preview = new(attacker.transform, animator);
        List<GuardFrame> contactFrames = new();
        List<Sweep> bladeSweeps = new();
        SampleAttack(preview, attack, clip, firstAttackMotion, bladeSweeps, contactFrames);
        if (!attack.HasHitWindow && bladeSweeps.Count == 0)
            return "측정할 타격창 없음";

        TargetCapsule targetCapsule = preview.CreateTargetCapsule(body);
        CharacterController playerBody = player.GetComponent<CharacterController>();
        UnityEngine.AI.NavMeshAgent enemyAgent = enemy.GetComponent<UnityEngine.AI.NavMeshAgent>();
        float? bodyGap = playerBody != null && enemyAgent != null ? playerBody.radius + enemyAgent.radius : null;
        string result = MeasureReach(attack, targetCapsule, bladeSweeps, contactFrames, bodyGap, comboStartGap, out firstContactReport);
        if (!attack.HasHitWindow)
            return $"진입 후 첫 공격 측정\n{result}";

        try
        {
            if (!bodyGap.HasValue)
                result += "\n\n가드 연계 측정 제외: 몸 간격을 확인할 수 없습니다.";
            else
            {
                float firstAttackGap = playerCombat.FirstAttackData != null ? playerCombat.FirstAttackData.PreferredStartDistance : 0f;
                result += $"\n\n{MeasureGuardResponse(preview, targetCapsule, attack, nextAttackAfterGuard, firstAttackMotion, bodyGap.Value, firstAttackGap, scanDistance)}";
                if (measurePlayerCombo)
                    result += "\n\n" + MeasurePlayerGuardChain(preview, targetCapsule, playerAttack, clip, firstAttackGap, bodyGap.Value, comboStartGap, scanDistance);
            }
        }
        catch (InvalidOperationException error) { result += $"\n\n가드 측정: {error.Message}"; }

        if (!attack.CanGuard)
            result += "\n위협공격: 가드·패링 불가";
        else if (attack.ImpactLevel == ImpactLevel.Heavy)
            result += "\n강공격 패링: 공격자 반동 없이 수비자가 가드만큼 밀림";
        else
            result += attack.CanRebound ? "\n패링당하면: Rebound (현재 공격 중단)" : "\n패링당하면: Continue (현재 공격 유지)";

        try { forwardCurve = SampleForwardCurve(preview, attack, clip); }
        catch (InvalidOperationException error) { result += $"\n전진량: {error.Message}"; }
        return result;
    }

    //============ 명중 거리 판정 ============

    // 설정된 최대 거리로 탐색을 자르면, 현재 설정이 너무 짧은지 알아낼 수 없다.
    private static string MeasureReach(AttackData attack, TargetCapsule target, List<Sweep> sweeps, List<GuardFrame> frames,
        float? bodyGap, float comboStartGap, out string firstContactReport)
    {
        List<Band> hitRanges = target.MeasureHitRanges(sweeps);
        string report = $"원본 궤적의 명중 거리: {FormatBands(hitRanges)} (정면 정지 캡슐, 거리 보정 없음)"
            + (attack.MaxDistance > 0f ? $"\n설정 최대 사거리: {attack.MaxDistance:F3}m" : "\n설정 최대 사거리: 미설정");
        if (!bodyGap.HasValue)
        {
            firstContactReport = "첫 접촉을 측정하려면 플레이어의 CharacterController와 적의 NavMeshAgent가 필요합니다.";
            return report;
        }

        EnemyAttackData enemyAttack = attack as EnemyAttackData;
        PlayerAttackData playerAttack = attack as PlayerAttackData;
        float scanEnd = Mathf.Max(attack.MaxDistance, hitRanges.Count > 0 ? hitRanges[^1].max : 0f);
        if (enemyAttack != null) scanEnd = Mathf.Max(scanEnd, enemyAttack.StartMaxDistance);
        int firstStep = Mathf.CeilToInt(bodyGap.Value / DistanceStep);
        int lastStep = Mathf.CeilToInt(scanEnd / DistanceStep);
        string[] contacts = new string[Mathf.Max(0, lastStep - firstStep + 1)];
        List<string> pointNames = new();
        float maxCommitGap = -1f;
        for (int step = firstStep; step <= lastStep; step++)
        {
            contacts[step - firstStep] = DescribeFirstContact(frames, target, step * DistanceStep, bodyGap.Value, playerAttack?.commitFrame, pointNames, out float commitGap);
            maxCommitGap = Mathf.Max(maxCommitGap, commitGap);
        }
        firstContactReport = FormatFirstContacts(contacts, firstStep, playerAttack != null, maxCommitGap);

        if (attack.MaxDistance > 0f)
            report += $"\n설정 최대 거리에서 첫 접촉: {ContactAt(attack.MaxDistance)}";
        if (enemyAttack != null)
            report += "\n\nAI 시작 거리 (패턴 후보의 기본 선택 범위 · 명중 보장 아님)"
                + $"\n하한 {enemyAttack.StartMinDistance:F3}m: {ContactAt(enemyAttack.StartMinDistance)}"
                + $"\n선호 {enemyAttack.defaultStartDistance:F3}m: {ContactAt(enemyAttack.defaultStartDistance)}"
                + $"\n상한 {enemyAttack.StartMaxDistance:F3}m: {ContactAt(enemyAttack.StartMaxDistance)}";
        else
        {
            int minStep = 0, maxStep = 0;
            foreach (Band hitRange in hitRanges)
            {
                int start = Mathf.Max(firstStep, Mathf.RoundToInt(hitRange.min / DistanceStep));
                int end = Mathf.RoundToInt(hitRange.max / DistanceStep);
                if (end > start && end - start >= maxStep - minStep)
                {
                    minStep = start;
                    maxStep = end;
                }
            }
            if (maxStep > minStep)
            {
                float midpoint = (minStep + maxStep) * 0.5f * DistanceStep;
                report += $"\n후속타 대표 거리: {midpoint:F4}m ({minStep * DistanceStep:F3}~{maxStep * DistanceStep:F3}m 중점) · {ContactAt(midpoint)}";
            }
            else report += "\n후속타 대표 거리: 몸이 겹치지 않는 연속 명중 구간 없음";

            if (playerAttack.NextComboAttack != null && float.IsFinite(comboStartGap))
                report += $"\n콤보 실험 시작 {comboStartGap:F3}m: {ContactAt(comboStartGap)}";
        }
        return report;

        string ContactAt(float startGap)
        {
            if (startGap < bodyGap.Value) return "시작 시 몸 겹침";
            // 눈금과 정확히 같은 거리만 재사용한다. 그 사이의 설정값은 반올림하지 않고 직접 검사한다.
            int step = Mathf.RoundToInt(startGap / DistanceStep);
            if (step >= firstStep && step <= lastStep && step * DistanceStep == startGap)
                return contacts[step - firstStep];
            return DescribeFirstContact(frames, target, startGap, bodyGap.Value, null, pointNames, out _);
        }
    }

    // 연속한 표본의 접촉 프레임과 판정점이 모두 같을 때만 한 줄로 묶는다.
    private static string FormatFirstContacts(string[] contacts, int firstStep, bool showCommitGap, float maxCommitGap)
    {
        if (contacts.Length == 0) return "몸이 겹치지 않는 검사 거리가 없습니다.";
        List<string> rows = new();
        if (showCommitGap)
            rows.Add(maxCommitGap >= 0f ? $"공격 확정 시 적 방어 반응 거리: {maxCommitGap:R}m" : "공격 확정 이후 명중 표본 없음");
        for (int start = 0; start < contacts.Length;)
        {
            int end = start;
            while (end + 1 < contacts.Length && contacts[end + 1] == contacts[start]) end++;
            float min = (firstStep + start) * DistanceStep;
            float max = (firstStep + end) * DistanceStep;
            string range = start == end ? $"{min:F3}" : $"{min:F3}~{max:F3}";
            rows.Add($"{range}m: {contacts[start]}");
            start = end + 1;
        }
        return string.Join("\n", rows);
    }

    private static string DescribeFirstContact(List<GuardFrame> frames, TargetCapsule target, float startGap, float bodyGap,
        float? commitFrame, List<string> points, out float commitGap)
    {
        GuardExchange exchange = new(target, bodyGap, startGap);
        commitGap = -1f;
        float previousFrame = 0f;
        points.Clear();
        foreach (GuardFrame frame in frames)
        {
            Vector3 previousGap = exchange.ToDefender;
            exchange.Step(frame);

            // 처음 닿은 거리와 AI가 반응하는 시점의 거리는 다릅니다. 확정 프레임의 수평 간격을 별도로 기록합니다.
            if (commitFrame.HasValue && commitGap < 0f && frame.frame >= commitFrame.Value)
            {
                float t = Mathf.InverseLerp(previousFrame, frame.frame, commitFrame.Value);
                Vector3 gap = Vector3.Lerp(previousGap, exchange.ToDefender, t);
                gap.y = 0f;
                commitGap = gap.magnitude;
            }
            previousFrame = frame.frame;

            // 샘플 안에서의 선후는 알 수 없으므로 첫 접촉 샘플의 판정점을 모두 표시합니다.
            foreach (var (path, from, to) in frame.blades)
            {
                if (exchange.Touches(path, from, to) && !points.Contains(path.pointName))
                    points.Add(path.pointName);
            }
            if (points.Count > 0)
                return $"{frame.frame:0.##}f · {string.Join(", ", points)}";
        }
        commitGap = -1f;
        return "미접촉";
    }

    //============ 칼 궤적과 거리 구간 ============

    private struct Sweep
    {
        public Vector3 from, to;
        public float radius;
        public string pointName;

        public Sweep(Vector3 from, Vector3 to, float radius)
        {
            this.from = from;
            this.to = to;
            this.radius = radius;
            pointName = null;
        }
    }

    private readonly struct Band
    {
        public readonly float min, max;

        public Band(float min, float max)
        {
            this.min = min;
            this.max = max;
        }
    }

    /// <summary>거리마다 접촉을 검사하고, 연속으로 닿은 값을 한 구간으로 묶음</summary>
    private static List<Band> ScanContactBands(float maxDistance, Func<float, bool> touchesAt, bool clampToLimit = false)
    {
        List<Band> bands = new();
        bool previousHit = false;
        int lastStep = Mathf.CeilToInt(maxDistance / DistanceStep);
        for (int step = 0; step <= lastStep; step++)
        {
            float distance = step * DistanceStep;
            // 사거리의 끝은 탐색 경계지만, 넉백의 끝은 실제로 넘기면 안 되는 값
            if (clampToLimit)
                distance = Mathf.Min(distance, maxDistance);

            bool hit = touchesAt(distance);
            if (hit && previousHit)
                bands[^1] = new Band(bands[^1].min, distance);
            else if (hit)
                bands.Add(new Band(distance, distance));
            previousHit = hit;
        }
        return bands;
    }

    private static string FormatBands(List<Band> bands)
    {
        if (bands.Count == 0)
            return "없음";

        string[] labels = new string[bands.Count];
        for (int i = 0; i < bands.Count; i++)
            labels[i] = $"{bands[i].min:F3}~{bands[i].max:F3}m";
        return string.Join(", ", labels);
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

        public List<Band> MeasureHitRanges(List<Sweep> sweeps)
        {
            List<Sweep> candidates = new(sweeps.Count);
            float maxDistance = 0f;

            // 정지한 수비자(X = 0, Y = 0)의 폭과 높이에 닿을 수 있는 경로만 추리고 최대 거리를 함께 구합니다.
            for (int i = 0; i < sweeps.Count; i++)
            {
                Sweep sweep = sweeps[i];
                if (!OverlapsXY(sweep))
                    continue;

                candidates.Add(sweep);
                maxDistance = Mathf.Max(maxDistance, Mathf.Max(sweep.from.z, sweep.to.z) + sweep.radius + radius + Mathf.Abs(capsuleCenter.z));
            }
            if (candidates.Count == 0)
                return new();

            int lastHitIndex = 0;
            return ScanContactBands(maxDistance, distance => TouchesAny(candidates, distance, ref lastHitIndex));
        }

        private bool TouchesAny(List<Sweep> candidates, float distance, ref int lastHitIndex)
        {
            if (TouchesAtDistance(candidates[lastHitIndex], distance))
                return true;

            for (int i = 0; i < candidates.Count; i++)
            {
                if (i != lastHitIndex && TouchesAtDistance(candidates[i], distance))
                {
                    lastHitIndex = i;
                    return true;
                }
            }
            return false;
        }

        private bool OverlapsXY(in Sweep blade)
        {
            float limitX = radius + blade.radius + BoundsEpsilon;
            float limitY = halfHeight + blade.radius + BoundsEpsilon;
            return Mathf.Max(blade.from.x, blade.to.x) >= capsuleCenter.x - limitX && Mathf.Min(blade.from.x, blade.to.x) <= capsuleCenter.x + limitX
                && Mathf.Max(blade.from.y, blade.to.y) >= capsuleCenter.y - limitY && Mathf.Min(blade.from.y, blade.to.y) <= capsuleCenter.y + limitY;
        }

        // 가드 실험의 경로는 이미 수비자 기준이다. 원본 사거리 후보와 달리 X·Y도 확인한다.
        public bool Touches(in Sweep blade) => OverlapsXY(blade) && TouchesAtDistance(blade, 0f);

        private bool TouchesAtDistance(in Sweep blade, float distance)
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

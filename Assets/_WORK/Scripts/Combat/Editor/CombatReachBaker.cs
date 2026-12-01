using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>선택한 공격의 명중 거리, 가드 후속타와 프레임별 전진량을 에셋 변경 없이 측정합니다.</summary>
public static partial class CombatReachBaker
{
    private const float DistanceStep = 0.025f;

    /// <summary>공격이 닿는 시작 거리를 재서 창에 표시할 결과를 반환. 프레임별 전진량은 advance로 전달</summary>
    internal static string MeasureAttack(GameObject attacker, GameObject defender, AttackData attack, AnimationClip clip,
        out CombatReachDatabase.Advance advance, out string firstContactReport, float comboStartDistance = 1.6f, float scanDistance = 3f)
    {
        advance = null;
        firstContactReport = null;

        bool enemyAttacksPlayer = attacker.TryGetComponent(out EnemyStats enemyStats) && attack is EnemyAttackData && defender.TryGetComponent<PlayerCombat>(out _);
        bool playerAttacksEnemy = attacker.TryGetComponent<PlayerCombat>(out _) && attack is PlayerAttackData && defender.TryGetComponent<EnemyStats>(out _);
        if (!enemyAttacksPlayer && !playerAttacksEnemy)
            return "공격자·수비자·공격 데이터 조합 불일치";
        if (!CombatReachDatabase.Body.TryRead(defender.transform, out CombatReachDatabase.Body body))
            return "수비자 루트에 몸통 없음";

        Animator animator = attacker.GetComponentInChildren<Animator>(true);
        if (animator == null)
            return "공격자 Animator 없음";

        EnemyAttackData enemyAttack = attack as EnemyAttackData;
        if (enemyAttack != null && enemyAttack.PatternType == EnemyAttackPatternType.Retreat)
            return "후퇴 동작은 측정 제외";

        EnemyAttackData guardFollowUp = GetGuardFollowUp(enemyAttack);
        // 실제 후속 동작은 표시하되, 바로 타격할 수 있는 동작만 접촉을 측정합니다.
        bool measureGuardFollowUp = guardFollowUp != null && guardFollowUp.HasHitWindow && guardFollowUp.PatternType != EnemyAttackPatternType.Retreat;
        GuardClip firstAttackMotion = measureGuardFollowUp ? new GuardClip(Mathf.Max(enemyAttack.RecoveryStartFrame, enemyAttack.NextComboStartFrame)) : null;
        PlayerAttackData playerAttack = attack as PlayerAttackData;
        bool measurePlayerCombo = playerAttack != null && playerAttack.NextComboAttack != null;
        if (measurePlayerCombo && clip == null)
            clip = ResolveClip(animator.runtimeAnimatorController, attack.animationStateName);

        // 한 번의 측정 동안 미리보기 씬과 복제 모델 하나를 재사용합니다.
        using PreviewRig preview = new(attacker.transform, animator);
        List<GuardFrame> contactFrames = new();
        List<Sweep> bladeSweeps = SampleAttack(preview, attack, clip, firstAttackMotion, contactFrames);
        if (!attack.HasHitWindow && bladeSweeps.Count == 0)
            return "측정할 타격창 없음";

        TargetCapsule targetCapsule = preview.CreateTargetCapsule(body);
        List<Band> hitRanges = targetCapsule.MeasureHitRanges(bladeSweeps);
        string hitRangeText = FormatBands(hitRanges);
        GameObject player = playerAttacksEnemy ? attacker : defender;
        GameObject enemy = playerAttacksEnemy ? defender : attacker;
        if (player.TryGetComponent(out CharacterController playerBody) && enemy.TryGetComponent(out UnityEngine.AI.NavMeshAgent enemyAgent))
        {
            float bodyGap = playerBody.radius + enemyAgent.radius;
            float scanEnd = Mathf.Max(enemyAttack?.StartMaxDistance ?? attack.MaxDistance, hitRanges.Count > 0 ? hitRanges[^1].max : 0f);
            string references = "";
            // 설정값이 0.025m 눈금 사이에 있어도 반올림하지 않고 그대로 검사합니다.
            if (enemyAttack != null)
                references = Reference("AI 선호", enemyAttack.PreferredStartDistance) + Reference("AI 상한", enemyAttack.StartMaxDistance);
            else if (measurePlayerCombo && float.IsFinite(comboStartDistance))
                references = Reference("콤보 시작", comboStartDistance);
            firstContactReport = references + MeasureFirstContacts(contactFrames, targetCapsule, bodyGap, scanEnd);

            string Reference(string label, float distance) =>
                $"{label} {distance:F3}m: {(distance < bodyGap ? "시작 시 몸 겹침" : DescribeFirstContact(contactFrames, targetCapsule, distance, bodyGap))}\n";
        }
        else
            firstContactReport = "첫 접촉을 측정하려면 플레이어의 CharacterController와 적의 NavMeshAgent가 필요합니다.";
        if (!attack.HasHitWindow)
            return $"진입 후 첫 공격 사거리: {hitRangeText}";

        string result = $"명중 거리: {hitRangeText}";
        try
        {
            result += $"\n\n{MeasureGuardResponse(preview, targetCapsule, attack, guardFollowUp, firstAttackMotion)}";
            if (measurePlayerCombo)
            {
                // 런타임의 전진 제한과 같이 플레이어 컨트롤러와 적 에이전트의 반경을 합칩니다.
                if (!attacker.TryGetComponent(out CharacterController controller))
                    throw new InvalidOperationException("플레이어 루트에 CharacterController가 없습니다.");
                float bodyGap = controller.radius + (defender.TryGetComponent(out UnityEngine.AI.NavMeshAgent agent) ? agent.radius : body.radius);
                result += "\n\n" + MeasurePlayerGuardChain(preview, targetCapsule, playerAttack, clip, bodyGap, comboStartDistance, scanDistance);
            }
        }
        catch (InvalidOperationException error) { result += $"\n\n가드 측정: {error.Message}"; }

        result += attack.DeflectResponse == DeflectResponse.Rebound
            ? "\n패링당하면: Rebound (현재 공격 중단)"
            : "\n패링당하면: Continue (패링 반동으로는 중단하지 않음)";

        if (attack == enemyStats?.Data?.retreat)
            return result;

        try { advance = SampleAdvance(preview, attack, clip); }
        catch (InvalidOperationException error) { result += $"\n전진량: {error.Message}"; }
        return result;
    }

    //============ 명중 거리 판정 ============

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

    // 몸이 겹치지 않는 거리부터 검사합니다. 연속한 표본의 프레임과 판정점이 모두 같을 때만 한 줄로 묶습니다.
    private static string MeasureFirstContacts(List<GuardFrame> frames, TargetCapsule target, float bodyGap, float scanEnd)
    {
        int first = Mathf.CeilToInt(bodyGap / DistanceStep);
        int last = Mathf.CeilToInt(scanEnd / DistanceStep);
        if (first > last)
            return "몸이 겹치지 않는 검사 거리가 없습니다.";

        List<string> rows = new();
        string previous = null;
        int bandStart = first;
        for (int step = first; step <= last; step++)
        {
            string contact = DescribeFirstContact(frames, target, step * DistanceStep, bodyGap);
            if (step > first && contact != previous)
            {
                AddBand(step - 1);
                bandStart = step;
            }
            previous = contact;
        }
        AddBand(last);
        return string.Join("\n", rows);

        void AddBand(int end)
        {
            string range = bandStart == end ? $"{end * DistanceStep:F3}" : $"{bandStart * DistanceStep:F3}~{end * DistanceStep:F3}";
            rows.Add($"{range}m: {previous}");
        }
    }

    private static string DescribeFirstContact(List<GuardFrame> frames, TargetCapsule target, float startDistance, float bodyGap)
    {
        Vector3 defender = Vector3.forward * startDistance;
        Vector3 attacker = Vector3.zero, sampledRoot = Vector3.zero;
        List<string> points = new();
        foreach (GuardFrame frame in frames)
        {
            Vector3 offsetBefore = attacker - sampledRoot;
            attacker += KnockBackPolicy.ClampAdvance(frame.root.position - sampledRoot, defender - attacker, bodyGap);
            sampledRoot = frame.root.position;
            Vector3 offsetAfter = attacker - sampledRoot;

            // 샘플 안에서의 선후는 알 수 없으므로 첫 접촉 샘플의 판정점을 모두 표시합니다.
            foreach (var (path, from, to) in frame.blades)
            {
                Sweep shifted = new(path.from + Vector3.Lerp(offsetBefore, offsetAfter, from),
                    path.to + Vector3.Lerp(offsetBefore, offsetAfter, to), path.radius);
                if (target.Touches(shifted, defender) && !points.Contains(path.pointName))
                    points.Add(path.pointName);
            }
            if (points.Count > 0)
                return $"{frame.frame:0.##}f · {string.Join(", ", points)}";
        }
        return "미접촉";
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

        public TargetCapsule(Scene scene, GameObject target, CombatReachDatabase.Body body)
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
                if (!OverlapsXY(sweep, capsuleCenter))
                    continue;

                candidates.Add(sweep);
                maxDistance = Mathf.Max(maxDistance, Mathf.Max(sweep.from.z, sweep.to.z) + sweep.radius + radius + Mathf.Abs(capsuleCenter.z));
            }
            if (candidates.Count == 0)
                return new();

            int lastHitIndex = 0;
            return ScanContactBands(maxDistance, distance => TouchesAny(candidates, Vector3.forward * distance, ref lastHitIndex));
        }

        private bool TouchesAny(List<Sweep> candidates, Vector3 defenderPosition, ref int lastHitIndex)
        {
            if (Touches(candidates[lastHitIndex], defenderPosition))
                return true;

            for (int i = 0; i < candidates.Count; i++)
            {
                if (i != lastHitIndex && Touches(candidates[i], defenderPosition))
                {
                    lastHitIndex = i;
                    return true;
                }
            }
            return false;
        }

        private bool OverlapsXY(in Sweep blade, Vector3 center)
        {
            float limitX = radius + blade.radius + BoundsEpsilon;
            float limitY = halfHeight + blade.radius + BoundsEpsilon;
            return Mathf.Max(blade.from.x, blade.to.x) >= center.x - limitX && Mathf.Min(blade.from.x, blade.to.x) <= center.x + limitX
                && Mathf.Max(blade.from.y, blade.to.y) >= center.y - limitY && Mathf.Min(blade.from.y, blade.to.y) <= center.y + limitY;
        }

        public bool Touches(in Sweep blade, Vector3 defenderPosition)
        {
            Vector3 center = capsuleCenter + defenderPosition;
            float limitZ = radius + blade.radius + BoundsEpsilon;
            if (Mathf.Max(blade.from.z, blade.to.z) < center.z - limitZ || Mathf.Min(blade.from.z, blade.to.z) > center.z + limitZ || !OverlapsXY(blade, center))
                return false;

            return physicsScene.OverlapCapsule(blade.from - defenderPosition, blade.to - defenderPosition, blade.radius, hits, Physics.AllLayers, QueryTriggerInteraction.Collide) != 0;
        }
    }
}

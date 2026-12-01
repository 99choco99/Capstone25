using System;
using System.Collections.Generic;
using UnityEngine;

public static partial class CombatReachBaker
{
    private sealed class PlayerStrike
    {
        public PlayerAttackData attack;
        public GuardClip motion;
        public KnockbackSpec guard;
        public float limit;

        // 같은 프로필은 한 번에 튜닝한다. 프로필이 없으면 같은 공통 강도 프리셋끼리 비교한다.
        public bool SharesGuardWith(PlayerStrike other) => attack.ImpactProfile == other.attack.ImpactProfile
            && (attack.ImpactProfile != null || attack.ImpactLevel == other.attack.ImpactLevel);
    }

    private static string MeasurePlayerGuardChain(PreviewRig preview, TargetCapsule target, PlayerAttackData first,
        AnimationClip firstClip, float bodyGap, float startDistance, float scanDistance)
    {
        if (!(startDistance >= bodyGap) || float.IsInfinity(startDistance))
            return $"콤보 시작 거리는 몸이 겹치지 않는 {bodyGap:F3}m 이상으로 지정하세요.";
        if (!(scanDistance > 0f && scanDistance <= 10f))
            return "밀림 후보 탐색 끝은 0보다 크고 10m 이하여야 합니다.";

        List<PlayerStrike> chain = SamplePlayerChain(preview, first, firstClip);
        List<string> rows = new()
        {
            $"플레이어 일반 가드 연계 · 시작 {startDistance:F3}m · 가장 빠른 예약 입력",
            "정면·평지 / 이동 입력 없음 / 클립 원본 궤적 + 몸 간격 제한 + 가드 밀림. 락온 방향·거리 보정, 접촉 동반 이동, 전환 블렌드는 제외."
        };
        int hits = CountGuardContacts(chain, target, bodyGap, startDistance, null, 0f, rows);
        if (hits < chain.Count)
        {
            string link = hits == 0 ? "첫 타" : $"{hits}→{hits + 1}타";
            rows.Add($"현재 설정: {link} 미접촉 ({chain[hits].attack.name}) · 이후 미검사");
        }
        else rows.Add($"현재 설정: {hits}/{chain.Count}타 접촉");
        if (hits == 0)
            return string.Join("\n", rows) + "\n첫 접촉 전에는 가드 밀림이 없으므로 후보 탐색 제외.";

        // 한 번에 설정 하나만 바꿉니다. 마지막 타의 밀림은 후속 접촉에 영향을 주지 않습니다.
        List<PlayerStrike> checkedGroups = new();
        for (int i = 0; i < chain.Count - 1; i++)
        {
            PlayerStrike group = chain[i];
            if (group.attack.ImpactLevel == KnockBackLevel.None || group.guard.Duration <= 0f || checkedGroups.Exists(group.SharesGuardWith))
                continue;
            checkedGroups.Add(group);
            // 후보 거리당 한 번만 재생. 같은 결과로 각 타까지 연속으로 닿는 구간을 모두 읽습니다.
            Dictionary<float, int> contacts = new();
            int CountAt(float distance)
            {
                if (!contacts.TryGetValue(distance, out int count))
                    contacts[distance] = count = CountGuardContacts(chain, target, bodyGap, startDistance, group, distance, null);
                return count;
            }
            List<Band> bands = ScanContactBands(scanDistance, d => CountAt(d) == chain.Count, true);
            string name = group.attack.ImpactProfile != null ? group.attack.ImpactProfile.name : $"공통 {group.attack.ImpactLevel}";
            rows.Add($"{name} · 전 타격이 닿는 실효 밀림 후보: {FormatBands(bands)}");
            for (int required = i + 2; required < chain.Count; required++)
                rows.Add($"  1~{required}타까지: {FormatBands(ScanContactBands(scanDistance, d => CountAt(d) >= required, true))}");
            if (group.limit > 0f)
                rows.Add($"  현재 설정의 합산 상한: {group.limit:F3}m");
        }
        if (checkedGroups.Count > 0)
            rows.Add($"0~{scanDistance:F3}m / {DistanceStep:F3}m 간격 표본. 각 줄은 나머지 설정을 고정한 별도 실험입니다. 상한 밖 후보는 상한도 변경해야 적용됩니다.");
        return string.Join("\n", rows);
    }

    // 클립은 한 번씩만 샘플링하고, 다음 클립의 칼 궤적을 앞 클립의 마지막 위치·회전에 이어 붙입니다.
    private static List<PlayerStrike> SamplePlayerChain(PreviewRig preview, PlayerAttackData first, AnimationClip firstClip)
    {
        List<PlayerStrike> chain = new();
        HashSet<PlayerAttackData> visited = new();
        Pose start = Pose.identity;
        for (PlayerAttackData attack = first; attack != null; attack = attack.NextComboAttack)
        {
            if (!visited.Add(attack))
                throw new InvalidOperationException($"{attack.name}: NextComboAttack 순환 연결");
            if (!attack.CanGuard)
                throw new InvalidOperationException($"{attack.name}: 일반 가드 불가");

            float end = attack.RecoveryStartFrame;
            if (attack.NextComboAttack != null)
            {
                end = Mathf.Max(end, attack.comboStartFrame);
                if (end >= attack.totalFrames)
                    throw new InvalidOperationException($"{attack.name}: 공격 종료 전에 다음 타를 예약할 수 없습니다.");
            }
            GuardClip motion = new(end);
            SampleAttack(preview, attack, attack == first ? firstClip : null, motion);
            if (motion.Error != null)
                throw new InvalidOperationException(motion.Error);
            foreach (GuardFrame frame in motion.frames)
            {
                frame.root = new Pose(start.position + start.rotation * frame.root.position, start.rotation * frame.root.rotation);
                for (int b = 0; b < frame.blades.Count; b++)
                {
                    var (path, from, to) = frame.blades[b];
                    path.from = start.position + start.rotation * path.from;
                    path.to = start.position + start.rotation * path.to;
                    frame.blades[b] = (path, from, to);
                }
            }
            start = motion.frames[^1].root;
            var guard = CombatSettings.Current.Knockback.GetDefenderSpec(DefenseType.NormalGuard, attack.ImpactLevel, attack.ImpactProfile, out float limit);
            chain.Add(new PlayerStrike { attack = attack, motion = motion, guard = guard.LimitDistance(limit), limit = limit });
        }
        return chain;
    }

    // 두 위치와 진행 중인 밀림은 타격 사이에 초기화하지 않습니다. 다음 가드가 성립하면 새 충격으로 교체합니다.
    private static int CountGuardContacts(List<PlayerStrike> chain, TargetCapsule target, float bodyGap,
        float startDistance, PlayerStrike variedGroup, float candidateDistance, List<string> trace)
    {
        Vector3 defender = Vector3.forward * startDistance;
        Vector3 attacker = Vector3.zero, sampledRoot = Vector3.zero;
        KnockbackMotion push = new();
        for (int i = 0; i < chain.Count; i++)
        {
            PlayerStrike strike = chain[i];
            float previousTime = 0f;
            bool guarded = false;
            foreach (GuardFrame frame in strike.motion.frames)
            {
                // 원본 칼 궤적을 '실제 공격자 위치 - 이동 중인 수비자 위치' 기준으로 바꿉니다.
                Vector3 offsetBefore = attacker - sampledRoot - defender;
                defender += push.Step(frame.time - previousTime);
                previousTime = frame.time;
                attacker += KnockBackPolicy.ClampAdvance(frame.root.position - sampledRoot, defender - attacker, bodyGap);
                sampledRoot = frame.root.position;
                Vector3 offsetAfter = attacker - sampledRoot - defender;
                if (guarded) continue;

                foreach (var (blade, from, to) in frame.blades)
                {
                    Sweep relative = new(blade.from + Vector3.Lerp(offsetBefore, offsetAfter, from),
                        blade.to + Vector3.Lerp(offsetBefore, offsetAfter, to), blade.radius);
                    if (!target.Touches(relative, Vector3.zero)) continue;

                    guarded = true;
                    KnockbackSpec guard = strike.guard;
                    if (variedGroup != null && strike.SharesGuardWith(variedGroup) && strike.attack.ImpactLevel != KnockBackLevel.None)
                        guard = new KnockbackSpec(candidateDistance, guard.Duration, guard.MovementCurve);
                    trace?.Add($"{i + 1}타 {strike.attack.name}: {frame.frame:F1}f 접촉 · 가드 밀림 설정 {guard.Distance:F3}m");
                    push.Ready(defender - attacker, guard);
                    break;
                }
            }
            if (!guarded) return i;
        }
        return chain.Count;
    }
}

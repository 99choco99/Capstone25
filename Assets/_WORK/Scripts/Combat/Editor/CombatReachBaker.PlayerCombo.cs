using System;
using System.Collections.Generic;
using UnityEngine;

public static partial class CombatReachBaker
{
    private sealed class PlayerStrike
    {
        public PlayerAttackData attack;
        public float targetGap;
        public GuardClip motion;
        public KnockbackSpec guard;
    }

    private static string MeasurePlayerGuardChain(PreviewRig preview, TargetCapsule target, PlayerAttackData first,
        AnimationClip firstClip, float firstAttackGap, float bodyGap, float startGap, float scanDistance)
    {
        if (!(startGap >= bodyGap) || float.IsInfinity(startGap))
            return $"콤보 시작 거리는 몸이 겹치지 않는 {bodyGap:F3}m 이상으로 지정하세요.";
        if (!(scanDistance > 0f && scanDistance <= 10f))
            return "밀림 후보 탐색 끝은 0보다 크고 10m 이하여야 합니다.";

        List<PlayerStrike> chain = SamplePlayerChain(preview, first, firstClip, firstAttackGap);
        List<string> rows = new()
        {
            $"플레이어 일반 가드 연계 · 시작 {startGap:F3}m · 가장 빠른 예약 입력",
            "정면·평지 / 이동 입력 없음 / 클립 원본 궤적 + 몸 간격 제한 + 가드 밀림. 락온 방향·거리 보정, 접촉 동반 이동, 전환 블렌드는 제외."
        };
        int hits = CountGuardContacts(chain, target, bodyGap, startGap, null, 0f, rows);
        if (hits < chain.Count)
        {
            string link = hits == 0 ? "첫 타" : $"{hits}→{hits + 1}타";
            rows.Add($"현재 설정: {link} 미접촉 ({chain[hits].attack.name}) · 이후 미검사");
        }
        else rows.Add($"현재 설정: {hits}/{chain.Count}타 접촉");
        if (hits == 0)
            return string.Join("\n", rows) + "\n첫 접촉 전에는 가드 밀림이 없으므로 후보 탐색 제외.";

        // 한 번에 설정 하나만 바꿉니다. 마지막 타의 밀림은 후속 접촉에 영향을 주지 않습니다.
        HashSet<ImpactLevel> checkedGroups = new();
        for (int i = 0; i < chain.Count - 1; i++)
        {
            PlayerStrike group = chain[i];
            ImpactLevel impact = group.attack.ImpactLevel;
            if (impact == ImpactLevel.None || group.guard.Duration <= 0f || !checkedGroups.Add(impact))
                continue;
            // 후보 거리당 한 번만 재생. 같은 결과로 각 타까지 연속으로 닿는 구간을 모두 읽습니다.
            Dictionary<float, int> contacts = new();
            int CountAt(float distance)
            {
                if (!contacts.TryGetValue(distance, out int count))
                    contacts[distance] = count = CountGuardContacts(chain, target, bodyGap, startGap, impact, distance, null);
                return count;
            }
            List<Band> bands = ScanContactBands(scanDistance, d => CountAt(d) == chain.Count, true);
            rows.Add($"공통 {group.attack.ImpactLevel} · 전 타격이 닿는 실효 밀림 후보: {FormatBands(bands)}");
            for (int required = i + 2; required < chain.Count; required++)
                rows.Add($"  1~{required}타까지: {FormatBands(ScanContactBands(scanDistance, d => CountAt(d) >= required, true))}");
        }
        if (checkedGroups.Count > 0)
            rows.Add($"0~{scanDistance:F3}m / {DistanceStep:F3}m 간격 표본. 각 줄은 나머지 설정을 고정한 별도 실험입니다.");
        return string.Join("\n", rows);
    }

    // 중간 타격부터 측정해도 막타 다음 간격은 실제 평타 첫타를 기준으로 한다.
    private static List<PlayerStrike> SamplePlayerChain(PreviewRig preview, PlayerAttackData first, AnimationClip firstClip, float firstAttackGap)
    {
        List<PlayerStrike> chain = new();
        HashSet<PlayerAttackData> visited = new();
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
            GuardClip motion = new(end, chain.Count > 0 ? chain[^1].motion : null);
            SampleAttack(preview, attack, attack == first ? firstClip : null, motion);
            if (motion.Error != null)
                throw new InvalidOperationException(motion.Error);
            KnockbackSpec guard = CombatSettings.Current.GetGuardKnockbackEditor(attack);
            float targetGap = attack.ImpactLevel == ImpactLevel.Heavy ? 0f
                : KnockbackPolicy.GetTargetGap(attack.TargetGap, firstAttackGap);
            chain.Add(new PlayerStrike { attack = attack, targetGap = targetGap, motion = motion, guard = guard });
        }
        return chain;
    }

    // 두 위치와 진행 중인 밀림은 타격 사이에 초기화하지 않습니다. 다음 가드가 성립하면 새 충격으로 교체합니다.
    private static int CountGuardContacts(List<PlayerStrike> chain, TargetCapsule target, float bodyGap,
        float startGap, ImpactLevel? variedImpact, float candidateDistance, List<string> trace)
    {
        GuardExchange exchange = new(target, bodyGap, startGap);
        for (int i = 0; i < chain.Count; i++)
        {
            PlayerStrike strike = chain[i];
            GuardFrame contact = exchange.StepUntilContact(strike.motion.frames, out int contactIndex);
            if (contact == null) return i;

            // 후보 탐색은 닿은 타수만 필요하다. 막타가 닿은 뒤의 밀림은 결과를 바꾸지 않는다.
            if (trace == null && i == chain.Count - 1) return chain.Count;

            KnockbackSpec guard;
            if (strike.attack.ImpactLevel == variedImpact)
                guard = new KnockbackSpec(candidateDistance, strike.guard.Duration);
            else
            {
                float contactGap = exchange.ContactGap;
                guard = KnockbackPolicy.CalcKnockbackDistance(strike.guard, contactGap, strike.targetGap);
                trace?.Add($"{i + 1}타 {strike.attack.name}: {contact.frame:F1}f 접촉 · {DescribeGuardKnockback(contactGap, strike.targetGap, guard)}");
            }
            exchange.BeginKnockback(guard);
            exchange.FinishClip(strike.motion.frames, contactIndex);
        }
        return chain.Count;
    }
}

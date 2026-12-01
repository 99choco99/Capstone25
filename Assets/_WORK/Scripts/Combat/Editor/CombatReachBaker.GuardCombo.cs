using System;
using System.Collections.Generic;
using UnityEngine;

public static partial class CombatReachBaker
{
    /// <summary>일반 가드 후 후보 동작. 가드 전용 후속 동작이 없으면 기본 콤보를 사용</summary>
    private static EnemyAttackData GetGuardFollowUp(EnemyAttackData first)
    {
        if (first == null || !first.CanGuard || !first.HasHitWindow)
            return null;

        return first.NextAttackIfBlocked ?? first.NextComboAttack;
    }

    /// <summary>일반 가드 밀림 설정을 표시. 측정할 후속타가 있으면 접촉과 밀림 후보도 계산</summary>
    private static string MeasureGuardResponse(PreviewRig preview, TargetCapsule targetCapsule, AttackData first, EnemyAttackData next, GuardClip opening)
    {
        if (!first.CanGuard)
            return "일반 가드: 불가";

        KnockbackSpec guard = CombatSettings.Current.Knockback.GetDefenderSpec(DefenseType.NormalGuard, first.ImpactLevel, first.ImpactProfile, out float limit);
        guard = guard.LimitDistance(limit);
        string guardSummary = $"일반 가드 밀림 설정: {guard.Distance:F3}m / {guard.Duration:F3}초";
        if (first is not EnemyAttackData enemyAttack)
            return guardSummary;
        if (next == null)
            return $"{guardSummary}\n가드 후속 동작: 없음";

        guardSummary += $"\n가드 후속 동작: {next.name}";
        if (opening == null)
            return $"{guardSummary} (접촉 측정 제외)";
        if (opening.Error != null)
            return $"{guardSummary}\n{opening.Error}";

        GuardClip followUpMotion = new();
        try { SampleAttack(preview, next, null, followUpMotion); }
        catch (InvalidOperationException error) { return $"{guardSummary}\n{error.Message}"; }
        if (followUpMotion.Error != null)
            return $"{guardSummary}\n{followUpMotion.Error}";

        List<string> rows = new()
        {
            guardSummary,
            $"콤보 연결 {opening.stopFrame:F1}f · 2타 첫 타격창만 검사 (추가 거리 보정 제외)"
        };

        GuardFrame comboStartFrame = opening.frames[^1];
        float[] startDistances = { enemyAttack.StartMinDistance, enemyAttack.PreferredStartDistance, enemyAttack.StartMaxDistance };
        HashSet<float> checkedGaps = new();

        foreach (float gap in startDistances)
        {
            if (!checkedGaps.Add(gap))
                continue;

            Vector3 defenderPosition = Vector3.forward * gap;
            GuardFrame firstGuardContact = opening.FindFirstContact(targetCapsule, defenderPosition);
            if (firstGuardContact == null)
            {
                rows.Add($"시작 {gap:F3}m: 1타 미접촉");
                continue;
            }

            Vector3 pushDirection = Vector3.ProjectOnPlane(defenderPosition - firstGuardContact.root.position, Vector3.up).normalized;
            List<(GuardFrame sample, Sweep sweep, Vector3 shiftFrom, Vector3 shiftTo)> followUpBlades = BuildFollowUpBlades(followUpMotion, comboStartFrame, firstGuardContact, pushDirection, guard);

            GuardFrame followUpContact = FindFollowUpContact(followUpBlades, targetCapsule, defenderPosition, guard.Distance);
            // 상한이 없으면 끝 거리를 추정하지 않고, 현재 넉백에서의 접촉만 표시합니다.
            string knockbackCandidates = "상한 없음 (탐색 제외)";
            if (limit > 0f)
            {
                float scanLimit = guard.Duration > 0f && pushDirection != Vector3.zero ? limit : 0f;
                List<Band> knockbackRanges = ScanContactBands(scanLimit,
                    distance => FindFollowUpContact(followUpBlades, targetCapsule, defenderPosition, distance) != null,
                    true);
                knockbackCandidates = FormatBands(knockbackRanges);
            }

            string contact = "보정 없이 미접촉";
            if (followUpContact != null)
            {
                // 1타의 남은 시간과 2타가 시작된 뒤의 경과 시간을 합칩니다.
                float secondsAfterGuard = comboStartFrame.time - firstGuardContact.time + followUpContact.time;
                contact = $"약 {secondsAfterGuard:F3}초 뒤 접촉 ({followUpContact.frame:F1}f)";
            }
            rows.Add($"시작 {gap:F3}m: 가드 {firstGuardContact.frame:F1}f → 2타 {contact} · 밀림 후보: {knockbackCandidates}");
        }
        return string.Join("\n", rows);
    }

    // 넉백 진행률은 거리와 선형 비례하므로, 시작 거리마다 단위(1m) 밀림 곡선을 한 번만 계산해 재사용합니다.
    private static List<(GuardFrame sample, Sweep sweep, Vector3 shiftFrom, Vector3 shiftTo)> BuildFollowUpBlades(GuardClip followUpMotion, GuardFrame comboStartFrame, GuardFrame firstGuardContact, Vector3 direction, KnockbackSpec guard)
    {
        KnockbackMotion motion = new();
        motion.Ready(direction, new KnockbackSpec(1f, guard.Duration, guard.MovementCurve));
        Vector3 unitOffset = motion.Step(comboStartFrame.time - firstGuardContact.time);
        float previousTime = 0f;

        List<(GuardFrame sample, Sweep sweep, Vector3 shiftFrom, Vector3 shiftTo)> blades = new();
        foreach (GuardFrame frame in followUpMotion.frames)
        {
            Vector3 previousOffset = unitOffset;
            unitOffset += motion.Step(frame.time - previousTime);
            previousTime = frame.time;

            foreach ((Sweep path, float startRatio, float endRatio) in frame.blades)
            {
                Sweep worldSweep = new(comboStartFrame.root.position + comboStartFrame.root.rotation * path.from, comboStartFrame.root.position + comboStartFrame.root.rotation * path.to, path.radius);
                blades.Add((frame, worldSweep, Vector3.Lerp(previousOffset, unitOffset, startRatio), Vector3.Lerp(previousOffset, unitOffset, endRatio)));
            }
        }
        return blades;
    }

    private static GuardFrame FindFollowUpContact(List<(GuardFrame sample, Sweep sweep, Vector3 shiftFrom, Vector3 shiftTo)> blades, TargetCapsule targetCapsule, Vector3 defenderPosition, float distance)
    {
        for (int i = 0; i < blades.Count; i++)
        {
            (GuardFrame sample, Sweep sweep, Vector3 shiftFrom, Vector3 shiftTo) = blades[i];
            Sweep relative = new(sweep.from - shiftFrom * distance, sweep.to - shiftTo * distance, sweep.radius);
            if (targetCapsule.Touches(relative, defenderPosition))
                return sample;
        }
        return null;
    }

    private sealed class GuardFrame
    {
        public float frame, time;
        public Pose root;
        public readonly List<(Sweep path, float startRatio, float endRatio)> blades = new();
    }

    private sealed class GuardClip
    {
        public readonly float stopFrame;
        public readonly List<GuardFrame> frames = new();
        public string Error { get; private set; }

        public GuardClip(float stopFrame = 0f) => this.stopFrame = stopFrame;

        public float GetEndFrame(AttackData attack, AnimationClip clip)
        {
            const float frameTolerance = 0.001f;
            float targetEnd = stopFrame > 0f ? Mathf.Max(attack.RecoveryStartFrame, stopFrame) : GetFirstHitWindowEndFrame(attack);
            if (targetEnd <= clip.length * AttackData.FrameRate + frameTolerance)
                return targetEnd;

            Error = $"{attack.name}: 연결 프레임이 클립 길이를 넘습니다.";
            return attack.RecoveryStartFrame;
        }

        public void RecordFrame(float frame, Pose rootPose, AttackData attack, float clipLength, float clipStep)
        {
            float previousTime = frames.Count == 0 ? 0f : frames[^1].time;
            float progress = (frame / AttackData.FrameRate - clipStep) / clipLength;
            float speed = attack.AnimationSpeed;
            if (attack is EnemyAttackData enemyAttack)
                speed *= enemyAttack.GetPlaySpeed(progress);
            frames.Add(new GuardFrame { frame = frame, time = previousTime + clipStep / speed, root = rootPose });
        }

        public void AddBlade(Sweep sweep, float startRatio, float endRatio) =>
            frames[^1].blades.Add((sweep, startRatio, endRatio));

        public GuardFrame FindFirstContact(TargetCapsule targetCapsule, Vector3 defenderPosition)
        {
            foreach (GuardFrame frame in frames)
                for (int i = 0; i < frame.blades.Count; i++)
                    if (targetCapsule.Touches(frame.blades[i].path, defenderPosition))
                        return frame;
            return null;
        }

        private static float GetFirstHitWindowEndFrame(AttackData attack)
        {
            float firstEnd = 0f;
            if (attack is EnemyAttackData enemyAttack && enemyAttack.HasHitWindow)
                foreach (AttackHitWindow window in enemyAttack.hitWindows)
                    if (window != null && window.Includes(window.startFrame, window.weapon) && Mathf.Approximately(window.startFrame, enemyAttack.ActiveStartFrame))
                        firstEnd = Mathf.Max(firstEnd, window.endFrame);
            return firstEnd > 0f ? firstEnd : attack.RecoveryStartFrame;
        }
    }
}

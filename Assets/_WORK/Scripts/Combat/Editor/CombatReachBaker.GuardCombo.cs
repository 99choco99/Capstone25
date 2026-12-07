using System;
using System.Collections.Generic;
using UnityEngine;

public static partial class CombatReachBaker
{
    /// <summary>첫 타가 가드됐을 때 접촉을 측정할 다음 콤보 동작. AI의 연계 여부는 판단하지 않는다.</summary>
    private static EnemyAttackData GetNextAttackAfterGuard(EnemyAttackData first)
    {
        if (first == null || !first.CanGuard || !first.HasHitWindow)
            return null;

        return first.NextComboAttack;
    }

    /// <summary>일반 가드 밀림 설정을 표시. 측정할 후속타가 있으면 접촉과 밀림 후보도 계산</summary>
    private static string MeasureGuardResponse(PreviewRig preview, TargetCapsule targetCapsule, AttackData first, EnemyAttackData next, GuardClip opening,
        float bodyGap, float firstAttackGap, float scanDistance)
    {
        if (!first.CanGuard)
            return "일반 가드: 불가";

        KnockbackSpec guard = CombatSettings.Current.GetGuardKnockbackEditor(first);
        string guardSummary = $"일반 가드 설정: {first.ImpactLevel} · 밀림 시간 {guard.Duration:F3}초";
        if (first.ImpactLevel == ImpactLevel.Heavy)
            guardSummary += $"\n강공격 고정 밀림: {guard.Distance:F3}m";
        else if (guard.Duration > 0f)
            guardSummary += $"\n후속타 거리가 없으면 플레이어 첫타의 대표 시작 거리({firstAttackGap:F4}m)를 쓴다. 목표 또는 접촉 거리가 유효하지 않으면 밀지 않는다.";
        if (first is not EnemyAttackData enemyAttack)
            return guardSummary;
        if (next == null)
            return $"{guardSummary}\n설정된 후속 동작: 없음";

        guardSummary += $"\n설정된 후속 동작: {next.name}";
        if (opening == null)
            return $"{guardSummary} (접촉 측정 제외)";
        if (opening.Error != null)
            return $"{guardSummary}\n{opening.Error}";

        GuardClip nextAttackMotion = new(previous: opening);
        try { SampleAttack(preview, next, null, nextAttackMotion); }
        catch (InvalidOperationException error) { return $"{guardSummary}\n{error.Message}"; }
        if (nextAttackMotion.Error != null)
            return $"{guardSummary}\n{nextAttackMotion.Error}";

        List<string> rows = new()
        {
            guardSummary,
            $"후속타를 {opening.stopFrame:F1}f에 재생한다고 가정합니다. AI가 실제로 연계할지는 검사하지 않습니다.",
            "각 동작의 첫 타격창 검사 (몸 간격 제한·가드 밀림 적용, 락온 보정·접촉 동반 이동·전환 블렌드 제외)"
        };

        GuardFrame comboStartFrame = opening.frames[^1];
        float targetGap = first.ImpactLevel == ImpactLevel.Heavy ? 0f
            : KnockbackPolicy.GetTargetGap(next.defaultStartDistance, firstAttackGap);
        float[] startGaps = { enemyAttack.StartMinDistance, enemyAttack.defaultStartDistance, enemyAttack.StartMaxDistance };
        HashSet<float> checkedGaps = new();

        foreach (float gap in startGaps)
        {
            if (!checkedGaps.Add(gap))
                continue;

            if (gap < bodyGap)
            {
                rows.Add($"시작 {gap:F3}m: 시작 시 몸 겹침");
                continue;
            }
            GuardExchange openingExchange = new(targetCapsule, bodyGap, gap);
            GuardFrame firstGuardContact = openingExchange.StepUntilContact(opening.frames, out int contactIndex);
            if (firstGuardContact == null)
            {
                rows.Add($"시작 {gap:F3}m: 1타 미접촉");
                continue;
            }

            float contactGap = openingExchange.ContactGap;
            KnockbackSpec contactKnockback = KnockbackPolicy.CalcKnockbackDistance(guard, contactGap, targetGap);

            GuardFrame secondContact = FindSecondContact(contactKnockback.Distance);
            // 후보 탐색 끝은 측정 창에서 정한다. 실제 넉백 거리를 제한하는 값이 아니다.
            float scanEnd = guard.Duration > 0f && contactGap > 0f ? scanDistance : 0f;
            List<Band> knockbackRanges = ScanContactBands(scanEnd, distance => FindSecondContact(distance) != null, true);

            string contact = "보정 없이 미접촉";
            if (secondContact != null)
            {
                // 1타의 남은 시간과 2타가 시작된 뒤의 경과 시간을 합칩니다.
                float secondsAfterGuard = comboStartFrame.time - firstGuardContact.time + secondContact.time;
                contact = $"약 {secondsAfterGuard:F3}초 뒤 접촉 ({secondContact.frame:F1}f)";
            }
            rows.Add($"시작 {gap:F3}m: 가드 {firstGuardContact.frame:F1}f · {DescribeGuardKnockback(contactGap, targetGap, contactKnockback)} → 후속타 재생 시 {contact} · 실효 밀림 후보 (0~{scanEnd:F3}m 탐색): {FormatBands(knockbackRanges)}");

            // 모든 후보는 동일한 첫 접촉 자세에서 출발한다. 밀림에 따라 허용되는 다음 발걸음도 달라진다.
            GuardFrame FindSecondContact(float knockbackDistance)
            {
                GuardExchange exchange = openingExchange;
                exchange.BeginKnockback(new KnockbackSpec(knockbackDistance, guard.Duration));
                exchange.FinishClip(opening.frames, contactIndex);
                return exchange.StepUntilContact(nextAttackMotion.frames, out _);
            }
        }
        return string.Join("\n", rows);
    }

    // 거리는 두 캐릭터의 수평 중심 간격이다. 여기서는 계산된 밀림 거리와 그 근거만 표시한다.
    private static string DescribeGuardKnockback(float contactGap, float targetGap, KnockbackSpec knockbackSpec)
    {
        string target = targetGap > 0f ? $"목표 {targetGap:F3}m" : "목표 간격 없음";
        float distance = knockbackSpec.Duration > 0f ? knockbackSpec.Distance : 0f;
        return $"접촉 간격 {contactGap:F3}m · {target} · 가드 밀림 {distance:F3}m";
    }

    // 각 표본에서 수비자의 밀림 → 공격자의 전진 제한 → 칼과 몸의 접촉 순으로 검사한다.
    private struct GuardExchange
    {
        private readonly TargetCapsule target;
        private readonly float bodyGap;
        private Vector3 attacker, defender;
        private Vector3 sampledRoot;
        private Vector3 offsetBefore, offsetAfter;
        private KnockbackCalculator knockbackCalculator;

        public GuardExchange(TargetCapsule target, float bodyGap, float startGap) : this()
        {
            this.target = target;
            this.bodyGap = bodyGap;
            defender = Vector3.forward * startGap;
            offsetAfter = -defender;
        }

        public Vector3 ToDefender => defender - attacker;
        public float ContactGap => Vector3.ProjectOnPlane(ToDefender, Vector3.up).magnitude;

        public void BeginKnockback(KnockbackSpec spec)
        {
            knockbackCalculator ??= new KnockbackCalculator();
            knockbackCalculator.Begin(ToDefender, spec);
        }

        public void Step(GuardFrame frame)
        {
            offsetBefore = offsetAfter;
            if (knockbackCalculator != null)
                defender += knockbackCalculator.Step(frame.deltaTime);
            attacker += ClampForwardMovement(frame.root.position - sampledRoot, ToDefender, bodyGap);
            sampledRoot = frame.root.position;
            offsetAfter = attacker - sampledRoot - defender;
        }

        // 첫 접촉 직후의 위치에서 멈춘다. 첫타라면 이 시점부터 밀림 후보를 각각 시험한다.
        public GuardFrame StepUntilContact(List<GuardFrame> frames, out int index)
        {
            for (index = 0; index < frames.Count; index++)
            {
                GuardFrame frame = frames[index];
                Step(frame);
                if (Touches(frame)) return frame;
            }
            return null;
        }

        // 이 타격의 가드는 이미 성립했다. 남은 시간 동안 두 캐릭터의 위치만 갱신해 다음 클립으로 넘긴다.
        public void FinishClip(List<GuardFrame> frames, int contactIndex)
        {
            for (int i = contactIndex + 1; i < frames.Count; i++)
                Step(frames[i]);
        }

        private bool Touches(GuardFrame frame)
        {
            foreach (var (path, from, to) in frame.blades)
                if (Touches(path, from, to)) return true;
            return false;
        }

        public bool Touches(Sweep path, float from, float to)
        {
            Vector3 start = path.from + Vector3.Lerp(offsetBefore, offsetAfter, from);
            Vector3 end = path.to + Vector3.Lerp(offsetBefore, offsetAfter, to);
            return target.Touches(new Sweep(start, end, path.radius));
        }
    }

    /// <summary>상대가 실제로 밀린 위치를 기준으로, 몸이 겹치는 전진량만 잘라낸다.</summary>
    private static Vector3 ClampForwardMovement(Vector3 deltaPosition, Vector3 targetOffset, float minGap)
    {
        targetOffset.y = 0f;
        float currentGap = targetOffset.magnitude;
        if (currentGap < 0.0001f || minGap <= 0f)
            return deltaPosition;

        Vector3 direction = targetOffset / currentGap;
        float forwardDistance = Vector3.Dot(deltaPosition, direction);
        float allowedForwardDistance = Mathf.Max(0f, currentGap - minGap);
        if (forwardDistance <= allowedForwardDistance)
            return deltaPosition;

        return deltaPosition - direction * (forwardDistance - allowedForwardDistance);
    }

    private sealed class GuardFrame
    {
        public float frame, time, deltaTime;
        public Pose root;
        public readonly List<(Sweep path, float startRatio, float endRatio)> blades = new();
    }

    private sealed class GuardClip
    {
        public readonly float stopFrame;
        public readonly List<GuardFrame> frames = new();
        private readonly Pose clipStart;
        public string Error { get; private set; }

        // 이전 클립 끝에 이번 클립을 한 번만 이어 붙인다. 밀림 후보가 달라도 원본 칼 궤적은 같다.
        public GuardClip(float stopFrame = 0f, GuardClip previous = null)
        {
            this.stopFrame = stopFrame;
            clipStart = previous != null ? previous.frames[^1].root : Pose.identity;
        }

        public float GetEndFrame(AttackData attack, AnimationClip clip)
        {
            const float frameMargin = 0.001f;
            float targetEnd = stopFrame > 0f ? Mathf.Max(attack.RecoveryStartFrame, stopFrame) : GetFirstHitWindowEndFrame(attack);
            if (targetEnd <= clip.length * AttackData.FrameRate + frameMargin)
                return targetEnd;

            Error = $"{attack.name}: 연결 프레임이 클립 길이를 넘습니다.";
            return attack.RecoveryStartFrame;
        }

        public void RecordFrame(float frame, Pose rootPose, AttackData attack, float clipLength, float clipStep)
        {
            float previousTime = frames.Count == 0 ? 0f : frames[^1].time;
            float progress = (frame / AttackData.FrameRate - clipStep) / clipLength;
            float speed = attack is EnemyAttackData enemyAttack ? enemyAttack.GetPlaySpeed(progress) : attack.AnimationSpeed;
            float time = previousTime + clipStep / speed;
            frames.Add(new GuardFrame { frame = frame, time = time, deltaTime = time - previousTime, root = rootPose.GetTransformedBy(clipStart) });
        }

        public void AddBlade(Sweep sweep, float startRatio, float endRatio)
        {
            sweep.from = clipStart.position + clipStart.rotation * sweep.from;
            sweep.to = clipStart.position + clipStart.rotation * sweep.to;
            frames[^1].blades.Add((sweep, startRatio, endRatio));
        }

        private static float GetFirstHitWindowEndFrame(AttackData attack)
        {
            float firstEnd = 0f;
            if (attack is EnemyAttackData enemyAttack && enemyAttack.HasHitWindow)
            {
                float firstHitFrame = enemyAttack.ActiveStartFrame;
                foreach (AttackHitWindow window in enemyAttack.hitWindows)
                    if (window != null && window.Includes(window.startFrame, window.weapon) && Mathf.Approximately(window.startFrame, firstHitFrame))
                        firstEnd = Mathf.Max(firstEnd, window.endFrame);
            }
            return firstEnd > 0f ? firstEnd : attack.RecoveryStartFrame;
        }
    }
}

using System;
using System.Collections.Generic;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using UnityEngine.SceneManagement;

public static partial class CombatReachBaker
{
    private const int SamplesPerSecond = 120;
    private const float SampleStep = 1f / SamplesPerSecond;

    //============ 칼의 경로와 모션 전진량 ============

    /// <summary>타격창 안에서 칼이 지나간 경로를 기록. 가드 후속타를 잴 때는 첫 타격창의 접촉 시점도 기록</summary>
    private static List<Sweep> SampleAttack(PreviewRig preview, AttackData entry, AnimationClip entryClip = null,
        GuardClip guardClip = null, List<GuardFrame> contactFrames = null)
    {
        List<Sweep> sweeps = new();
        preview.ResetPose();
        Pose rootPose = Pose.identity;
        Animator animator = preview.animator;

        HashSet<AttackData> visited = new();
        AttackData attack = entry;
        while (attack != null && visited.Add(attack))
        {
            AnimationClip clip = (attack == entry ? entryClip : null) ?? ResolveClip(preview.controller, attack.animationStateName);
            if (attack.ActiveStartFrame < 0f || attack.RecoveryStartFrame <= attack.ActiveStartFrame || attack.RecoveryStartFrame / AttackData.FrameRate > clip.length + SampleStep)
                throw new InvalidOperationException($"{attack.name}: 타격창 프레임 오류");

            EnemyAttackData enemyAttack = attack as EnemyAttackData;
            List<WeaponPoint> points = preview.GetWeaponPoints(attack);
            float endFrame = guardClip != null ? guardClip.GetEndFrame(attack, clip) : GetSampleEndFrame(attack);
            PlayableGraph graph = PlayableGraph.Create("CombatReachBake");
            try
            {
                PlaySampleClip(graph, animator, clip, "Reach");
                graph.Evaluate(0f);
                preview.SetPose(rootPose);

                Vector3[] previousPositions = new Vector3[points.Count];
                for (int i = 0; i < points.Count; i++)
                    previousPositions[i] = points[i].transform.position;

                const float framesPerStep = SampleStep * AttackData.FrameRate;
                int steps = Mathf.CeilToInt(endFrame / framesPerStep);
                for (int step = 1; step <= steps; step++)
                {
                    float previousFrame = (step - 1) * framesPerStep;
                    // 소수 프레임으로 예약한 연계는 다음 샘플로 반올림하지 않고 그 자세에서 넘깁니다.
                    float frame = guardClip != null && attack is PlayerAttackData ? Mathf.Min(step * framesPerStep, endFrame) : step * framesPerStep;
                    float clipStep = (frame - previousFrame) / AttackData.FrameRate;
                    graph.Evaluate(clipStep);

                    rootPose.position += animator.deltaPosition;
                    rootPose.rotation *= animator.deltaRotation;
                    preview.SetPose(rootPose);

                    guardClip?.RecordFrame(frame, rootPose, attack, clip.length, clipStep);
                    GuardFrame contactFrame = null;
                    if (contactFrames != null)
                    {
                        contactFrame = new GuardFrame { frame = frame, root = rootPose };
                        contactFrames.Add(contactFrame);
                    }
                    RecordBladeSweeps(points, previousPositions, sweeps, attack, guardClip, previousFrame, frame, contactFrame);
                }
            }
            finally
            {
                if (graph.IsValid())
                    graph.Destroy();
            }

            if (attack.HasHitWindow || enemyAttack == null || enemyAttack.RequireContactForCombo)
                break;
            attack = enemyAttack.NextComboAttack;
        }
        return sweeps;
    }

    private static void RecordBladeSweeps(List<WeaponPoint> points, Vector3[] previousPositions, List<Sweep> sweeps, AttackData attack,
        GuardClip guardClip, float previousFrame, float frame, GuardFrame contactFrame)
    {
        for (int i = 0; i < points.Count; i++)
        {
            Vector3 previous = previousPositions[i];
            Vector3 current = points[i].transform.position;
            (float start, float end)[] windows = points[i].windows;
            for (int w = 0; w < windows.Length; w++)
            {
                (float start, float end) = windows[w];
                if (previousFrame >= end || frame < start)
                    continue;

                float startRatio = Mathf.InverseLerp(previousFrame, frame, start);
                float endRatio = Mathf.InverseLerp(previousFrame, frame, end);
                Vector3 from = startRatio > 0f ? Vector3.Lerp(previous, current, startRatio) : previous;
                Vector3 to = endRatio < 1f ? Vector3.Lerp(previous, current, endRatio) : current;
                Sweep sweep = new(from, to, points[i].radius) { pointName = points[i].label };
                sweeps.Add(sweep);
                contactFrame?.blades.Add((sweep, startRatio, endRatio));
                if (guardClip != null && start == attack.ActiveStartFrame)
                    guardClip.AddBlade(sweep, startRatio, endRatio);
            }
            previousPositions[i] = current;
        }
    }

    /// <summary>원본 모션의 프레임별 전진량을 누적합니다. 뒤로 간 거리는 음수로 반영합니다.</summary>
    private static CombatReachDatabase.Advance SampleAdvance(PreviewRig preview, AttackData attack, AnimationClip clip)
    {
        Animator animator = preview.animator;
        float duration = Mathf.Min(clip.length, attack.totalFrames / AttackData.FrameRate);
        int steps = Mathf.CeilToInt(duration / SampleStep);
        if (steps < 1)
            throw new InvalidOperationException($"{attack.name}: 전진량을 측정할 클립 길이가 없습니다.");

        CombatReachDatabase.Advance advance = new()
        {
            attack = attack,
            lastFrame = duration * AttackData.FrameRate,
            forward = new float[steps + 1]
        };
        PlayableGraph graph = PlayableGraph.Create("AttackAdvanceBake");
        try
        {
            preview.ResetPose();
            Pose rootPose = Pose.identity;
            PlaySampleClip(graph, animator, clip, "Advance");
            graph.Evaluate(0f);
            preview.SetPose(rootPose);
            float step = duration / steps;
            for (int i = 1; i <= steps; i++)
            {
                graph.Evaluate(step);
                Vector3 delta = animator.deltaPosition;
                Vector3 forward = Vector3.ProjectOnPlane(rootPose.rotation * Vector3.forward, Vector3.up).normalized;
                float distance = Vector3.Dot(delta, forward);
                advance.forward[i] = advance.forward[i - 1] + distance;
                rootPose.position += delta;
                rootPose.rotation *= animator.deltaRotation;
                preview.SetPose(rootPose);
            }
        }
        finally
        {
            if (graph.IsValid())
                graph.Destroy();
        }
        return advance;
    }

    private struct WeaponPoint
    {
        public Transform transform;
        public string label;
        public float radius;
        public (float start, float end)[] windows;
    }

    private static float GetSampleEndFrame(AttackData attack)
    {
        if (attack.HasHitWindow || attack is not EnemyAttackData enemy)
            return attack.RecoveryStartFrame;

        float speed = enemy.AnimationSpeed * enemy.GetPlaySpeed(1f);
        float comboFrame = enemy.NextComboStartFrame > 0f ? enemy.NextComboStartFrame : enemy.totalFrames - AttackData.FrameRate * speed * AnimationController.AttackTransitionDuration;
        return Mathf.Max(enemy.RecoveryStartFrame, comboFrame);
    }

    private static (float start, float end)[] GetHitWindows(AttackData attack, WeaponSlot slot)
    {
        if (!attack.HasHitWindow)
            return Array.Empty<(float start, float end)>();
        if (attack is not EnemyAttackData enemyAttack)
            return new[] { (attack.ActiveStartFrame, attack.RecoveryStartFrame) };

        List<(float start, float end)> windows = new(enemyAttack.hitWindows.Length);
        foreach (AttackHitWindow window in enemyAttack.hitWindows)
            if (window != null && window.Includes(window.startFrame, slot))
                windows.Add((window.startFrame, window.endFrame));
        return windows.Count > 0 ? windows.ToArray() : Array.Empty<(float start, float end)>();
    }

    //============ 클립과 미리보기 모델 ============

    public static AnimationClip ResolveClip(RuntimeAnimatorController runtime, string stateName)
    {
        List<AnimatorOverrideController> overrides = new();
        while (runtime is AnimatorOverrideController overrideController)
        {
            overrides.Add(overrideController);
            runtime = overrideController.runtimeAnimatorController;
        }
        if (runtime is not AnimatorController controller)
            throw new InvalidOperationException("Animator Controller가 없습니다.");

        List<AnimatorState> matches = new();
        foreach (AnimatorControllerLayer layer in controller.layers)
            FindState(layer.stateMachine, layer.name);
        if (matches.Count != 1 || matches[0].motion is not AnimationClip clip)
            throw new InvalidOperationException($"{controller.name}/{stateName}: 단일 클립 상태를 유일하게 찾을 수 없습니다.");

        for (int i = overrides.Count - 1; i >= 0; i--)
        {
            AnimationClip replacement = overrides[i][clip];
            if (replacement != null)
                clip = replacement;
        }
        return clip;

        void FindState(AnimatorStateMachine machine, string path)
        {
            foreach (ChildAnimatorState state in machine.states)
                if (state.state.name == stateName || path + "." + state.state.name == stateName)
                    matches.Add(state.state);
            foreach (ChildAnimatorStateMachine child in machine.stateMachines)
                FindState(child.stateMachine, path + "." + child.stateMachine.name);
        }
    }

    // 원본을 움직이지 않도록 측정용 트랜스폼만 한 번 복제하고, 같은 씬에서 여러 모션을 연달아 측정합니다.
    private sealed class PreviewRig : IDisposable
    {
        private readonly Transform sourceRoot;
        private readonly Weapon[] weapons;
        private readonly Dictionary<Transform, Transform> map = new();
        private readonly List<(Transform transform, Vector3 position, Quaternion rotation)> initialLocalPoses = new();
        private readonly List<GameObject> sceneRoots = new();
        private readonly Scene scene;
        private readonly Pose animatorLocalPose;

        public readonly Transform root;
        public readonly Animator animator;
        public readonly RuntimeAnimatorController controller;

        public PreviewRig(Transform actor, Animator source)
        {
            sourceRoot = actor;
            weapons = actor.GetComponentsInChildren<Weapon>(true);
            controller = source.runtimeAnimatorController;
            scene = EditorSceneManager.NewPreviewScene();
            try
            {
                root = CopyHierarchy(actor, null);
                root.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                root.localScale = actor.lossyScale;
                animator = map[source.transform].gameObject.AddComponent<Animator>();
                animator.avatar = source.avatar;
                animator.applyRootMotion = true;
                animator.fireEvents = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                animatorLocalPose = new Pose(animator.transform.localPosition, animator.transform.localRotation);
            }
            catch { Dispose(); throw; }
        }

        private Transform CopyHierarchy(Transform original, Transform parent)
        {
            GameObject copyObject = new(original.name) { hideFlags = HideFlags.HideAndDontSave };
            Transform copy = copyObject.transform;
            if (parent == null)
            {
                SceneManager.MoveGameObjectToScene(copyObject, scene);
                sceneRoots.Add(copyObject);
            }
            else
            {
                copy.SetParent(parent, false);
                initialLocalPoses.Add((copy, original.localPosition, original.localRotation));
            }
            copy.SetLocalPositionAndRotation(original.localPosition, original.localRotation);
            copy.localScale = original.localScale;
            map.Add(original, copy);
            foreach (Transform child in original)
                CopyHierarchy(child, copy);
            return copy;
        }

        public TargetCapsule CreateTargetCapsule(CombatReachDatabase.Body body)
        {
            GameObject target = new("Reach Target") { hideFlags = HideFlags.HideAndDontSave };
            sceneRoots.Add(target);
            return new TargetCapsule(scene, target, body);
        }

        public List<WeaponPoint> GetWeaponPoints(AttackData attack)
        {
            List<WeaponPoint> points = new();
            HashSet<string> labels = new();
            bool hasMatchingHitPoint = false;
            foreach (Weapon weapon in weapons)
            {
                if (weapon.HitPoints == null || (attack is EnemyAttackData enemy && weapon.WeaponGroup != enemy.WeaponGroup))
                    continue;

                (float start, float end)[] windows = GetHitWindows(attack, weapon.Slot);
                foreach (Transform point in weapon.HitPoints)
                {
                    if (point == null)
                        continue;
                    hasMatchingHitPoint = true;
                    if (windows.Length == 0)
                        continue;
                    string name = weapon.Slot == WeaponSlot.Any ? point.name : $"{weapon.Slot}/{point.name}";
                    string label = name;
                    for (int copy = 2; !labels.Add(label); copy++)
                        label = $"{name} ({copy})";
                    points.Add(new WeaponPoint { transform = map[point], label = label, radius = weapon.HitCheckRadius, windows = windows });
                }
            }
            if (attack.HasHitWindow && !hasMatchingHitPoint)
                throw new InvalidOperationException($"{sourceRoot.name}/{attack.name}: 무기 판정점이 없습니다.");
            return points;
        }

        public void ResetPose()
        {
            for (int i = 0; i < initialLocalPoses.Count; i++)
            {
                (Transform transform, Vector3 position, Quaternion rotation) = initialLocalPoses[i];
                transform.SetLocalPositionAndRotation(position, rotation);
            }
            SetPose(Pose.identity);
        }

        public void SetPose(Pose rootPose)
        {
            if (animator.transform != root)
                animator.transform.SetLocalPositionAndRotation(animatorLocalPose.position, animatorLocalPose.rotation);
            root.SetPositionAndRotation(rootPose.position, rootPose.rotation);
        }

        public void Dispose()
        {
            for (int i = 0; i < sceneRoots.Count; i++)
                if (sceneRoots[i] != null)
                    UnityEngine.Object.DestroyImmediate(sceneRoots[i]);
            if (scene.IsValid())
                EditorSceneManager.ClosePreviewScene(scene);
        }
    }

    private static void PlaySampleClip(PlayableGraph graph, Animator animator, AnimationClip clip, string outputName)
    {
        graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
        AnimationClipPlayable playable = AnimationClipPlayable.Create(graph, clip);
        playable.SetApplyFootIK(true);
        AnimationPlayableOutput.Create(graph, outputName, animator).SetSourcePlayable(playable);
        graph.Play();
    }
}

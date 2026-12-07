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

    /// <summary>타격창 안에서 칼이 지나간 경로를 기록.</summary>
    private static List<Sweep> SampleAttack(PreviewRig preview, AttackData attack, AnimationClip clip, ISet<Transform> excludedPoints)
    {
        float end = attack.RecoveryStartFrame;
        if (attack.ActiveStartFrame < 0f || end <= attack.ActiveStartFrame || end / AttackData.FrameRate > clip.length + SampleStep)
            throw new InvalidOperationException($"{attack.name}: 타격창 프레임 오류");

        List<WeaponPoint> points = preview.GetWeaponPoints(attack, excludedPoints);
        List<Sweep> sweeps = new();
        preview.StartClip(clip);
        Vector3[] previous = new Vector3[points.Count];
        for (int i = 0; i < points.Count; i++)
            previous[i] = points[i].transform.position;

        const float framesPerStep = SampleStep * AttackData.FrameRate;
        int steps = Mathf.CeilToInt(end / framesPerStep);
        for (int step = 1; step <= steps; step++)
        {
            float frame = step * framesPerStep;
            preview.SampleStep(SampleStep);
            if (frame + framesPerStep < attack.ActiveStartFrame) continue;
            for (int i = 0; i < points.Count; i++)
            {
                WeaponPoint point = points[i];
                Vector3 current = point.transform.position;
                foreach (var (startFrame, endFrame) in point.windows)
                {
                    if (!AttackHitWindow.GetHitCheckRange(frame - framesPerStep, frame, startFrame, endFrame, out float start, out float finish))
                        continue;
                    sweeps.Add(new Sweep { from = start > 0f ? Vector3.Lerp(previous[i], current, start) : previous[i],
                        to = finish < 1f ? Vector3.Lerp(previous[i], current, finish) : current,
                        radius = point.radius, step = step, isBlade = point.isBlade });
                }
                previous[i] = current;
            }
        }
        return sweeps;
    }

    private struct WeaponPoint
    {
        public Transform transform;
        public bool isBlade;
        public float radius;
        public (float start, float end)[] windows;
    }

    private static (float start, float end)[] GetHitWindows(AttackData attack, WeaponSlot slot)
    {
        if (attack is not EnemyAttackData enemyAttack)
            return new[] { (attack.ActiveStartFrame, attack.RecoveryStartFrame) };

        List<(float start, float end)> windows = new(enemyAttack.hitWindows.Length);
        foreach (AttackHitWindow window in enemyAttack.hitWindows)
            if (window != null && window.IsValid && (window.weapon == WeaponSlot.Any || window.weapon == slot))
                windows.Add((window.startFrame, window.endFrame));
        return windows.ToArray();
    }

    //============ 클립과 미리보기 모델 ============

    private static AnimationClip ResolveClip(RuntimeAnimatorController runtime, string stateName)
    {
        if (runtime is AnimatorOverrideController overrideController)
        {
            AnimationClip original = ResolveClip(overrideController.runtimeAnimatorController, stateName);
            AnimationClip replacement = overrideController[original];
            return replacement != null ? replacement : original;
        }
        if (runtime is not AnimatorController controller)
            throw new InvalidOperationException("Animator Controller가 없습니다.");

        AnimationClip clip = null;
        int matches = 0;
        bool usesPath = stateName != null && stateName.Contains(".");
        foreach (AnimatorControllerLayer layer in controller.layers)
            FindState(layer.stateMachine, layer.name);
        if (matches != 1 || clip == null)
            throw new InvalidOperationException($"{controller.name}/{stateName}: 단일 클립 상태를 유일하게 찾을 수 없습니다.");
        return clip;

        void FindState(AnimatorStateMachine machine, string path)
        {
            foreach (ChildAnimatorState state in machine.states)
            {
                string name = state.state.name;
                if (name == stateName || (usesPath && path + "." + name == stateName))
                {
                    matches++;
                    clip = state.state.motion as AnimationClip;
                }
            }
            foreach (ChildAnimatorStateMachine child in machine.stateMachines)
                FindState(child.stateMachine, usesPath ? path + "." + child.stateMachine.name : null);
        }
    }

    // 원본을 움직이지 않도록 측정용 트랜스폼만 복제합니다.
    private sealed class PreviewRig : IDisposable
    {
        private readonly Transform sourceRoot;
        private readonly Weapon[] weapons;
        private readonly Dictionary<Transform, Transform> map = new();
        private readonly List<(Transform weapon, Transform hand, Pose offset)> weaponGrips = new();
        private readonly List<GameObject> sceneRoots = new();
        private readonly Scene scene;
        private readonly Pose animatorLocalPose;
        private readonly Transform root;
        private readonly Animator animator;
        private PlayableGraph graph;
        private Pose rootPose;

        public PreviewRig(Transform actor, Animator source)
        {
            sourceRoot = actor;
            weapons = actor.GetComponentsInChildren<Weapon>(true);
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
                ReadWeaponGrips();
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
            }
            copy.SetLocalPositionAndRotation(original.localPosition, original.localRotation);
            copy.localScale = original.localScale;
            map.Add(original, copy);
            foreach (Transform child in original)
                CopyHierarchy(child, copy);
            return copy;
        }

        public TargetCapsule CreateTargetCapsule(Body body)
        {
            GameObject target = new("Reach Target") { hideFlags = HideFlags.HideAndDontSave };
            sceneRoots.Add(target);
            return new TargetCapsule(scene, target, body);
        }

        // 손 본의 자식인 무기는 계층 복제로 충분하다. 별도 오브젝트인 쌍검만 프리팹의 손 연결을 읽는다.
        private void ReadWeaponGrips()
        {
            const Axis allAxes = Axis.X | Axis.Y | Axis.Z;
            foreach (Weapon weapon in weapons)
            {
                if (!weapon.TryGetComponent(out ParentConstraint grip) || !grip.enabled || !grip.constraintActive || grip.weight == 0f)
                    continue;
                if (grip.sourceCount != 1 || grip.weight != 1f || grip.translationAxis != allAxes || grip.rotationAxis != allAxes)
                    throw new InvalidOperationException($"{weapon.name}: 한 손에 위치·회전이 완전히 고정된 ParentConstraint만 측정할 수 있습니다.");

                ConstraintSource source = grip.GetSource(0);
                if (source.weight != 1f || source.sourceTransform == null || !map.TryGetValue(source.sourceTransform, out Transform hand))
                    throw new InvalidOperationException($"{weapon.name}: 공격자 내부의 손 본 하나를 가중치 1로 지정해야 합니다.");

                Pose offset = new(grip.GetTranslationOffset(0), Quaternion.Euler(grip.GetRotationOffset(0)));
                weaponGrips.Add((map[weapon.transform], hand, offset));
            }
        }

        public List<WeaponPoint> GetWeaponPoints(AttackData attack, ISet<Transform> excludedPoints)
        {
            List<WeaponPoint> points = new();
            foreach (Weapon weapon in weapons)
            {
                if (weapon.HitPoints == null || (attack is EnemyAttackData enemy && weapon.WeaponGroup != enemy.WeaponGroup))
                    continue;

                (float start, float end)[] windows = GetHitWindows(attack, weapon.Slot);
                if (windows.Length == 0)
                    continue;
                foreach (Transform point in weapon.HitPoints)
                {
                    if (point == null)
                        continue;
                    points.Add(new WeaponPoint { transform = map[point], isBlade = !excludedPoints.Contains(point), radius = weapon.HitCheckRadius, windows = windows });
                }
            }
            if (points.Count == 0)
                throw new InvalidOperationException($"{sourceRoot.name}/{attack.name}: 타격창에 사용할 무기 판정점이 없습니다. 무기 그룹·슬롯과 판정점 연결을 확인하세요.");
            return points;
        }

        public void StartClip(AnimationClip clip)
        {
            rootPose = Pose.identity;
            SetPose();

            graph = PlayableGraph.Create("CombatReachBake");
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            AnimationClipPlayable playable = AnimationClipPlayable.Create(graph, clip);
            playable.SetApplyFootIK(true);
            AnimationPlayableOutput.Create(graph, "Reach", animator).SetSourcePlayable(playable);
            graph.Play();
            graph.Evaluate(0f);
            SetPose();
        }

        public void SampleStep(float seconds)
        {
            graph.Evaluate(seconds);
            Vector3 delta = animator.deltaPosition;
            rootPose = new Pose(rootPose.position + delta, rootPose.rotation * animator.deltaRotation);
            SetPose();
        }

        private void SetPose()
        {
            if (animator.transform != root)
                animator.transform.SetLocalPositionAndRotation(animatorLocalPose.position, animatorLocalPose.rotation);
            root.SetPositionAndRotation(rootPose.position, rootPose.rotation);

            // 수동 클립 샘플링은 런타임의 Constraint 갱신을 거치지 않는다. 칼끝을 읽기 전에 복제 무기를 손에 맞춘다.
            foreach ((Transform weapon, Transform hand, Pose offset) in weaponGrips)
                weapon.SetPositionAndRotation(hand.position + hand.rotation * offset.position, hand.rotation * offset.rotation);
        }

        public void Dispose()
        {
            if (graph.IsValid())
                graph.Destroy();
            for (int i = 0; i < sceneRoots.Count; i++)
                if (sceneRoots[i] != null)
                    UnityEngine.Object.DestroyImmediate(sceneRoots[i]);
            if (scene.IsValid())
                EditorSceneManager.ClosePreviewScene(scene);
        }
    }
}

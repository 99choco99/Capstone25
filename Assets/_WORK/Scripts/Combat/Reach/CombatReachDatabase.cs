using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>원본 공격의 누적 전진량을 에디터에서 측정한 자료입니다.</summary>
public sealed class CombatReachDatabase : ScriptableObject
{
    public const int FormatVersion = 2;
    public int version;
    public List<Actor> actors = new();

    [Serializable]
    public struct Body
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

    [Serializable]
    public sealed class Advance
    {
        public AttackData attack;
        public float lastFrame;
        public float[] forward;

        public float Evaluate(float frame)
        {
            float sample = Mathf.Clamp01(frame / lastFrame) * (forward.Length - 1);
            int from = (int)sample;
            int to = Mathf.Min(from + 1, forward.Length - 1);
            float ratio = sample - from;
            return Mathf.Lerp(forward[from], forward[to], ratio);
        }
    }

    [Serializable]
    public sealed class Actor
    {
        public string source;
        public EnemyData enemyData;
        public PlayerAttackData openingAttack;
        public PlayerAttackData sprintAttack;
        public RuntimeAnimatorController controller;
        public Avatar avatar;
        public Vector3 scale;
        public string weapons;
        public Body body;
        public List<Advance> attackAdvances = new();

        // 같은 캐릭터 설정이라도 모델이 다르면 저장된 전진량을 적용하지 않습니다.
        public bool MatchesRig(RuntimeAnimatorController otherController, Avatar otherAvatar, Vector3 otherScale)
        {
            const float scaleToleranceSquared = 0.000001f;
            return controller == otherController && avatar == otherAvatar && (scale - otherScale).sqrMagnitude < scaleToleranceSquared;
        }

        public Advance FindAdvance(AttackData attack)
        {
            foreach (Advance advance in attackAdvances)
                if (advance.attack == attack)
                    return advance;
            return null;
        }
    }

    public Actor Find(EnemyData data, Transform root, PlayerAttackData opening = null, PlayerAttackData sprint = null)
    {
        Animator animator = root.GetComponentInChildren<Animator>();
        if (animator == null)
            return null;
        foreach (Actor actor in actors)
        {
            if (actor.enemyData != data || !actor.MatchesRig(animator.runtimeAnimatorController, animator.avatar, root.lossyScale))
                continue;
            if (data == null && (actor.openingAttack != opening || actor.sprintAttack != sprint))
                continue;
            return actor;
        }
        return null;
    }
}

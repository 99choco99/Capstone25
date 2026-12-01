using System.Collections.Generic;
using UnityEngine;

public static class AnimHash
{
    public static readonly int Locomotion = Animator.StringToHash("Locomotion");
    public static readonly int Horizontal = Animator.StringToHash("Horizontal");
    public static readonly int Vertical = Animator.StringToHash("Vertical");

    public static readonly int Jump = Animator.StringToHash("Jump");
    public static readonly int Parry = Animator.StringToHash("Parry");
    public static readonly int ParryHeavy = Animator.StringToHash("ParryHeavy");
    public static readonly int Knockdown = Animator.StringToHash("Knockdown");
    public static readonly int Dodge = Animator.StringToHash("Dodge");
    public static readonly int Guard = Animator.StringToHash("Base Layer.Guard.GuardStart");
    public static readonly int GuardHold = Animator.StringToHash("Base Layer.Guard.GuardHold");
    public static readonly int PlayerGuardEnter = Animator.StringToHash("Base Layer.Guard.GuardEnter");
    public static readonly int PlayerGuardRelease = Animator.StringToHash("Base Layer.Guard.GuardRelease");

    // GroggyEnter는 붕괴 진입, Groggy는 인살 대기 자세, GroggyRecover는 체간 회복 동작
    public static readonly int GroggyEnter = Animator.StringToHash("GroggyEnter");
    public static readonly int Groggy = Animator.StringToHash("Groggy");
    public static readonly int GroggyRecover = Animator.StringToHash("GroggyRecover");
    public static readonly int Stun = Animator.StringToHash("Stun");
    public static readonly int Death = Animator.StringToHash("Death");

    public static readonly int GuardHit = Animator.StringToHash("GuardHit");
    public static readonly int GuardHit2 = Animator.StringToHash("GuardHit2");
    public static readonly int GuardHit3 = Animator.StringToHash("GuardHit3");
    public static readonly int AttackRebound = Animator.StringToHash("AttackRebound");
    public static readonly int HitFront = Animator.StringToHash("HitFront");
    public static readonly int HitLeft = Animator.StringToHash("HitLeft");
    public static readonly int HitRight = Animator.StringToHash("HitRight");
    public static readonly int BackHit = Animator.StringToHash("BackHit");
    public static readonly int BackHit1 = Animator.StringToHash("HitBack1");
    public static readonly int BackHit2 = Animator.StringToHash("HitBack2");
}

[RequireComponent(typeof(Animator))]
public class AnimationController : MonoBehaviour
{
    public const float AttackTransitionDuration = 0.08f;
    public const float GuardTransitionDuration = 0.03f;

    [SerializeField, Min(0f)] private float locomotionDampTime = 0.1f;
    private readonly List<AnimatorClipInfo> stateClips = new(1);

    public Animator Animator { get; private set; }
    public int TrackedAnimationHash { get; private set; }
    /// <summary>
    /// 방어 성공, 피격, 공격 반동, 다운, 체간 붕괴 진입
    /// </summary>
    public bool IsPlayingCombatAnim => TrackedAnimationHash != AnimHash.Guard && IsPlaying(TrackedAnimationHash);
    /// <summary>
    /// 내가 공격을 막거나 쳐냈을 때 나오는 동작
    /// </summary>
    public bool IsPlayingDefenseAnim => (TrackedAnimationHash == AnimHash.GuardHit || TrackedAnimationHash == AnimHash.GuardHit2 || TrackedAnimationHash == AnimHash.GuardHit3
        || TrackedAnimationHash == AnimHash.Parry || TrackedAnimationHash == AnimHash.ParryHeavy) && IsPlaying(TrackedAnimationHash);
    public bool IsPlayingGuardRelease => IsPlaying(AnimHash.PlayerGuardRelease);

    public static int GetGuardHitAnimation(in DamageResult result)
    {
        AttackImpactProfile profile = result.Request.ImpactProfile;
        if (profile != null)
        {
            if (profile.UseHeavyDefenseFeedback)
                return AnimHash.GuardHit3;
            return profile.GuardMotion switch
            {
                GuardHitAnimation.Medium => AnimHash.GuardHit2,
                GuardHitAnimation.Heavy => AnimHash.GuardHit3,
                _ => AnimHash.GuardHit
            };
        }

        return result.Request.KnockBackLevel switch
        {
            KnockBackLevel.Medium => AnimHash.GuardHit2,
            KnockBackLevel.Heavy => AnimHash.GuardHit3,
            _ => AnimHash.GuardHit
        };
    }

    /// <summary>
    /// 피격 animation
    /// </summary>
    public static int GetHitAnimation(Vector3 forward, in DamageResult result, bool splitBackHit = false)
    {
        if (result.DefenseType == DefenseType.Parry)
            return AnimHash.Parry;
        if (result.DefenseType == DefenseType.NormalGuard)
            return AnimHash.GuardHit;

        float hitAngle = Vector3.SignedAngle(forward, result.HitDirection, Vector3.up);
        if (Mathf.Abs(hitAngle) <= 45f)
            return splitBackHit ? (Random.Range(0, 2) == 0 ? AnimHash.BackHit1 : AnimHash.BackHit2) : AnimHash.BackHit;
        if (hitAngle > 45f && hitAngle <= 135f)
            return AnimHash.HitLeft;
        if (hitAngle >= -135f && hitAngle < -45f)
            return AnimHash.HitRight;
        return AnimHash.HitFront;
    }

    private void Awake() => Animator = GetComponent<Animator>();

    /// <summary>
    /// 움직임 animation
    /// </summary>
    public void UpdateLocomotion(float horizontal, float vertical, bool isSprinting = false)
    {
        Animator.SetFloat(AnimHash.Horizontal, horizontal, locomotionDampTime, Time.deltaTime);
        Animator.SetFloat(AnimHash.Vertical, isSprinting ? 2f : vertical, locomotionDampTime, Time.deltaTime);
    }

    public void StopLocomotion()
    {
        Animator.SetFloat(AnimHash.Horizontal, 0f);
        Animator.SetFloat(AnimHash.Vertical, 0f);
    }

    /// <summary>
    /// 애니메이션 재생
    /// </summary>
    public void PlayAction(int hash, float normalizedDuration = 0.2f, float speed = 1f)
    {
        if (TryPrepare(hash, speed))
            Animator.CrossFade(hash, normalizedDuration, 0, 0f);
    }

    public bool PlayActionInSeconds(int hash, float transitionSeconds = GuardTransitionDuration, float speed = 1f, int trackedAnimationHash = 0)
    {
        if (!TryPrepare(hash, speed, trackedAnimationHash))
            return false;

        Animator.CrossFadeInFixedTime(hash, transitionSeconds, 0, 0f);
        return true;
    }

    public bool PlayAttack(int hash, float speed, float transitionSeconds = AttackTransitionDuration) => PlayActionInSeconds(hash, transitionSeconds, speed);
    public bool IsEnemyGuardReady(int guardFrame)
    {
        if (GetProgress(AnimHash.GuardHold, out _) || IsPlayingDefenseAnim)
            return true;

        return GetFrame(AnimHash.Guard, out float frame) && frame >= guardFrame - 0.0001f;
    }

    public bool PlayAnimation(int hash, float transitionSeconds = 0.05f) => PlayActionInSeconds(hash, transitionSeconds, 1f, hash);

    public bool IsPlaying(int hash) => hash != 0 && GetProgress(hash, out float progress) && progress < 1f;
    public bool GetFrame(int hash, out float frame) => GetProgress(hash, out frame, out _);
    public bool GetProgress(int hash, out float progress) => GetProgress(hash, out _, out progress);

    public bool GetProgress(int hash, out float frame, out float progress)
    {
        frame = 0f;
        progress = 0f;
        bool inTransition = Animator.IsInTransition(0);
        AnimatorStateInfo state = inTransition ? Animator.GetNextAnimatorStateInfo(0) : Animator.GetCurrentAnimatorStateInfo(0);
        if (state.shortNameHash != hash && state.fullPathHash != hash)
            return false;

        if (inTransition)
            Animator.GetNextAnimatorClipInfo(0, stateClips);
        else
            Animator.GetCurrentAnimatorClipInfo(0, stateClips);

        if (stateClips.Count == 0)
            return false;

        progress = Mathf.Max(0f, state.normalizedTime);
        frame = progress * stateClips[0].clip.length * AttackData.FrameRate;
        return true;
    }

    private bool TryPrepare(int hash, float speed = 1f, int trackedAnimationHash = 0)
    {
        TrackedAnimationHash = 0;
        Animator.speed = Mathf.Max(0.01f, speed);
        if (!Animator.HasState(0, hash))
        {
            Debug.LogError($"Animator에 해당 State가 없습니다: {hash}", this);
            return false;
        }

        TrackedAnimationHash = trackedAnimationHash;
        return true;
    }
}

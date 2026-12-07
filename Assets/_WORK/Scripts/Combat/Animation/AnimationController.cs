using System.Collections.Generic;
using UnityEngine;

/// <summary>플레이어와 적이 사용하는 Animator 상태 이름과 이동 파라미터 이름을 해시로 보관한다.</summary>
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

/// <summary>플레이어와 적의 상태 코드가 요청한 모션을 재생하고, 전투 판정에 필요한 진행도와 프레임을 읽는다.</summary>
[RequireComponent(typeof(Animator))]
public class AnimationController : MonoBehaviour
{

    private void Awake() => Animator = GetComponent<Animator>();
    public Animator Animator { get; private set; }
    public const float AttackTransitionDuration = 0.08f;

    [SerializeField, Min(0f)] private float locomotionDampTime = 0.1f;
    private readonly List<AnimatorClipInfo> stateClips = new(1);


    /// <summary>상태 전환과 넉백 코드가 확인할 수 있게 따로 기록한 모션</summary>
    public int TrackedAnimationHash { get; private set; }
    /// <summary>방어 성공, 피격, 공격 반동, 다운, 체간 붕괴 진입</summary>
    public bool IsPlayingCombatAnim => TrackedAnimationHash != AnimHash.Guard && IsPlaying(TrackedAnimationHash);
    /// <summary>공격을 막거나 쳐냈을 때 나오는 동작</summary>
    public bool IsPlayingDefenseAnim
    {
        get
        {
            int hash = TrackedAnimationHash;
            bool isGuardHit = hash == AnimHash.GuardHit || hash == AnimHash.GuardHit2 || hash == AnimHash.GuardHit3;
            bool isParry = hash == AnimHash.Parry || hash == AnimHash.ParryHeavy;

            return (isGuardHit || isParry) && IsPlaying(hash);
        }
    }

    public bool IsPlayingGuardRelease => IsPlaying(AnimHash.PlayerGuardRelease);


    //============ 이동 모션 ============

    /// <summary>
    /// 움직임 animation
    /// 실제 속도를 블렌드 트리에 반영
    /// </summary>
    public void UpdateLocomotion(float horizontal, float vertical, bool isSprinting = false)
    {
        Animator.SetFloat(AnimHash.Horizontal, horizontal, locomotionDampTime, Time.deltaTime);
        Animator.SetFloat(AnimHash.Vertical, isSprinting ? 2f : vertical, locomotionDampTime, Time.deltaTime);
    }

    /// <summary>회피, 가드 등 이동을 멈추는 상태에 들어갈 때</summary>
    public void StopLocomotion()
    {
        Animator.SetFloat(AnimHash.Horizontal, 0f);
        Animator.SetFloat(AnimHash.Vertical, 0f);
    }

    //============ 동작 재생 ============

    /// <summary>
    /// 애니메이션 재생.
    /// 전환 길이는 정규화된 비율
    /// </summary>
    public void PlayAction(int hash, float normalizedDuration = 0.2f)
    {
        if (Prepare(hash))
            Animator.CrossFade(hash, normalizedDuration, 0, 0f);
    }

    /// <summary>애니메이션 재생. 전환 시간을 초로 지정</summary>
    public bool PlayActionInSeconds(int hash, float transitionSeconds = 0.03f, float speed = 1f, bool track = false)
    {
        if (!Prepare(hash, speed))
            return false;

        if (track)
            TrackedAnimationHash = hash;
        Animator.CrossFadeInFixedTime(hash, transitionSeconds, 0, 0f);
        return true;
    }

    /// <summary>재생 요청마다 속도와 추적 대상을 갱신</summary>
    private bool Prepare(int hash, float speed = 1f)
    {
        if (!Animator.HasState(0, hash))
        {
            Debug.LogError($"Animator에 해당 State가 없습니다: {hash}", this);
            return false;
        }

        TrackedAnimationHash = 0;
        Animator.speed = speed;
        return true;
    }

    //======================= 재생 상태와 전투 프레임 조회 =======================

    /// <summary>요청한 상태의 첫 재생이 아직 끝나지 않았는지 확인</summary>
    private bool IsPlaying(int hash) => hash != 0 && GetProgress(hash, out float progress) && progress < 1f;

    /// <summary>공격의 타격창, 전진량을 계산할 때 쓰는 60fps 기준 프레임 반환</summary>
    public bool GetFrame(int hash, out float frame) => GetProgress(hash, out frame, out _);

    /// <summary>가드 진입, 다운 등의 모션이 끝났는지 확인</summary>
    public bool GetProgress(int hash, out float progress)
    {
        progress = 0f;
        if (!GetState(hash, out AnimatorStateInfo state, out bool inTransition))
            return false;

        int clipCount = inTransition ? Animator.GetNextAnimatorClipInfoCount(0) : Animator.GetCurrentAnimatorClipInfoCount(0);
        if (clipCount == 0)
            return false;

        progress = Mathf.Max(0f, state.normalizedTime);
        return true;
    }

    /// <summary>프레임과 진행도가 모두 필요할 때</summary>
    public bool GetProgress(int hash, out float frame, out float progress)
    {
        frame = 0f;
        progress = 0f;
        if (!GetState(hash, out AnimatorStateInfo state, out bool inTransition))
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

    private bool GetState(int hash, out AnimatorStateInfo state, out bool inTransition)
    {
        inTransition = Animator.IsInTransition(0);
        state = inTransition ? Animator.GetNextAnimatorStateInfo(0) : Animator.GetCurrentAnimatorStateInfo(0);
        return state.shortNameHash == hash || state.fullPathHash == hash;
    }

    //============ 방어 및 피격 결과에 맞는 모션 선택 ============

    /// <summary>일반 가드에 성공했을 때</summary>
    public static int GetGuardHitAnimation(in DamageResult result)
    {
        return result.Request.ImpactLevel switch
        {
            ImpactLevel.Medium => AnimHash.GuardHit2,
            ImpactLevel.Heavy => AnimHash.GuardHit3,
            _ => AnimHash.GuardHit
        };
    }

    /// <summary>피격 animation 반환</summary>
    public static int GetHitAnimation(Vector3 forward, Vector3 hitDirection, bool splitBackHit = false)
    {
        float hitAngle = Vector3.SignedAngle(forward, hitDirection, Vector3.up);
        if (Mathf.Abs(hitAngle) <= 45f)
            return splitBackHit ? (Random.Range(0, 2) == 0 ? AnimHash.BackHit1 : AnimHash.BackHit2) : AnimHash.BackHit;
        if (hitAngle > 45f && hitAngle <= 135f)
            return AnimHash.HitLeft;
        if (hitAngle >= -135f && hitAngle < -45f)
            return AnimHash.HitRight;
        return AnimHash.HitFront;
    }
}

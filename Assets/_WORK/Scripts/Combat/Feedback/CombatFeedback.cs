using Unity.Cinemachine;
using UnityEngine;
using SoundEffectManager;

/// <summary>확정된 피격 결과에 맞춰 소리, 파티클, 카메라 흔들림을 함께 재생</summary>
[RequireComponent(typeof(LivingEntity), typeof(CinemachineImpulseSource))]
public class CombatFeedback : MonoBehaviour
{
    private LivingEntity entity;
    private CinemachineImpulseSource impulseSource;
    private Weapon[] weapons;
    private Transform lockOnPoint;

    private void Awake()
    {
        entity = GetComponent<LivingEntity>();
        impulseSource = GetComponent<CinemachineImpulseSource>();
        weapons = GetComponentsInChildren<Weapon>();
        Enemy enemy = GetComponent<Enemy>();
        lockOnPoint = enemy != null ? enemy.LockOnPoint : null;
    }

    private void OnEnable()
    {
        entity.OnDamage += PlayDamageFeedback;
        entity.OnPostureBroken += PlayPostureBreakFeedback;
        if (entity is EnemyStats)
            entity.OnHealthDepleted += PlayPostureBreakFeedback;
    }

    private void OnDisable()
    {
        entity.OnDamage -= PlayDamageFeedback;
        entity.OnPostureBroken -= PlayPostureBreakFeedback;
        if (entity is EnemyStats)
            entity.OnHealthDepleted -= PlayPostureBreakFeedback;
    }

    //============================ 이펙트 및 연출 ================================

    /// <summary>DamageResult 하나당 한 번 호출. 이펙트와 사운드 를 호출하는 함수</summary>
    private void PlayDamageFeedback(DamageResult result)
    {
        CombatSettings.ImpactReaction reaction = CombatSettings.Current.GetImpactReaction(result.Request.ImpactLevel);
        Vector3 effectPoint = result.DefenseType == DefenseType.None ? result.HitPoint : GetDefenseEffectPoint(result.HitPoint);

        Quaternion effectRotation = result.HitDirection.sqrMagnitude > 0.0001f
            ? Quaternion.LookRotation(result.HitDirection) : Quaternion.identity;

        string sound = SfxKeys.CuttingFlesh;
        string effect = VfxKeys.Blood;
        if (result.DefenseType == DefenseType.Parry)
        {
            sound = SfxKeys.Parry;
            effect = VfxKeys.Parry;
        }
        else if (result.DefenseType == DefenseType.Guard)
        {
            sound = result.Request.IsHeavyAttack ? SfxKeys.HeavyGuardHit : SfxKeys.GuardHit;
            effect = result.Request.IsHeavyAttack ? VfxKeys.Parry : VfxKeys.GuardHit;
        }

        PlaySound(sound, effectPoint);
        PlayEffect(effect, effectPoint, effectRotation);

        float strength = reaction.GetShakeStrength(result);
        if (strength > 0f)
            ShakeCamera(effectPoint, strength);
    }

    /// <summary>이펙트 포인트 지점 가져오기</summary>
    private Vector3 GetDefenseEffectPoint(Vector3 hitPoint)
    {
        Vector3 closestPoint = hitPoint;
        float closestDistanceSquared = float.PositiveInfinity;
        foreach (Weapon weapon in weapons)
        {
            if (weapon == null || weapon.HitPoints == null)
                continue;

            //수비자의 무기 판정점을 훑어 몸 피격점과 가장 가까운 점 하나 선정
            for (int i = 0; i < weapon.HitPoints.Count; i++)
            {
                Transform point = weapon.HitPoints[i];
                if (point == null)
                    continue;

                Vector3 position = point.position;
                float distanceSquared = (position - hitPoint).sqrMagnitude;
                if (distanceSquared < closestDistanceSquared)
                {
                    closestPoint = position;
                    closestDistanceSquared = distanceSquared;
                }
            }
        }

        return closestPoint;
    }

    /// <summary>Timeline의 칼이 들어가는 시점에 호출</summary>
    public void PlayDeathblowImpact(Vector3 hitDirection)
    {
        Vector3 point = lockOnPoint != null ? lockOnPoint.position : transform.position;
        if (lockOnPoint != null)
            PlayEffect(VfxKeys.DeathblowBlood, point, Quaternion.LookRotation(hitDirection));

        CombatSettings settings = CombatSettings.Current;
        ShakeCamera(point, settings.DeathblowShakeStrength);

        if (HitStopManager.Instance != null)
            HitStopManager.Instance.HitStop(settings.DeathblowHitStopDuration);
    }

    /// <summary>체간 붕괴 시 이펙트</summary>
    private void PlayPostureBreakFeedback()
    {
        Vector3 point = lockOnPoint != null ? lockOnPoint.position : transform.position;
        if (lockOnPoint != null)
            PlayEffect(VfxKeys.PostureBreak, point, Quaternion.identity);

        CombatSettings settings = CombatSettings.Current;
        ShakeCamera(point, settings.PostureBreakShakeStrength);

        if (HitStopManager.Instance != null)
            HitStopManager.Instance.HitStop(settings.PostureBreakHitStopDuration);
    }

    /// <summary>카메라 흔들림</summary>
    private void ShakeCamera(Vector3 point, float strength) =>
        impulseSource.GenerateImpulseAtPositionWithVelocity(point, Vector3.down * strength);

    private static void PlaySound(string key, Vector3 worldPosition)
    {
        if (SoundManager.Instance != null)
            SoundManager.Instance.Play(key, worldPosition);
    }

    private static void PlayEffect(string key, Vector3 worldPosition, Quaternion rotation)
    {
        if (EffectManager.Instance != null)
            EffectManager.Instance.Play(key, worldPosition, rotation);
    }
}

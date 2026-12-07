using UnityEngine;

[CreateAssetMenu(fileName = "PlayerAttackData", menuName = "Scriptable Objects/PlayerAttackData")]
public class PlayerAttackData : AttackData
{
    [Header("다음 공격 데이터")]
    public PlayerAttackData NextComboAttack;

    [Header("플레이어 공격 타이밍")]
    public float commitFrame = 10f;
    public float comboStartFrame = 50f;

    [Tooltip("공격 거리 측정 창의 후속타 대표 거리(m). 이 공격이 다음 타일 때 넉백 목표로 사용합니다.")]
    [SerializeField, Min(0f)] private float preferredStartDistance;

    public float PreferredStartDistance => preferredStartDistance;
    /// <summary>다음 공격을 기준으로 간격을 남긴다.</summary>
    public float TargetGap => NextComboAttack != null ? NextComboAttack.PreferredStartDistance : 0f;
}

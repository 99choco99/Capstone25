using UnityEngine;

[CreateAssetMenu(fileName = "PlayerAttackData", menuName = "Scriptable Objects/PlayerAttackData")]
public class PlayerAttackData : AttackData
{
    [Header("공격 확정 (프레임)")]
    [InspectorName("공격 확정 프레임")]
    public float commitFrame = 10f;

    [Header("콤보 연결")]
    public PlayerAttackData NextComboAttack;
    [InspectorName("다음 공격 연결 프레임")]
    public float comboStartFrame = 50f;

    [Header("넉백 후 간격 기준 (m)")]
    [Tooltip("공격 거리 측정 창의 후속타 대표 거리(m)")]
    [SerializeField, Min(0f)] private float preferredStartDistance;

    public float PreferredStartDistance => preferredStartDistance;
    /// <summary>다음 공격을 기준으로 간격을 남긴다.</summary>
    public float TargetGap => NextComboAttack != null ? NextComboAttack.PreferredStartDistance : 0f;
}

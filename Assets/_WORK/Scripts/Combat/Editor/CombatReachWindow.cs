using System;
using UnityEditor;
using UnityEngine;

/// <summary>선택한 공격의 사거리, 가드 후속타, 모션 전진량을 측정합니다. 에셋에는 쓰지 않습니다.</summary>
public sealed class CombatReachWindow : EditorWindow
{
    [SerializeField] private GameObject attacker;
    [SerializeField] private GameObject defender;
    [SerializeField] private AttackData attack;
    [SerializeField] private AnimationClip clip;
    [SerializeField] private float comboStartDistance = 1.6f;
    [SerializeField] private float scanDistance = 3f;
    private string result;
    private string firstContactReport;
    private bool showFirstContacts;
    private CombatReachDatabase.Advance advance;
    private float frame;
    private Vector2 scroll;

    [MenuItem("Tools/Combat/공격 거리 측정")]
    private static void Open() => GetWindow<CombatReachWindow>("공격 거리 측정");

    private void OnGUI()
    {
        EditorGUI.BeginChangeCheck();
        attacker = (GameObject)EditorGUILayout.ObjectField("공격자 루트", attacker, typeof(GameObject), true);
        defender = (GameObject)EditorGUILayout.ObjectField("수비자 루트", defender, typeof(GameObject), true);
        attack = (AttackData)EditorGUILayout.ObjectField("공격 데이터", attack, typeof(AttackData), false);
        bool hasPlayerChain = attack is PlayerAttackData playerAttack && playerAttack.NextComboAttack != null;
        clip = (AnimationClip)EditorGUILayout.ObjectField(hasPlayerChain ? "첫 클립 (비우면 자동)" : "첫 공격 클립", clip, typeof(AnimationClip), false);
        if (hasPlayerChain)
        {
            comboStartDistance = Mathf.Max(0f, EditorGUILayout.FloatField("콤보 시작 거리 (m)", comboStartDistance));
            scanDistance = EditorGUILayout.Slider("밀림 후보 탐색 끝 (m)", scanDistance, 0.025f, 10f);
        }
        if (EditorGUI.EndChangeCheck())
        {
            result = null;
            advance = null;
        }
        bool missingClip = clip == null && !hasPlayerChain;
        if (attack != null && missingClip)
            EditorGUILayout.HelpBox("측정할 첫 공격 클립을 지정하세요.", MessageType.Warning);

        bool selectionReady = attacker != null && defender != null && attack != null && !missingClip;
        using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode || !selectionReady))
        {
            if (GUILayout.Button("측정"))
            {
                try
                {
                    result = CombatReachBaker.MeasureAttack(attacker, defender, attack, clip, out advance, out firstContactReport, comboStartDistance, scanDistance);
                }
                catch (InvalidOperationException error)
                {
                    result = error.Message;
                }

                scroll = Vector2.zero;
                frame = advance?.lastFrame ?? 0f;
            }
        }

        if (string.IsNullOrEmpty(result))
            return;

        scroll = EditorGUILayout.BeginScrollView(scroll);
        EditorGUILayout.HelpBox(result, MessageType.None);
        if (!string.IsNullOrEmpty(firstContactReport))
        {
            showFirstContacts = EditorGUILayout.Foldout(showFirstContacts, "시작 거리별 첫 접촉 판정점", true);
            if (showFirstContacts)
            {
                EditorGUILayout.HelpBox("정면에 멈춘 상대 · 원본 전진 + 몸 간격 제한 (락온 보정 제외)\n시작 거리 0.025m 간격 / 타격 클립의 1/120초 샘플 끝 프레임(f). 같은 샘플에 닿은 점은 함께 표시합니다.", MessageType.None);
                GUILayout.Label(firstContactReport, EditorStyles.wordWrappedLabel);
            }
        }
        if (advance != null)
        {
            frame = EditorGUILayout.Slider("모션 프레임", frame, 0f, advance.lastFrame);
            EditorGUILayout.LabelField("원본 누적 전진량", $"{advance.Evaluate(frame):F3} m");
        }
        EditorGUILayout.EndScrollView();
    }
}

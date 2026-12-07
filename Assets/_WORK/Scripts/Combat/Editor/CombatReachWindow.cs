using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>선택한 공격의 명중 구간과 중간값을 측정합니다. 에셋에는 쓰지 않습니다.</summary>
public sealed class CombatReachWindow : EditorWindow
{
    [SerializeField] private GameObject attacker;
    [SerializeField] private GameObject defender;
    [SerializeField] private AttackData attack;
    [SerializeField] private AnimationClip clip;
    private readonly HashSet<Transform> excludedPoints = new();
    private bool showPoints;
    private string result;

    [MenuItem("Tools/Combat/공격 거리 측정")]
    private static void Open() => GetWindow<CombatReachWindow>("공격 거리 측정");

    private void OnGUI()
    {
        GameObject previousAttacker = attacker;
        EditorGUI.BeginChangeCheck();
        attacker = (GameObject)EditorGUILayout.ObjectField("공격자 루트", attacker, typeof(GameObject), true);
        attack = (AttackData)EditorGUILayout.ObjectField("공격 데이터", attack, typeof(AttackData), false);
        if (EditorGUI.EndChangeCheck())
        {
            if (attacker != previousAttacker)
                excludedPoints.Clear();
            clip = null;
            result = null;
        }

        EditorGUI.BeginChangeCheck();
        defender = (GameObject)EditorGUILayout.ObjectField("수비자 루트", defender, typeof(GameObject), true);
        clip = (AnimationClip)EditorGUILayout.ObjectField("클립 (비우면 자동)", clip, typeof(AnimationClip), false);
        if (EditorGUI.EndChangeCheck()) result = null;

        showPoints = EditorGUILayout.Foldout(showPoints, "칼날로 인정할 판정점 (기본: 전체)", true);
        if (showPoints && attacker != null)
        {
            EditorGUILayout.HelpBox("손잡이 같은 점을 해제하세요. 해제한 점이 먼저 닿거나 칼날과 동시에 닿은 표본은 제외합니다.", MessageType.None);
            foreach (Weapon weapon in attacker.GetComponentsInChildren<Weapon>(true))
            {
                if (weapon.HitPoints == null || (attack is EnemyAttackData enemy && weapon.WeaponGroup != enemy.WeaponGroup)) continue;
                foreach (Transform point in weapon.HitPoints)
                {
                    if (point == null) continue;
                    bool selected = !excludedPoints.Contains(point);
                    if (EditorGUILayout.ToggleLeft($"{weapon.Slot}/{point.name}", selected) == selected) continue;
                    if (selected) excludedPoints.Add(point); else excludedPoints.Remove(point);
                    result = null;
                }
            }
        }

        using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode || attacker == null || defender == null || attack == null))
        {
            if (GUILayout.Button("명중 구간 측정"))
            {
                try { result = CombatReachBaker.MeasureAttack(attacker, defender, attack, clip, excludedPoints); }
                catch (InvalidOperationException error) { result = error.Message; }
            }
        }
        if (result != null) EditorGUILayout.HelpBox(result, MessageType.Info);
    }
}

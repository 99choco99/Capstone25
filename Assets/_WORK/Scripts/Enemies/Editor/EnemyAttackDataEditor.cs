using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

[CustomEditor(typeof(EnemyAttackData)), CanEditMultipleObjects]
public class EnemyAttackDataEditor : Editor
{
    private const string ControllerPath = "Assets/_WORK/Animations/Enemies/Controllers/EnemyController.controller";
    private const string SlotFolder = "Assets/_WORK/Animations/Enemies/Combat/AttackSlots/";

    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        SerializedProperty property = serializedObject.GetIterator();
        IEnumerable<EnemyAttackData> attacks = targets.Cast<EnemyAttackData>();
        bool hasHitWindows = attacks.Any(attack => attack.HasHitWindow);
        // 여러 공격을 함께 편집할 때도 선택한 공격 모두에 적용되는 설정만 보여준다.
        bool canParry = attacks.All(attack => attack.HasHitWindow && attack.CanGuard);
        bool canSetParryResponse = canParry && attacks.All(attack => attack.ImpactLevel != ImpactLevel.Heavy);
        bool canRebound = canSetParryResponse && attacks.All(attack => attack.CanRebound);
        bool canSetGuardDistance = canParry && attacks.All(attack => attack.ImpactLevel == ImpactLevel.Heavy);
        bool enterChildren = true;
        while (property.NextVisible(enterChildren))
        {
            enterChildren = false;
            if (property.name == nameof(AttackData.ReflectedPostureDamage) && !canParry
                || property.name == "parryResponse" && !canSetParryResponse
                || property.name == nameof(EnemyAttackData.ReboundHoldTime) && !canRebound
                || property.name == "heavyGuardKnockbackDistance" && !canSetGuardDistance
                || hasHitWindows && property.name is ("preferredStartDistance" or "startRangeMargin"))
                continue;

            if (hasHitWindows && property.name is "activeStartFrame" or "recoveryStartFrame")
            {
                DrawAutomaticFrame(property.name == "activeStartFrame");
                continue;
            }
            if (property.name == "animationStateName")
            {
                DrawAttackSlot(property);
                continue;
            }
            using (new EditorGUI.DisabledScope(property.name == "m_Script"))
                EditorGUILayout.PropertyField(property, true);
        }
        serializedObject.ApplyModifiedProperties();
    }

    private void DrawAutomaticFrame(bool start)
    {
        EnemyAttackData attack = (EnemyAttackData)target;
        float value = start ? attack.ActiveStartFrame : attack.RecoveryStartFrame;
        bool mixed = false;
        foreach (Object item in targets)
        {
            EnemyAttackData other = (EnemyAttackData)item;
            if (!Mathf.Approximately(value, start ? other.ActiveStartFrame : other.RecoveryStartFrame))
            {
                mixed = true;
                break;
            }
        }

        bool previousMixedValue = EditorGUI.showMixedValue;
        EditorGUI.showMixedValue = mixed;
        using (new EditorGUI.DisabledScope(true))
            EditorGUILayout.FloatField(new GUIContent(start ? "타격 판정 시작 (자동)" : "회수 시작 (자동)",
                "타격 구간의 최초 시작과 최종 종료로 계산합니다. 타격 구간 목록에서 수정하세요."), value);
        EditorGUI.showMixedValue = previousMixedValue;
    }

    private static void DrawAttackSlot(SerializedProperty property)
    {
        AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
        if (controller == null)
        {
            EditorGUILayout.PropertyField(property);
            return;
        }

        List<GUIContent> slots = new();
        foreach (ChildAnimatorState child in controller.layers[0].stateMachine.states)
        {
            if (child.state.motion is not AnimationClip clip || !AssetDatabase.GetAssetPath(clip).StartsWith(SlotFolder))
                continue;
            slots.Add(new GUIContent(child.state.name));
        }
        int selected = slots.FindIndex(slot => slot.text == property.stringValue);
        if (selected < 0 || property.hasMultipleDifferentValues)
        {
            // 목록에 없는 값이나 서로 다른 선택값은 사용자가 슬롯을 고를 때까지 보존한다.
            slots.Insert(0, new GUIContent(property.hasMultipleDifferentValues ? "여러 상태 선택됨" : "현재 값: " + property.stringValue));
            selected = 0;
        }

        EditorGUI.showMixedValue = property.hasMultipleDifferentValues;
        EditorGUI.BeginChangeCheck();
        int next = EditorGUILayout.Popup(new GUIContent("공통 공격 상태", "적별 Override에서 같은 이름의 슬롯에 모션을 지정합니다."), selected, slots.ToArray());
        if (EditorGUI.EndChangeCheck() && next != selected)
            property.stringValue = slots[next].text;
        EditorGUI.showMixedValue = false;
    }
}

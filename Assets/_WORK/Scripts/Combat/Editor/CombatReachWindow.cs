using System;
using System.Collections.Generic;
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
    private CombatReachBaker.ForwardCurve forwardCurve;
    private float frame;
    private Vector2 scroll;
    private readonly HashSet<string> bladePoints = new();
    private HashSet<int> commonReach;
    private int liveFps = 60, samples, recordingId;
    private bool recording;
    private CombatReachBaker.LiveSwing liveSwing;
    private float previousCaptureDelta;
    private string liveResult;

    [MenuItem("Tools/Combat/공격 거리 측정")]
    private static void Open() => GetWindow<CombatReachWindow>("공격 거리 측정");

    private void OnGUI()
    {
        EditorGUI.BeginDisabledGroup(recording);
        EditorGUI.BeginChangeCheck();
        attacker = (GameObject)EditorGUILayout.ObjectField("공격자 루트", attacker, typeof(GameObject), true);
        defender = (GameObject)EditorGUILayout.ObjectField("수비자 루트", defender, typeof(GameObject), true);
        attack = (AttackData)EditorGUILayout.ObjectField("공격 데이터", attack, typeof(AttackData), false);
        bool hasPlayerChain = attack is PlayerAttackData playerAttack && playerAttack.NextComboAttack != null;
        clip = (AnimationClip)EditorGUILayout.ObjectField("첫 클립 (비우면 자동)", clip, typeof(AnimationClip), false);
        if (hasPlayerChain)
            comboStartDistance = Mathf.Max(0f, EditorGUILayout.FloatField("콤보 시작 거리 (m)", comboStartDistance));
        if (hasPlayerChain || attack is EnemyAttackData { CanGuard: true } enemy && enemy.NextComboAttack != null)
            scanDistance = EditorGUILayout.Slider("밀림 후보 탐색 끝 (m)", scanDistance, 0.025f, 10f);
        if (EditorGUI.EndChangeCheck())
        {
            result = null;
            forwardCurve = null;
            bladePoints.Clear();
            ClearLiveMeasurements();
        }
        EditorGUI.EndDisabledGroup();
        bool selectionReady = attacker != null && defender != null && attack != null;
        if (attack is EnemyAttackData && !Application.isPlaying)
            EditorGUILayout.HelpBox("편집 모드는 원본 클립과 정지 캡슐을 측정합니다. AI 시작 거리를 정하려면 플레이 모드에서 실제 캐릭터의 판정으로 확인하세요.", MessageType.Info);
        using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode || !selectionReady))
        {
            if (GUILayout.Button("원본 클립 측정"))
            {
                try
                {
                    result = CombatReachBaker.MeasureAttack(attacker, defender, attack, clip, out forwardCurve, out firstContactReport, comboStartDistance, scanDistance);
                }
                catch (InvalidOperationException error)
                {
                    result = error.Message;
                }

                scroll = Vector2.zero;
                frame = forwardCurve?.lastFrame ?? 0f;
            }
        }

        if (Application.isPlaying && attack is EnemyAttackData liveAttack)
            DrawLiveReach(liveAttack);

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
        if (forwardCurve != null)
        {
            frame = EditorGUILayout.Slider("모션 프레임", frame, 0f, forwardCurve.lastFrame);
            EditorGUILayout.LabelField("원본 누적 전진량", $"{forwardCurve.Evaluate(frame):F3} m");
        }
        EditorGUILayout.EndScrollView();
    }

    private void ClearLiveMeasurements()
    {
        commonReach = null;
        samples = 0;
        liveResult = null;
    }

    private void DrawLiveReach(EnemyAttackData liveAttack)
    {
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("실제 무기 판정으로 적 사거리 측정", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox("전투 씬의 적과 플레이어를 선택하고, 평지에서 서로 마주 본 채 검이 닿지 않을 만큼 떨어뜨리세요. 칼날로 인정할 판정점을 선택하세요. 여러 FPS로 반복하면 공통 구간만 남습니다.", MessageType.Info);
        if (attacker == null || defender == null || !attacker.scene.IsValid() || !defender.scene.IsValid()
            || !attacker.TryGetComponent(out Enemy enemy) || !defender.TryGetComponent(out CharacterController body)
            || !defender.TryGetComponent<PlayerStats>(out _) || !liveAttack.HasHitWindow) return;

        using (new EditorGUI.DisabledScope(recording))
        {
            foreach (Weapon w in attacker.GetComponentsInChildren<Weapon>())
            {
                if (w.WeaponGroup != liveAttack.WeaponGroup) continue;
                foreach (Transform point in w.HitPoints)
                {
                    if (point == null) continue;
                    string key = w.Slot + "/" + point.name;
                    bool selected = bladePoints.Contains(key);
                    if (EditorGUILayout.ToggleLeft(key, selected) == selected) continue;
                    if (selected) bladePoints.Remove(key); else bladePoints.Add(key);
                    ClearLiveMeasurements();
                }
            }
            liveFps = EditorGUILayout.IntPopup("시뮬레이션 FPS", liveFps, new[] { "60", "30", "15" }, new[] { 60, 30, 15 });
            if (bladePoints.Count > 0 && GUILayout.Button("사거리 밖에서 재생 · 칼날 거리 후보 측정"))
                MeasureLive(enemy, body, liveAttack, false);
            if (GUILayout.Button("현재 거리에서 재생 · 실제 첫 접촉 확인"))
                MeasureLive(enemy, body, liveAttack, true);
            if (samples > 0 && GUILayout.Button("누적 측정 지우기")) ClearLiveMeasurements();
        }
        if (recording && GUILayout.Button("측정 중단")) EndRecording();
        if (!string.IsNullOrEmpty(liveResult)) EditorGUILayout.HelpBox(liveResult, MessageType.None);
    }

    private async void MeasureLive(Enemy enemy, CharacterController body, EnemyAttackData data, bool checkContact)
    {
        previousCaptureDelta = Time.captureDeltaTime;
        recording = true;
        int id = ++recordingId;
        try
        {
            Time.captureFramerate = liveFps;
            await Awaitable.NextFrameAsync();
            if (!recording || id != recordingId) return;
            if (enemy == null || body == null || Time.timeScale <= 0f || enemy.StateMachine.CurrentState != enemy.StateMachine.EnemyGroundedState)
                throw new InvalidOperationException("적이 평상 상태일 때 측정하세요.");
            liveSwing = new CombatReachBaker.LiveSwing(enemy, body, data);
            enemy.StateMachine.EnemyAttackState.PreviewForReach(data);
            if (enemy.Combat.CurrentAttack != data) throw new InvalidOperationException("선택한 공격을 시작하지 못했습니다.");
            while (recording && id == recordingId && enemy != null && enemy.Combat.CurrentAttack == data && (!checkContact || liveSwing.FirstDamagePoint == null))
                await Awaitable.NextFrameAsync();
            if (!recording || id != recordingId) return;
            if (enemy == null || body == null) throw new InvalidOperationException("측정 대상이 사라졌습니다.");
            if (checkContact)
            {
                liveResult = $"{liveFps}fps · 실제 시작 {liveSwing.StartGap:F4}m · 첫 접촉: {liveSwing.FirstDamagePoint ?? "미접촉"}" +
                    (liveSwing.FirstDamagePoint != null ? $" · {liveSwing.Defense} · HP 감소 {liveSwing.HealthLost:F1}" : "");
                return;
            }
            HashSet<int> ticks = liveSwing.Measure(bladePoints);
            if (commonReach == null) commonReach = ticks; else commonReach.IntersectWith(ticks);
            samples++;
            liveResult = CombatReachBaker.LiveSwing.TryGetBand(commonReach, out float min, out float max)
                ? $"{samples}회 교집합 · 최근 {liveFps}fps: {min:F3}~{max:F3}m, 중간값 {(min + max) * 0.5f:F4}m"
                : $"{samples}회 교집합: 연속된 칼날 접촉 구간 없음";
        }
        catch (Exception error) { liveResult = error.Message; }
        finally { if (id == recordingId) EndRecording(); Repaint(); }
    }

    private void OnDisable() => EndRecording();

    private void EndRecording()
    {
        if (!recording) return;
        recording = false;
        liveSwing?.Dispose();
        liveSwing = null;
        Time.captureDeltaTime = previousCaptureDelta;
    }
}

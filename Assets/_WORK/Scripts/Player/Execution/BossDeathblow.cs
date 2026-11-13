using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.Playables;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.Timeline;

[RequireComponent(typeof(PlayerExecution))]
[DisallowMultipleComponent]
public class BossDeathblow : MonoBehaviour
{
    private enum Phase { Inactive, BeforePause, AwaitingInput, Resumed }

    [Header("베기 입력 대기")]
    [SerializeField] private TimelineAsset finalCutTimeline;
    [Tooltip("마무리 입력을 기다릴 Timeline 시간(초)")]
    [SerializeField, Min(0f)] private float finalCutPauseTime;
    [SerializeField] private Volume finalCutFocus;
    [SerializeField] private AudioSource heartbeat;
    [SerializeField, Range(-24f, 0f)] private float bgmDuckDecibels = -9f;

    public bool IsActive => phase != Phase.Inactive;
    public bool IsAwaitingInput => phase == Phase.AwaitingInput;
    public Enemy Target { get; private set; }

    private PlayerInputBuffer inputBuffer;
    private PlayerExecution execution;
    private PlayableDirector director;
    private Phase phase;
    private Playable timelineRoot;
    private double playbackSpeed;
    private UnityEngine.Camera focusCamera;
    private VolumeProfile focusProfile;
    private DepthOfField depthOfField;
    private Vignette vignette;
    private AudioMixer audioMixer;
    private const string BgmDuckParameter = "FinalCutBGMDuck";

    //================================== 주요 로직 =================================

    private void Update()
    {
        if (phase == Phase.BeforePause)
        {
            PauseFinalCut(director);
            return;
        }

        if (!IsAwaitingInput || inputBuffer.ReadBufferedCommand() != ActionCommand.Attack)
            return;

        inputBuffer.Clear();
        phase = Phase.Resumed;
        ReleaseFinalCut();
    }

    private void LateUpdate()
    {
        if (!IsAwaitingInput || Target == null || depthOfField == null)
            return;

        if (focusCamera == null)
            focusCamera = UnityEngine.Camera.main;
        if (focusCamera == null)
            return;

        Transform point = Target.LockOnPoint != null ? Target.LockOnPoint : Target.transform;
        Vector3 focus = focusCamera.WorldToViewportPoint(point.position);
        depthOfField.focusDistance.value = Mathf.Max(0.1f, focus.z);
        if (vignette != null)
            vignette.center.value = new Vector2(Mathf.Clamp01(focus.x), Mathf.Clamp01(focus.y));
        finalCutFocus.weight = 1f;
    }

    //================================== 초기화 및 구독 =================================

    private void Awake()
    {
        inputBuffer = GetComponent<PlayerInputHandler>().Buffer;
        execution = GetComponent<PlayerExecution>();
        director = GetComponent<PlayableDirector>();
        if (heartbeat != null && heartbeat.outputAudioMixerGroup != null)
            audioMixer = heartbeat.outputAudioMixerGroup.audioMixer;

        if (finalCutFocus != null)
        {
            focusProfile = finalCutFocus.profile;
            focusProfile.TryGet(out depthOfField);
            focusProfile.TryGet(out vignette);
        }
    }

    private void OnEnable()
    {
        execution.OnExecuteStart += HandleDeathblowStarted;
        execution.OnExecuteEnd += End;
        director.played += PauseFinalCut;
    }

    private void OnDisable()
    {
        execution.OnExecuteStart -= HandleDeathblowStarted;
        execution.OnExecuteEnd -= End;
        director.played -= PauseFinalCut;
        End();
    }

    private void OnDestroy()
    {
        if (focusProfile == null)
            return;

        foreach (VolumeComponent component in focusProfile.components)
            Destroy(component);
        Destroy(focusProfile);
    }

    //================================== Timeline 정지 및 입력 대기 =================================

    private void PauseFinalCut(PlayableDirector director)
    {
        if (phase != Phase.BeforePause || director.state != PlayState.Playing)
            return;

        //finalCut 직전에 멈추기
        if (director.time + Time.deltaTime < finalCutPauseTime)
            return;

        PlayableGraph graph = director.playableGraph;
        if (!graph.IsValid() || graph.GetRootPlayableCount() == 0)
            return;

        timelineRoot = graph.GetRootPlayable(0);
        playbackSpeed = timelineRoot.GetSpeed();
        director.time = finalCutPauseTime;
        director.Evaluate();
        timelineRoot.SetSpeed(0d);
        phase = Phase.AwaitingInput;
        inputBuffer.Clear();
        SFXSetting(true);
    }

    private void ReleaseFinalCut()
    {
        if (timelineRoot.IsValid())
            timelineRoot.SetSpeed(playbackSpeed);
        timelineRoot = default;

        SFXSetting(false);
        if (finalCutFocus != null)
            finalCutFocus.weight = 0f;
    }

    private void SFXSetting(bool on)
    {
        if (on)
        {
            if (audioMixer != null)
                audioMixer.SetFloat(BgmDuckParameter, bgmDuckDecibels);
            if (heartbeat != null)
                heartbeat.Play();
            return;
        }

        if (heartbeat != null)
            heartbeat.Stop();
        if (audioMixer != null)
            audioMixer.ClearFloat(BgmDuckParameter);
    }

    //================================== 마지막 베기 준비 =================================

    private void HandleDeathblowStarted(DeathblowPlan plan)
    {
        Enemy target = plan.Target;
        if (!target.isActiveAndEnabled || target.Stats.CurrentLife != 1)
            return;

        EnemyData data = target.Stats.Data;
        if (data == null || !data.waitForFinalCutInput)
            return;

        if (plan.Timeline != finalCutTimeline || finalCutPauseTime <= 0f || finalCutPauseTime >= plan.Timeline.duration)
            return;

        Target = target;
        phase = Phase.BeforePause;
    }



    //================================== 종료 정리 =================================

    private void End()
    {
        if (!IsActive)
            return;

        if (IsAwaitingInput)
            ReleaseFinalCut();

        inputBuffer.Clear();
        Target = null;
        phase = Phase.Inactive;
    }
}

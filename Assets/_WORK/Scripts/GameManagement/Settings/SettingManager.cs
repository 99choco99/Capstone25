using UnityEngine;
using SoundEffectManager;
using System.Collections.Generic;

public class SettingManager : MonoBehaviour
{
    public static SettingManager Instance;

    [SerializeField, Range(0f, 1f)] private float defaultBGMVolume = 0.5f;
    [SerializeField, Range(0f, 1f)] private float defaultSFXVolume = 0.5f;

    public float BGMVolume { get; private set; }
    public float SFXVolume { get; private set; }
    public float MouseSensitivity { get; private set; }

    public IReadOnlyList<Vector2Int> AvailableResolutions => availableResolutions;
    public int ResolutionIndex { get; private set; } = -1;

    private readonly List<Vector2Int> availableResolutions = new();

    private const string BGM_KEY = "BGMVolume";
    private const string SFX_KEY = "SFXVolume";
    private const string SENS_KEY = "MouseSensitivity";
    private const string WIDTH_KEY = "ScreenWidth";
    private const string HEIGHT_KEY = "ScreenHeight";
    public const float DefaultMouseSensitivity = 0.3f;

    private void Awake()
    {
        if (Instance != null)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);

        BGMVolume = PlayerPrefs.GetFloat(BGM_KEY, defaultBGMVolume);
        SFXVolume = PlayerPrefs.GetFloat(SFX_KEY, defaultSFXVolume);
        MouseSensitivity = PlayerPrefs.GetFloat(SENS_KEY, DefaultMouseSensitivity);
        RefreshResolutions();
    }

    private void Start()
    {
        SoundManager soundManager = SoundManager.Instance;
        soundManager.SetBGMVolume(BGMVolume);
        soundManager.SetSFXVolume(SFXVolume);
        LoadResolution();
    }

    /// <summary>
    /// BGM 볼륨 설정
    /// </summary>
    public void SetBGMVolume(float volume)
    {
        BGMVolume = volume;
        SoundManager.Instance.SetBGMVolume(volume);
        PlayerPrefs.SetFloat(BGM_KEY, volume);
    }

    /// <summary>
    /// 효과음 설정
    /// </summary>
    public void SetSFXVolume(float volume)
    {
        SFXVolume = volume;
        SoundManager.Instance.SetSFXVolume(volume);
        PlayerPrefs.SetFloat(SFX_KEY, volume);
    }

    /// <summary>
    /// 마우스 감도 설정
    /// </summary>
    public void SetMouseSensitivity(float sensitivity)
    {
        MouseSensitivity = sensitivity;
        PlayerPrefs.SetFloat(SENS_KEY, sensitivity);
    }

    /// <summary>
    /// 가능한 해상도 등록
    /// </summary>
    public void RefreshResolutions()
    {
        availableResolutions.Clear();
        foreach (Resolution resolution in Screen.resolutions)
            AddResolutionOption(new Vector2Int(resolution.width, resolution.height));

        Vector2Int currentSize = new(Screen.width, Screen.height);

        if (Screen.fullScreenMode != FullScreenMode.ExclusiveFullScreen || availableResolutions.Count == 0)
            AddResolutionOption(currentSize);

        availableResolutions.Sort((left, right) =>
        {
            int width = left.x.CompareTo(right.x);
            return width != 0 ? width : left.y.CompareTo(right.y);
        });
        ResolutionIndex = availableResolutions.IndexOf(currentSize);
    }

    /// <summary>
    /// 가능한 해상도 옵션 추가
    /// </summary>
    private void AddResolutionOption(Vector2Int size)
    {
        if (size.x > 0 && size.y > 0 && !availableResolutions.Contains(size))
            availableResolutions.Add(size);
    }

    /// <summary>
    /// 해상도 설정
    /// </summary>
    public bool SetResolution(int index)
    {
        if (index < 0 || index >= availableResolutions.Count)
            return false;

        Vector2Int size = availableResolutions[index];
        Screen.SetResolution(size.x, size.y, Screen.fullScreenMode);
        ResolutionIndex = index;
        PlayerPrefs.SetInt(WIDTH_KEY, size.x);
        PlayerPrefs.SetInt(HEIGHT_KEY, size.y);
        return true;
    }

    /// <summary>
    /// 해상도 불러오기
    /// </summary>
    private void LoadResolution()
    {
        Vector2Int savedSize = new(PlayerPrefs.GetInt(WIDTH_KEY), PlayerPrefs.GetInt(HEIGHT_KEY));
        SetResolution(availableResolutions.IndexOf(savedSize));
    }

}

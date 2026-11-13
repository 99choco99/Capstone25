using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class SettingsUI : UIBase
{
    [Header("UI Sliders")]
    [SerializeField] private Slider bgmSlider;
    [SerializeField] private Slider sfxSlider;
    [SerializeField] private Slider sensitivitySlider;

    [Header("Resolution")]
    [SerializeField] private TextMeshProUGUI resolutionText;
    [SerializeField] private Button previousResolutionButton;
    [SerializeField] private Button nextResolutionButton;

    public override void Initialize()
    {
        bgmSlider.onValueChanged.AddListener(value => SettingManager.Instance.SetBGMVolume(value));
        sfxSlider.onValueChanged.AddListener(value => SettingManager.Instance.SetSFXVolume(value));
        sensitivitySlider.onValueChanged.AddListener(value => SettingManager.Instance.SetMouseSensitivity(value));

        previousResolutionButton.onClick.AddListener(() => ChangeResolution(-1));
        nextResolutionButton.onClick.AddListener(() => ChangeResolution(1));
    }

    public override void Open()
    {
        SettingManager manager = SettingManager.Instance;
        bgmSlider.SetValueWithoutNotify(manager.BGMVolume);
        sfxSlider.SetValueWithoutNotify(manager.SFXVolume);
        sensitivitySlider.SetValueWithoutNotify(manager.MouseSensitivity);
        manager.RefreshResolutions();
        RefreshResolutionControls();
        base.Open();
    }

    public override void Close()
    {
        if (IsOpen)
            PlayerPrefs.Save();
        base.Close();
    }

    private void ChangeResolution(int offset)
    {
        SettingManager manager = SettingManager.Instance;
        if (manager.SetResolution(manager.ResolutionIndex + offset))
            RefreshResolutionControls();
    }

    /// <summary>
    /// 해상도 표시와 버튼 상태 갱신
    /// </summary>
    private void RefreshResolutionControls()
    {
        SettingManager manager = SettingManager.Instance;
        int index = manager.ResolutionIndex;
        Vector2Int size = index >= 0 ? manager.AvailableResolutions[index] : new(Screen.width, Screen.height);
        resolutionText.text = $"{size.x} x {size.y}";
        previousResolutionButton.interactable = index > 0;      
        nextResolutionButton.interactable = index < manager.AvailableResolutions.Count - 1;
    }
}

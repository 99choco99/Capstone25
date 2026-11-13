using Newtonsoft.Json;
using System;
using UnityEngine;

public class DataManager
{
    public static readonly DataManager Instance = new DataManager();

    public PlayerData PlayerData { get; private set; }

    public const string SaveKey = "25Capstone.Save";

    public bool HasLocalSave => PlayerPrefs.HasKey(SaveKey);
    public bool HasSavedGame => ReadSavedPlayer() != null;

    /// <summary>불러오기</summary>
    public void LoadSavedGame()
    {
        PlayerData = ReadSavedPlayer()
            ?? throw new JsonSerializationException("로컬 저장 데이터를 읽을 수 없습니다. 기존 저장 기록은 유지합니다.");
    }

    private static PlayerData ReadSavedPlayer()
    {
        string json = PlayerPrefs.GetString(SaveKey);
        if (string.IsNullOrEmpty(json))
            return null;

        try
        {
            PlayerData data = JsonConvert.DeserializeObject<PlayerData>(json);
            return IsValidPlayerData(data) ? data : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>새 게임의 진행 기록만 초기화. 음량과 감도 설정은 유지</summary>
    public void ResetLocalData()
    {
        PlayerGrowthSettings settings = PlayerGrowthSettings.Current;

        PlayerData initialData = new()
        {
            level = settings.InitialLevel,
            maxHp = settings.InitialHealth,
            currentHp = settings.InitialHealth,
            maxPosture = settings.InitialPosture,
            attackPower = settings.InitialAttackPower
        };

        if (!IsValidPlayerData(initialData))
            throw new InvalidOperationException("초기 플레이어 설정이 올바르지 않습니다. 기존 저장 기록은 유지합니다.");

        PlayerPrefs.DeleteKey(SaveKey);
        PlayerPrefs.Save();
        PlayerData = initialData;
    }


    /// <summary>
    /// 데이터가 유효한지 검사
    /// </summary>
    private static bool IsValidPlayerData(PlayerData data)
    {
        return data != null && data.level >= 1 && data.exp >= 0 && data.abilityPoint >= 0
            && IsPositiveStat(data.maxHp)
            && data.currentHp >= 0f && float.IsFinite(data.currentHp)
            && IsPositiveStat(data.maxPosture)
            && IsPositiveStat(data.attackPower);
    }
    private static bool IsPositiveStat(float value) => value > 0f && float.IsFinite(value);


    /// <summary>씬을 떠나거나 저장하기 전에 현재 플레이어의 수치를 임시 저장</summary>
    public void CapturePlayerData()
    {
        Player player = Player.Instance;
        if (player == null)
            return;

        PlayerStats stats = player.Stats;
        PlayerData.level = stats.Level;
        PlayerData.exp = stats.Exp;
        PlayerData.abilityPoint = stats.AbilityPoint;
        PlayerData.maxHp = stats.MaxHp;
        PlayerData.currentHp = stats.CurrentHp;
        PlayerData.maxPosture = stats.MaxPosture;
        PlayerData.attackPower = stats.AttackPower;
    }

    /// <summary>현재 데이터를 JSON 문자열로 묶어 PlayerPrefs에 저장</summary>
    public void SaveData()
    {
        if (!IsValidPlayerData(PlayerData))
            throw new InvalidOperationException("저장할 플레이어 데이터가 없습니다. 기존 저장 기록은 유지합니다.");

        string json = JsonConvert.SerializeObject(PlayerData);
        PlayerPrefs.SetString(SaveKey, json);
        PlayerPrefs.Save();
    }
}

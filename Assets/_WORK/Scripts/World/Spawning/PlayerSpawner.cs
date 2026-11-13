using UnityEngine;

public class PlayerSpawner
{
    public static PlayerSpawner Instance { get; private set; }

    private readonly Player playerPrefab;
    private Transform spawnPoint;

    public static void Init(GameObject prefab)
    {
        Instance ??= new PlayerSpawner(prefab);
    }

    private PlayerSpawner(GameObject playerPrefab)
    {
        if (playerPrefab == null)
            throw new System.ArgumentNullException(nameof(playerPrefab), "플레이어 프리팹이 연결되지 않았습니다.");
        if (!playerPrefab.TryGetComponent(out Player playerComponent))
            throw new System.ArgumentException("플레이어 프리팹의 루트에 Player 컴포넌트가 필요합니다.", nameof(playerPrefab));

        this.playerPrefab = playerComponent;
    }


    //=============== 스폰 포인트 등록 및 해제 ============================

    public void RegisterSpawnPoint(Transform point)
    {
        if (point != null)
        {
            spawnPoint = point;
        }
    }

    public void UnregisterSpawnPoint(Transform point)
    {
        if (spawnPoint == point)
            spawnPoint = null;
    }


    //============================ 플레이어 스폰 및 제거=======================

    /// <summary>
    /// 플레이어 생성
    /// </summary>
    public Player SpawnPlayer(PlayerData playerData)
    {
        if (Player.Instance != null)
        {
            return Player.Instance;
        }
        // 데이터가 없으면 초기화할 수 없으므로 생성하기 전에 호출 오류를 알립니다.
        if (playerData == null)
            throw new System.ArgumentNullException(nameof(playerData));
        if (spawnPoint == null)
            throw new System.InvalidOperationException("플레이어를 생성할 SpawnPoint가 등록되지 않았습니다.");

        spawnPoint.GetPositionAndRotation(out Vector3 finalPosition, out Quaternion finalRotation);

        Player playerComponent = GameObject.Instantiate(playerPrefab, finalPosition, finalRotation);
        try
        {
            playerComponent.Init(playerData);
            return playerComponent;
        }
        catch
        {
            GameObject.Destroy(playerComponent.gameObject);
            throw;
        }
    }
}

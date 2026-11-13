using System.Collections;
using UnityEngine;

/// <summary>고정된 스폰 위치마다 무작위 종류의 적을 한 마리씩 배치</summary>
public class EnemySpawner : MonoBehaviour
{
    [Tooltip("일반 적 프리팹")]
    [SerializeField] private GameObject[] enemyPrefabs;
    [Tooltip("스폰 장소")]
    [SerializeField] private Transform[] spawnPoints;

    private IEnumerator Start()
    {
        while (Player.Instance == null)
            yield return null;

        if (enemyPrefabs == null || enemyPrefabs.Length == 0 || spawnPoints == null)
            yield break;

        foreach (Transform point in spawnPoints)
        {
            GameObject prefab = enemyPrefabs[Random.Range(0, enemyPrefabs.Length)];
            Instantiate(prefab, point.position, point.rotation, transform);
        }
    }
}

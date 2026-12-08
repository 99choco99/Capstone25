# 25Capstone | 1인 개발 3D 검술 액션

적의 검을 튕겨 반격 기회를 만들고, 체간을 무너뜨려 인살하는 1인 개발 3D 검술 액션입니다.

![검이 방패에 부딪힌 뒤 이어지는 근접 공방](docs/media/guard-exchange.gif)

[개발 과정 · Notion](https://app.notion.com/p/430b607c6aa381918b2afedffa53ce5f) · [포트폴리오 기준 소스](https://github.com/99choco99/Capstone25/tree/cfcfb5800c54dd2a79e8157f3ad8de8a678cdcd8)

**Unity 6.3 LTS · C# · Windows PC.** 공격 판정과 체간 처리, 적의 행동 선택, 사거리 측정 도구, 인살 진행과 카메라 제어를 직접 구현했습니다. 캐릭터 모션에는 외부 애니메이션 에셋을, 카메라와 인살 연출에는 Cinemachine과 Timeline을 사용했습니다.

## 대표 문제 해결

| 사례 | 구현과 확인 | 코드 |
| --- | --- | --- |
| 패링 뒤 첫 반격은 확정타여야 할까? | 반동이 끝나기 전에도 적이 새 공격을 보고 가드를 선택할 수 있게 했습니다. 적 3종 × 난수 시드 6개의 동일한 조건에서 즉시 반격을 맞은 횟수는 세 설계에서 18회 → 13회 → 3회였습니다. | [반동 중 가드와 자연 복귀 분기](https://github.com/99choco99/Capstone25/blob/cfcfb5800c54dd2a79e8157f3ad8de8a678cdcd8/Assets/_WORK/Scripts/Enemies/States/EnemyAttackState.cs#L109-L121) |
| 빠른 칼의 중복·누락 판정 | 한 번의 베기에서 맞은 대상을 기억하고, 타격 구간에는 직전 프레임부터 현재까지 무기 판정점이 지나간 길을 검사합니다. | [무기 궤적 검사](https://github.com/99choco99/Capstone25/blob/cfcfb5800c54dd2a79e8157f3ad8de8a678cdcd8/Assets/_WORK/Scripts/Combat/Weapons/Weapon.cs#L139-L177) |
| 새 모션의 사거리를 감으로 정하지 않으려면? | 에디터에서 정지한 대상과의 거리를 0.025m씩 바꿔, 타격 구간에 칼날이 먼저 닿는 표본을 찾습니다. 가장 넓은 연속 명중 구간의 중간값을 대표 거리로 씁니다. | [명중 구간을 찾는 루프](https://github.com/99choco99/Capstone25/blob/cfcfb5800c54dd2a79e8157f3ad8de8a678cdcd8/Assets/_WORK/Scripts/Combat/Editor/CombatReachBaker.cs#L39-L76) |

## Dialogue & Quest Graph 사용 사례

NPC의 대화와 수락·거절, 전투 목표, 완료 보고와 보상 순서는 별도로 제작한 Unity 패키지 **Dialogue & Quest Graph**에서 편집했습니다. 25Capstone은 적 사망을 퀘스트 이벤트로 전달하고, 플레이어가 목표 달성 후 NPC에게 보고하면 게임의 경험치 지급 메서드를 실행합니다.

[게임의 퀘스트 그래프](https://github.com/99choco99/Capstone25/blob/b8274bdc3889e54a60a5a92f3d3b1939ebd5a364/Assets/_WORK/Data/DialogueQuest/Graphs/Quest.asset) · [패키지 저장소](https://github.com/99choco99/Dialogue-Quest-Graph) · [패키지 릴리스와 설치 방법](https://github.com/99choco99/Dialogue-Quest-Graph/releases/tag/v1.1.0)

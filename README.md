# 25Capstone | 1인 개발 3D 검술 액션

적의 검을 튕겨 반격 기회를 만들고, 체간을 무너뜨려 인살하는 1인 개발 3D 검술 액션입니다.

![검이 방패에 부딪힌 뒤 이어지는 근접 공방](docs/media/guard-exchange.gif)

[개발 과정 · Notion](https://app.notion.com/p/430b607c6aa381918b2afedffa53ce5f) · [이전 포트폴리오 시점의 소스](https://github.com/99choco99/Capstone25/tree/cfcfb5800c54dd2a79e8157f3ad8de8a678cdcd8)

**Unity 6.3 LTS · C# · Windows PC.** 공격 판정과 체간 처리, 적의 행동 선택, 사거리 측정 도구, 인살 진행과 카메라 제어를 직접 구현했습니다. 캐릭터 모션에는 외부 애니메이션 에셋을, 카메라와 인살 연출에는 Cinemachine과 Timeline을 사용했습니다.

## 대표 문제 해결

| 사례 | 구현과 확인 | 코드 |
| --- | --- | --- |
| 패링 뒤 첫 반격은 확정타여야 할까? | 반동이 끝나기 전에도 적이 새 공격을 보고 가드를 선택할 수 있게 했습니다. 세 설계를 비교했던 시험에서, 적 3종에 각각 같은 난수 시드 6개를 적용했을 때 즉시 반격을 맞은 횟수는 18회 → 13회 → 3회였습니다. | [반동 중 가드와 자연 복귀 분기](Assets/_WORK/Scripts/Enemies/States/EnemyAttackState.cs#L109-L119) |
| 빠른 칼의 중복·누락 판정 | 한 번의 베기에서 맞은 대상을 기억하고, 직전 프레임과 현재 프레임 사이에서 타격 구간과 겹치는 부분만 잘라 무기 판정점이 지나간 길을 검사합니다. | [무기 궤적 검사](Assets/_WORK/Scripts/Combat/Weapons/Weapon.cs#L125-L172) |
| 렌더 프레임이 줄어도 창 공격이 맞을까? | 창 적은 1/60초 고정 틱에서 애니메이션을 갱신한 뒤 무기 판정을 실행합니다. Play Mode에서 정지한 정면 수비자를 상대로 저장된 시작 거리에서 창 공격 13종을 각각 단독 실행했습니다. 렌더 간격을 60·30·15fps로 고정한 세 조건 모두 13/13 명중했습니다. 다른 적이나 실제 기기의 프레임 드롭을 검증한 수치는 아닙니다. | [애니메이션 갱신 뒤 판정](Assets/_WORK/Scripts/Enemies/Animation/EnemyAnimationEventHandler.cs#L45-L67) |
| 새 모션의 사거리를 감으로 정하지 않으려면? | [측정 씬](Assets/_WORK/Scenes/CombatReachTest.unity)에서 공격 데이터와 적을 선택하고 Play를 누릅니다. 플레이어 공격이면 선택한 적의 몸통을, 적 공격이면 플레이어의 몸통을 본뜬 정지 캡슐을 씁니다. 기록한 칼날 궤적을 0.25m 간격으로 대조해 처음·마지막으로 맞은 거리와 두 값의 산술평균을 Console에 출력합니다. Play 중에는 **사거리 측정** 버튼으로 다시 잴 수 있습니다. | [거리 검사와 출력](Assets/_WORK/Scripts/Combat/CombatReachBaker.cs#L119-L142) |

측정 씬에서는 타격 공격 59개를 공격자·수비자 조합으로 나눈 98조건 모두에서 거리값이 출력됐습니다. 이는 중간값에서 실전 명중을 보장한다는 뜻은 아닙니다. Baker는 결과를 공격 데이터에 자동 저장하지 않습니다. [적 AI의 타격 공격 시작 범위](Assets/_WORK/Scripts/Enemies/Data/EnemyAttackData.cs#L100-L104)는 공격 데이터에 저장된 최소 거리부터 최소·최대의 중간값까지입니다.

## Dialogue & Quest Graph 사용 사례

NPC의 대화와 수락·거절, 전투 목표, 완료 보고와 보상 순서는 별도로 제작한 Unity 패키지 **Dialogue & Quest Graph**에서 편집했습니다. 25Capstone은 적 사망을 퀘스트 이벤트로 전달하고, 플레이어가 목표 달성 후 NPC에게 보고하면 게임의 경험치 지급 메서드를 실행합니다.

[게임의 퀘스트 그래프](https://github.com/99choco99/Capstone25/blob/b8274bdc3889e54a60a5a92f3d3b1939ebd5a364/Assets/_WORK/Data/DialogueQuest/Graphs/Quest.asset) · [패키지 저장소](https://github.com/99choco99/Dialogue-Quest-Graph) · [패키지 릴리스와 설치 방법](https://github.com/99choco99/Dialogue-Quest-Graph/releases/tag/v1.1.0)

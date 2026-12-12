# 25Capstone | 1인 개발 3D 검술 액션

적의 검을 튕겨 되치고, 적의 자세가 무너지면 인살로 마무리하는 게임입니다.

![검이 방패에 부딪힌 뒤 이어지는 근접 공방](docs/media/guard-exchange.gif)

[개발 과정과 실험 결과 보기](https://app.notion.com/p/430b607c6aa381918b2afedffa53ce5f)

**Unity 6.3 LTS · C# · Windows PC.** 공격 판정과 체간 처리, 적의 행동 선택, 사거리 측정 도구, 인살 진행과 카메라 제어를 직접 구현했습니다. 캐릭터 모션에는 외부 애니메이션 에셋을, 카메라와 인살 연출에는 Cinemachine과 Timeline을 사용했습니다.

## 대표 문제 해결

| 사례 | 구현과 확인 | 코드 |
| --- | --- | --- |
| 패링 뒤 첫 반격은 확정타여야 할까? | 적이 반동 중에도 새 공격을 보고 가드를 준비하게 했습니다. 적 3종 × 시드 6개로 세 설계를 비교한 당시, 적이 플레이어의 첫 반격을 막지 못하고 맞은 횟수는 **18/18 → 13/18 → 3/18**이었습니다. | [반동 중 가드와 복귀](Assets/_WORK/Scripts/Enemies/States/EnemyAttackState.cs#L111-L122) |
| 빠른 칼은 왜 두 번 맞거나 아예 빗나갈까? | 한 번의 베기에서 같은 상대는 한 번만 맞힙니다. 빠른 베기는 두 프레임 사이에 칼날이 지나온 길 중 타격 구간에 해당하는 부분만 검사합니다. | [무기 궤적 검사](Assets/_WORK/Scripts/Combat/Weapons/Weapon.cs#L136-L207) |
| 화면이 덜 그려져도 창 공격이 닿을까? | 창을 쓰는 적은 1/60초마다 애니메이션을 갱신한 뒤 무기를 검사합니다. 당시 저장된 시작 거리에서 정면에 멈춘 수비자를 상대로 창 공격 13종을 각각 실행한 결과, 렌더 간격을 60·30·15fps로 고정한 세 조건 모두 **13/13 명중**했습니다. | [애니메이션 갱신 뒤 판정](Assets/_WORK/Scripts/Enemies/Animation/EnemyAnimationEventHandler.cs#L45-L67) |
| 새 모션의 사거리를 감으로 정하지 않으려면? | 공격을 한 번 실행해 기록한 칼날 궤적을 정지한 몸통에 25cm 간격으로 대조합니다. 처음·마지막으로 닿은 거리와 두 값의 산술평균을 구합니다. | [거리 검사와 출력](Assets/_WORK/Scripts/Combat/CombatReachBaker.cs#L119-L142) |

**검증 범위:** 창 공격 시험은 실제 기기의 불규칙한 프레임 드롭이나 다른 적의 콤보를 검증한 것이 아닙니다. 별도의 사거리 측정 시험에서는 타격 공격 59개로 구성한 공격자·수비자 조합 98개 모두에서 거리값이 출력됐습니다. 이 중간값이 이동하는 상대에 대한 명중을 보장하지는 않습니다.

**직접 사거리 재기:** [측정 씬](Assets/_WORK/Scenes/CombatReachTest.unity)에서 공격 데이터와 적을 고르고 Play를 누릅니다. 결과는 콘솔에 출력되며 공격 데이터는 바뀌지 않습니다. Play 중에는 **사거리 측정** 버튼으로 다시 잴 수 있습니다. [적 AI가 타격 공격을 시작하는 기본 범위](Assets/_WORK/Scripts/Enemies/Data/EnemyAttackData.cs#L97-L101)는 저장된 최소 거리부터 최소·최대의 중간값까지입니다.

## 대화·퀘스트 그래프 적용 사례

NPC의 대화와 수락·거절, 전투 목표, 완료 보고와 보상 순서는 별도로 제작한 Unity 패키지 **Dialogue & Quest Graph**에서 편집했습니다. 25Capstone은 적 사망을 퀘스트 이벤트로 전달하고, 플레이어가 목표 달성 후 NPC에게 보고하면 게임의 경험치 지급 메서드를 실행합니다.

[게임에 적용한 퀘스트 그래프](Assets/_WORK/Data/DialogueQuest/Graphs/Quest.asset) · [패키지 저장소](https://github.com/99choco99/Dialogue-Quest-Graph) · [패키지 릴리스와 설치 방법](https://github.com/99choco99/Dialogue-Quest-Graph/releases/tag/v1.1.0)

이 포트폴리오의 리팩토링 버전은 [develop](https://github.com/99choco99/Capstone25/tree/develop)에 있습니다. [이전 구현 보기](https://github.com/99choco99/Capstone25/tree/cfcfb5800c54dd2a79e8157f3ad8de8a678cdcd8)

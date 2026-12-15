# 검흔 | 3인칭 검술 액션 (25Capstone)

**검흔**은 적의 연격을 막고 마지막 검을 쳐내 반격하는 3인칭 액션 게임입니다. 관리자의 도전을 수락하고 일반 적 8명과 보스 1명을 쓰러뜨린 뒤 돌아와 보상을 받습니다.

![검이 방패에 부딪힌 뒤 이어지는 근접 공방](docs/media/guard-exchange.gif)

검을 쳐내면 먼저 공격할 틈이 생기지만, 상대도 다시 막거나 받아칠 수 있습니다. 공격을 주고받으며 상대의 **체간** 게이지를 채우면 자세가 무너집니다. 이때 **인살**로 마무리할 수 있습니다.

**대표 구현** · [적 AI의 반격 선택](Assets/_WORK/Scripts/Enemies/AI/EnemyAIController.cs#L166-L191) · [빠른 검의 궤적 판정](Assets/_WORK/Scripts/Combat/Weapons/Weapon.cs#L136-L207) · [개발 과정과 실험 결과](https://app.notion.com/p/430b607c6aa381918b2afedffa53ce5f)

**1인 개발** · 2025.02–11 웹 RPG 개발 · 2026.08–12 PC 버전 전투·AI·카메라 재설계

**Unity 6.3 LTS · C# · Windows PC.** 공격 판정과 체간 처리, 적의 행동 선택, 사거리 측정 도구, 인살 진행과 카메라 제어를 직접 구현했습니다. 캐릭터 모션에는 외부 애니메이션 에셋을, 카메라와 인살 연출에는 Cinemachine과 Timeline을 사용했습니다.

## 연격이 끝나야 반격할 틈이 생기도록

적의 첫 검을 쳐내기만 해도 연격 전체가 끊기면 다음 공격을 살필 필요가 없었습니다. 그래서 [후속타가 남은 적](Assets/_WORK/Scripts/Enemies/Data/EnemyAttackData.cs#L61)은 패링을 당해도 연격을 이어 가게 했습니다. 가드 가능한 일반 공격 중 후속타가 없는 공격만 반동으로 끊깁니다. [강공격과 위협 공격](Assets/_WORK/Scripts/Combat/Attacks/AttackData.cs#L53-L55)은 이 대상에서 제외합니다.

플레이어의 [기본 패링 시간](Assets/_WORK/Scripts/Combat/Settings/CombatSettings.cs#L46)은 0.15초입니다. 적은 [직전 공격이 닿아 이어지는 연격](Assets/_WORK/Scripts/Enemies/States/EnemyAttackState.cs#L24-L26) 중에는 경직에 저항하고, [뒤로 2m 이상 물러날 여유가 있을 때](Assets/_WORK/Scripts/Enemies/AI/EnemyAIController.cs#L323-L325)만 뒤점프를 고려합니다.

## 대표 문제 해결

| 사례 | 구현과 확인 | 코드 |
| --- | --- | --- |
| 패링 뒤 첫 반격은 확정타여야 할까? | 적이 반동 중에도 새 공격을 보고 가드를 준비하게 했습니다. 적 3종 × 시드 6개로 세 설계를 비교한 당시, 적이 플레이어의 첫 반격을 막지 못하고 맞은 횟수는 **18/18 → 13/18 → 3/18**이었습니다. | [반동 중 가드와 복귀](Assets/_WORK/Scripts/Enemies/States/EnemyAttackState.cs#L108-L121) |
| 빠른 칼은 왜 두 번 맞거나 아예 빗나갈까? | 한 번의 베기에서 같은 상대는 한 번만 맞힙니다. 빠른 베기는 두 프레임 사이에 칼날이 지나온 길 중 타격 구간에 해당하는 부분만 검사합니다. | [무기 궤적 검사](Assets/_WORK/Scripts/Combat/Weapons/Weapon.cs#L136-L207) |
| 화면이 덜 그려져도 창 공격이 닿을까? | 플레이어와 적 모두 1/60초마다 애니메이션을 갱신한 뒤 공격을 판정합니다. 창 공격 13종을 당시 설정된 시작 거리에서 정지한 상대에게 사용했을 때, 60·30·15fps 세 조건에서 각각 **13/13 명중**했습니다. | [플레이어](Assets/_WORK/Scripts/Player/Animation/PlayerAnimationEventHandler.cs#L39-L52) · [적](Assets/_WORK/Scripts/Enemies/Animation/EnemyAnimationEventHandler.cs#L41-L53) |
| 새 모션의 사거리를 감으로 정하지 않으려면? | 공격을 한 번 실행해 기록한 칼날 궤적을 정지한 몸통에 25cm 간격으로 대조합니다. 처음·마지막으로 닿은 거리와 두 값의 산술평균을 구합니다. | [거리 검사와 출력](Assets/_WORK/Scripts/Combat/CombatReachBaker.cs#L115-L138) |

**검증 범위:** 창 공격 시험은 실제 기기의 불규칙한 프레임 드롭이나 다른 적의 콤보를 검증한 것이 아닙니다. 별도의 사거리 측정 시험에서는 타격 공격 59개로 구성한 공격자·수비자 조합 98개 모두에서 거리값이 출력됐습니다. 이 중간값이 이동하는 상대에 대한 명중을 보장하지는 않습니다.

**직접 사거리 재기:** [측정 씬](Assets/_WORK/Scenes/CombatReachTest.unity)에서 공격 데이터와 적을 고르고 Play를 누릅니다. 결과는 콘솔에 출력되며 공격 데이터는 바뀌지 않습니다. Play 중에는 **사거리 측정** 버튼으로 다시 잴 수 있습니다.

**적의 공격 시작 거리:** 일반 선제공격은 [최소·최대 명중 거리 사이의 75% 지점](Assets/_WORK/Scripts/Enemies/Data/EnemyAttackData.cs#L97-L112)까지, [가드 직후와 패링 반격](Assets/_WORK/Scripts/Enemies/AI/EnemyAIController.cs#L225-L245)은 중간값까지 후보에 넣습니다. 예를 들어 1.75~3.75m에서 닿는 창 베기는 먼저 공격할 때 3.25m, 방어 후에는 2.75m가 상한입니다.

## 대화·퀘스트 그래프 적용 사례

NPC의 대화와 수락·거절, 전투 목표, 완료 보고와 보상 순서는 별도로 제작한 Unity 패키지 **Dialogue & Quest Graph**에서 편집했습니다. 적을 쓰러뜨리면 [처치 경험치](Assets/_WORK/Scripts/Enemies/Enemy.cs#L146-L162)를 즉시 받습니다. 일반 적 8명과 보스 1명을 모두 쓰러뜨리고 [NPC에게 보고](Assets/_WORK/Scripts/DialogueQuest/NPC/NPC.cs#L61-L68)하면 퀘스트 보상으로 경험치 50을 한 번 더 받습니다.

[게임에 적용한 퀘스트 그래프](Assets/_WORK/Data/DialogueQuest/Graphs/Quest.asset) · [패키지 저장소](https://github.com/99choco99/Dialogue-Quest-Graph) · [패키지 릴리스와 설치 방법](https://github.com/99choco99/Dialogue-Quest-Graph/releases/tag/v1.1.0)

[리팩토링 버전](https://github.com/99choco99/Capstone25/tree/develop) · [이전 구현 보기](https://github.com/99choco99/Capstone25/tree/053d6c371cfe7072db15f492f78317440f377c95)

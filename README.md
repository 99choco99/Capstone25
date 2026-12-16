# 검흔 · 3인칭 검술 액션

적의 연격을 받아 내고 마지막 검을 쳐내면 반격할 틈이 생깁니다. 적도 이 반격을 다시 막을 수 있습니다.<br>
공격과 패링으로 적의 체간 게이지를 채우고, 자세가 무너진 순간 인살로 마무리하는 게임입니다.

**[게임 플레이 영상 · 1분 41초](docs/media/Gumheun-Gameplay.mp4)**　·　[MP4 원본](https://raw.githubusercontent.com/99choco99/Capstone25/develop/docs/media/Gumheun-Gameplay.mp4)　·　[실행·조작](#play)　·　Unity 6.3 LTS / C# / URP / Windows PC

![첫 검을 막고, 연격의 마지막 검을 쳐낸 뒤 반격하자 적이 다시 방어하는 실제 교전](docs/media/counter-turn.gif)

00:00 도전 수락　·　00:16 첫 교전　·　00:44 반격과 회피　·　01:00 보스전　·　01:23 인살　·　01:29 보고와 성장

여러 플레이를 이어 편집했습니다. 보스 인살과 완료 보고는 테스트 환경에서 재현했습니다.

**1인 개발**　전투 판정과 적 AI, 사거리 측정 도구, 연출과 UI, 대화·퀘스트 연동<br>
**게임 진행**　관리자의 도전 수락 → 일반 적 8명과 보스 1명 처치 → 완료 보고 → 경험치 보상과 성장

[방어와 반동](#defense)　·　[적 AI](#enemy-ai)　·　[공격 판정](#hit)　·　[사거리 측정](#reach)　·　[인살](#finish)　·　[카메라](#camera)　·　[대화·퀘스트](#quest)

## 전투를 다시 만든 이유

〈세키로〉에서 몰아치던 적이 한발 물러났다가 제 검을 받아치는 모습이 인상적이었습니다. 그 공방을 직접 만들어 보고 싶었습니다.

첫 웹 RPG(2025.02–11)에서는 거래와 장비, 스킬을 늘리는 동안 정작 전투가 단조로워졌습니다. 방어 규칙 하나를 고치려 해도 여러 행동의 코드를 함께 수정해야 했습니다.<br>
PC 버전(2026.08–12)에서는 거래와 인벤토리를 덜어 내고 **한 번의 교전에서 공격권이 어떻게 바뀌는가**에 집중했습니다. 플레이어의 입력과 실행을 나눴던 것처럼, 적도 행동을 고르는 AI와 동작을 실행하는 상태로 나눴습니다.

캐릭터 동작은 [ARPGPack 등 외부 모션](Assets/ImportAsset/Animation/ARPGPack)을 사용하고, 카메라와 인살 연출은 Cinemachine과 Timeline으로 제어했습니다. 전투 코드 리팩토링과 검증에는 GPT를 활용했습니다.

## 공격을 읽는 시점과 막았다고 판정하는 시점

헛스윙에도 적은 검을 들어 대비할 수 있습니다. 하지만 검이 닿지 않았다면 패링으로 공격자를 밀어내거나 반격 기회를 얻어서는 안 됩니다. 그래서 **행동 선택, 모션 실행, 접촉 결과**를 분리했습니다.

| 한 번의 교전 | 어디에서 결정하는가 |
| --- | --- |
| 플레이어가 공격을 확정합니다. | [PlayerCombat](Assets/_WORK/Scripts/Player/Combat/PlayerCombat.cs#L51-L59)이 취소 시점이 지난 뒤 첫 타격 예정 시각을 한 번 알립니다. |
| 적이 방어 여부를 고릅니다. | [EnemyDefenseDecision](Assets/_WORK/Scripts/Enemies/AI/EnemyDefenseDecision.cs#L39-L65)은 공격 번호별로 결정을 기억합니다. 대기와 추격 중에는 [EnemyAIController](Assets/_WORK/Scripts/Enemies/AI/EnemyAIController.cs#L79-L107)가 행동을 고르고 [EnemyGroundedState](Assets/_WORK/Scripts/Enemies/States/EnemyGroundedState.cs#L30-L66)가 실행합니다. |
| 검이 닿습니다. | [수비자의 피격 처리](Assets/_WORK/Scripts/Combat/Actors/LivingEntity.cs#L89-L126)에서 실제 방어 결과와 체간 변화를 정합니다. [공격 상태](Assets/_WORK/Scripts/Enemies/States/EnemyAttackState.cs#L205-L225)는 결과에 따라 연격을 잇거나 반동을 시작합니다. |
| 적의 자세가 무너집니다. | [UI](Assets/_WORK/Scripts/Presentation/UI/HUD/EnemyUI.cs#L24-L40)는 체간 변화를 표시합니다. 인살로 [실제 처치](Assets/_WORK/Scripts/Enemies/Enemy.cs#L135-L162)가 끝나야 퀘스트 목표가 갱신됩니다. |

이렇게 나누니 적이 방어를 **고르는 확률**은 AI에서, 반동 중에도 방어를 **시작할 수 있는지**는 [공격 상태](Assets/_WORK/Scripts/Enemies/States/EnemyAttackState.cs#L108-L121)에서 바꿀 수 있습니다.

---

<a id="defense"></a>

## 01　방어와 반동 · 첫 패링에 연격이 끊기지 않도록

패링해도 체간 피해만 쌓이면 계속 막아야 했습니다. 반대로 매번 적을 튕겨 내자 첫 검만 쳐내도 연격 전체가 끊겼습니다.

![방패병의 첫 검을 쳐내도 남은 두 타가 이어지는 조건 재현](docs/media/first-parry-continue.gif)

적이 **후속타 없는 일반 공격**을 할 때만 패링으로 튕겨 냅니다. 강공격은 패링해도 반동이 없고, 붉은 느낌표가 뜨는 위협 공격은 피해야 합니다.

멀리서 쳐냈을 때는 첫 반격이 닿지 않았습니다. 평소 사거리는 그대로 두고, 방금 튕겨 낸 적을 락온한 채 쓰는 [첫 반격만 전진 거리를 보정](Assets/_WORK/Scripts/Player/States/PlayerAttackState.cs#L215-L253)했습니다. 반대로 가까이서 매번 맞던 적은 반동 중에도 방어를 준비할 수 있게 했습니다.

[반동 조건](Assets/_WORK/Scripts/Enemies/Data/EnemyAttackData.cs#L59-L61) · [반동 중 방어](Assets/_WORK/Scripts/Enemies/States/EnemyAttackState.cs#L108-L121) · [첫 반격 18회 비교](docs/Combat.md#case-6) · [방어 설계 과정](docs/Combat.md)

---

<a id="enemy-ai"></a>

## 02　적 AI · 한 걸음 더 다가오면 첫 공격도 달라집니다

멀리서 닿는 기술이 돌진 하나라면 가중치를 낮춰도 소용이 없습니다. 절반은 한 걸음 더 접근하게 했지만, 가까워진 뒤에도 방금 미룬 돌진이 다시 뽑혔습니다.

![같은 창병이 6.5m에서 출발해 돌진을 다시 뽑는 경우와 찌르기를 선택하는 경우 비교 재현](docs/media/ai-first-choice.gif)

일반 선제공격 후보가 하나뿐이고 더 다가가면 다른 기술이 닿을 때만 이 선택을 합니다. 상대도 움직이므로 **도착한 거리에서 다시 고르되 미룬 기술은 제외**합니다. [공격 선택](Assets/_WORK/Scripts/Enemies/AI/EnemyAIController.cs#L219-L269)과 [거리별 실험](docs/EnemyAI.md#case-6)에서 조건을 확인할 수 있습니다.

**6.5m 정지 상대 · 일반 적 4종과 보스 각 100회**　더 접근한 230회 중 미룬 기술의 재선택은 132회에서 0회로 줄었습니다. 전체 500회의 돌진 시작도 **402회 → 270회**로 줄었습니다.<br>
상대가 물러난 별도 시험에서는 360회 중 헛공격이 51회에서 62회로 늘었습니다. 그래도 플레이어가 돌진 하나만 기다리면 되는 전투를 피하고 싶었습니다.

### 검을 드는 순간부터 반응하면 취소한 공격에도 속습니다

접촉을 기다리면 늦고, 애니메이션의 `Attack` 태그는 취소할 수 있는 준비 동작에도 붙어 있었습니다. 그래서 첫 타격 판정을 열기 전에 **공격이 확정되는 시점**을 따로 두었습니다.

| [플레이어 평타 2타](Assets/_WORK/Data/Player/Attacks/NormalAttack/NormalAttack2.asset#L27-L28) | 적이 받는 정보 |
| --- | --- |
| 9프레임 전에 취소 | 확정 신호 없음 |
| 9프레임에 공격 확정 | 첫 판정 예정 시각 전달. 사거리와 방향 등 조건이 맞으면 방어 여부를 선택 |
| 14프레임부터 타격 검사 | 실제 접촉한 경우에만 피격·가드·패링 결과 발생 |

[공격을 감지하는 조건](Assets/_WORK/Scripts/Enemies/Perception/EnemyAttackObserver.cs#L69-L121) · [반격을 예약하는 이유](docs/EnemyAI.md#case-3) · [AI 판단 흐름](docs/EnemyAI.md)

---

<a id="hit"></a>

## 03　공격 판정 · 빠르게 지나간 검을 놓치지 않도록

검을 내밀고 거두는 동안 같은 적이 두 번 맞았습니다. 모션 전체에서 한 번만 허용하자 이번에는 양손의 검이 모두 닿아도 한쪽의 피해가 사라졌습니다.

그래서 [검마다 적용할 타격 구간을 고르고](Assets/_WORK/Scripts/Enemies/Combat/EnemyCombat.cs#L109-L121) [각 구간의 HashSet에 맞은 상대를 기록](Assets/_WORK/Scripts/Enemies/Combat/EnemyCombat.cs#L143-L150)했습니다. [쌍검 검증](docs/HitDetection.md#case-4)에서 두 검의 구간이 18~35프레임으로 같아도 각각 한 번씩 피해가 들어갔습니다.

![같은 거리와 30fps에서 창 돌진이 빗나가던 경우와 자세·판정 주기를 고친 뒤 명중한 경우](docs/media/fixed-30-duel.gif)

칼날에 둔 점의 이전 위치와 현재 위치를 잇자 눈에 띄던 누락은 줄었습니다. 그런데 30fps에서는 **손의 중간 자세가 빠져** 두 점을 이은 직선이 몸 밖을 지나기도 했습니다.

판정만 자주 하면 같은 손 위치를 다시 읽을 뿐입니다. 그래서 화면과 별개로 1/60초마다 자세를 갱신하고 타격 구간에 해당하는 경로만 검사했습니다.<br>
**개발 중 플레이모드 비교** · 정면에 선 상대를 향해 설정 거리에서 단독 공격했습니다. 같은 98개 조합을 조건별로 한 번씩 시험했습니다.

| 모사한 렌더링 간격 | 화면 주기로 갱신한 경우의 미접촉 | 고정 주기로 갱신한 경우의 미접촉 |
| --- | ---: | ---: |
| 15fps | 32 / 98 | 0 / 98 |
| 30fps | 1 / 98 | 0 / 98 |
| 60fps | 0 / 98 | 0 / 98 |

공격 59개와 상대의 조합에 대한 판정 시험입니다. 실제 교전의 명중률이나 빌드 성능을 측정한 수치는 아닙니다.

[경로 검사](Assets/_WORK/Scripts/Combat/Weapons/Weapon.cs#L136-L197) · [고정 주기 갱신](Assets/_WORK/Scripts/Enemies/Animation/EnemyAnimationEventHandler.cs#L41-L53) · [중복 피격 비교](docs/HitDetection.md#case-1) · [창날 궤적과 검증 조건](docs/HitDetection.md#case-5)

---

<a id="reach"></a>

## 04　사거리 측정 · 다음 검이 닿을 간격부터 잽니다

적마다 어울리는 공격 모션을 바꿔 끼울 때마다 사거리를 감으로 다시 맞춰야 했습니다. 모션 자체가 닿는 거리와 앞 타격이 밀어낸 거리를 구분하려고 공격 하나씩 사거리를 재는 도구를 만들었습니다.

![측정 원리 시각화. 평타 1타의 실제 궤적에 비교용 몸통과 25cm 눈금을 표시](docs/media/reach-preview.gif)

위는 평타 1타의 궤적에 측정 과정을 덧그린 장면입니다. 한 번 기록한 궤적을 25cm씩 옮겨 정지한 몸통과 겹치는지 검사합니다. 최소·최대 명중 거리의 평균이 **다음 타의 목표 간격**입니다.

평타 2타의 양 끝은 1.00m와 2.25m였습니다. 1타를 1.20m에서 막으면 기본 넉백은 **1.625 − 1.20 = 0.425m**입니다. 중간값은 계산한 거리로, 명중을 보장하지 않습니다.

[측정 코드](Assets/_WORK/Scripts/Combat/CombatReachBaker.cs#L115-L138) · [연격에 적용한 예](docs/CombatReach.md#case-2) · [측정 원리와 한계](docs/CombatReach.md#case-3)

---

<a id="finish"></a>

## 05　인살 · 보스에게 마지막 검을 내리는 순간은 플레이어가 정합니다

![보스 인살 재현. 첫 일격 뒤 검을 든 자세로 대기하다 두 번째 입력에 맞춰 마무리](docs/media/boss-final-input.gif)

천천히 재생하자 동작이 매끄럽지 않았고, Timeline을 일시 정지하자 두 인물이 기본 자세로 돌아갔습니다.<br>
마지막 베기 직전의 자세를 먼저 적용하고 **두 인물이 공유하는 재생 그래프의 속도만 0**으로 바꿨습니다. 앞선 입력을 비우고 새 입력으로 재개해, 연출이 끝까지 진행된 경우에만 목숨을 차감합니다.

[입력 대기와 재개](Assets/_WORK/Scripts/Player/Execution/BossDeathblow.cs#L120-L152) · [시작 위치 재검사](Assets/_WORK/Scripts/Player/Execution/PlayerExecution.cs) · [자세가 풀리던 장면과 비교](docs/Deathblow.md#case-4)

---

<a id="camera"></a>

## 06　전투 카메라 · 플레이어의 등 뒤에 가린 검을 드러냅니다

적과 플레이어 사이로 시선을 돌려도 두 인물이 화면에서 함께 움직일 뿐이었습니다. 가려진 검을 보려면 카메라가 바라보는 곳보다 **바라보는 위치**를 바꿔야 했습니다.

![같은 거리에서 시점을 높이자 플레이어 뒤에 가려졌던 적이 드러나는 구도 재현](docs/media/camera-height-test.gif)

카메라에서 두 인물을 바라본 수직 각도의 차이가 12°보다 작으면 Cinemachine 공전 궤도를 따라 시점을 올리고, 크면 내립니다. 계단 위의 적은 이미 높이 보이므로 플레이어가 올려다보는 각도만큼 상승 한도를 낮춥니다.

[높이 계산](Assets/_WORK/Scripts/Presentation/Camera/CombatCamera.cs#L239-L285) · [두 각도를 재는 위치](docs/Camera.md#case-1) · [인살 카메라로 전환](docs/Camera.md#case-3)

---

<a id="quest"></a>

## 대화와 퀘스트 · 전투 결과를 보상으로 연결하기

별도로 만든 **Dialogue & Quest Graph** 패키지에서 도전의 수락·거절과 목표, 보상 순서를 편집했습니다.<br>
적을 쓰러뜨릴 때 받는 [처치 경험치](Assets/_WORK/Scripts/Enemies/Enemy.cs#L146-L162)와 별개로, 두 목표를 달성하고 [관리자에게 보고](Assets/_WORK/Scripts/DialogueQuest/NPC/NPC.cs#L61-L68)하면 경험치 50을 받습니다.

[게임에 적용한 퀘스트 그래프](Assets/_WORK/Data/DialogueQuest/Graphs/Quest.asset) · [패키지 저장소](https://github.com/99choco99/Dialogue-Quest-Graph) · [패키지 릴리스와 설치 방법](https://github.com/99choco99/Dialogue-Quest-Graph/releases/tag/v1.1.0)

<a id="play"></a>

## 실행과 조작

Unity **6000.3.9f1**에서 프로젝트를 열고 [00_Init](Assets/_WORK/Scenes/00_Init.unity) 씬을 실행합니다.

- **시작** · 새 게임 → 관리자에게 접근 → F로 대화합니다. 마우스 휠 클릭으로 적을 지정하거나 해제합니다.
- **공방** · 왼쪽 클릭은 공격과 인살, 오른쪽 버튼을 유지하면 가드, 닿기 직전에 누르면 패링입니다. 붉은 느낌표가 뜨는 위협 공격은 Shift로 피합니다.
- **측정** · [테스트 씬](Assets/_WORK/Scenes/CombatReachTest.unity)에서 공격과 적을 고르고 Play를 누르면 콘솔에 명중 거리 범위가 표시됩니다.

본문의 비교 장면은 해당 조건을 다시 만든 재현입니다. 실제 플레이 및 측정 원리 시각화와 구분해 각 문서에 조건을 기록했습니다.

[리팩토링 버전](https://github.com/99choco99/Capstone25/tree/develop) · [이전 구현 보기](https://github.com/99choco99/Capstone25/tree/053d6c371cfe7072db15f492f78317440f377c95)

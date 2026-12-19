# 기술 구조 (Architecture)

> 소유 범위: 기술 구조 — 어셈블리, 시뮬 코어, 오프라인 시뮬, 뷰/UI 계층, 저장, 테스트.
> 게임 규칙·디자인 의도는 [GDD.md](GDD.md), 밸런스 수치는 [SimBalance.cs](../Assets/Scripts/Sim/SimBalance.cs) 참조.

## 1. 어셈블리 구조

```
Assets/Scripts/
 ├─ Sim/          Sim.asmdef       — 순수 C# 시뮬 코어 (noEngineReferences: true, 유니티 비의존)
 ├─ Core/         ┐
 ├─ View/         ├ Game.asmdef    — 유니티 계층 (Sim, Unity.InputSystem 참조)
 │   └─ UI/       ┘
 └─ Sim.Tests/    Sim.Tests.asmdef — EditMode 유닛 테스트
```

의존 방향은 `Game → Sim` 단방향. Sim은 UnityEngine을 모른다 — 이 분리가 오프라인 시뮬과
유니티 없는 밸런스 테스트를 가능하게 하는 토대다.

## 2. 시뮬레이션 코어 (`Sim/`)

- **상태**: [BunkerState.cs](../Assets/Scripts/Sim/BunkerState.cs) — 게임 전체 상태를 담는 `struct`.
  `SessionActive`, 현재 `Wave`/`WaveSize`, 벽·좀비·자원과 업그레이드를 보유한다.
  저장 필드 `Day`, `Phase`, `TickInPhase` 일부 이름은 구세이브 호환을 위해 유지하고,
  현재 시간대는 `Phase` 대신 `Wave`에서 계산하는 `Theme` 프로퍼티로 읽는다.
  업그레이드 레벨은 현재 런 레벨과 골드로 올릴 영구 시작 레벨을 분리하고, 파생 스탯은 두 레벨의 합으로
  계산한다. 자동 실행 속도만은 `RedCoinAutoSpeedLevel`이 소유하는 레드코인 전용 영구 스탯이다.
  런 레벨만 사망 시 초기화되며 영구 레벨은 상태에 남는다.
- **좀비 개체 상태**: [ZombieState.cs](../Assets/Scripts/Sim/ZombieState.cs) — 각 좀비의 고유 ID, HP,
  스폰 각도, 현재·정지 반지름, 공격 쿨다운, 보스 여부를 저장한다. 위치는 중앙 직선 경로에 필요한
  각도와 1/1000 월드 단위 정수 반지름만 사용해 부동소수점 누적 오차 없이 재현한다.
- **큰 수**: [BigNumber.cs](../Assets/Scripts/Sim/BigNumber.cs) — `가수 + 1000진 Tier` 구조의 값 타입.
  고철·골드·벽 HP·좀비 HP·공격 데미지·업그레이드 가격에 사용하며 `Tier 1=a`, `26=z`, `27=aa`로
  이어진다. 비교·사칙연산·기하급수 계산과 UI 게이지용 비율 계산을 제공한다. 레벨·웨이브·레드코인·탄약은
  정수로 유지한다.
- **틱 함수**: [Simulator.cs](../Assets/Scripts/Sim/Simulator.cs)의 공용 틱 코어 —
  활성 세션의 1틱(=0.1초, `SimBalance.TicksPerSecond`)을 진행한다. 온라인은 제자리 갱신 `TickInPlace`,
  값 복사가 필요한 호출은 배열을 복제하는 `Tick`, 오프라인 `Run`은 한 번 복제한 뒤 같은 코어를 반복한다.
  로비와 종료 상태는 no-op.
  내부 순서: 매크로 슬롯 실행 → 벙커 자동 공격
  (충전식 — 틱마다 `AttackRate` 충전, 임계값 도달 시 탄약 소모 발사; 치명타 = 데미지 배수,
  주포 표적은 배열 위치 대신 저장 가능한 `MainTargetId`로 고정해 발사 후 갱신하고 강화에 따라 추가 타격) → 특수 무기 → 탄약 배달(`AmmoDelivered` 이벤트) →
  벽 체력 재생 → 모든 좀비의 직선 이동 및 개별 쿨다운 공격(`WallDamaged` 이벤트) →
  웨이브 전환(고정 주기 — 일찍 클리어해도 앞당겨지지 않고, 시간 초과 시 남은 좀비 위로 합류).
- **보스 웨이브**: `IsBossWave(wave)`가 참이면 일반 무리 대신 `IsBoss=true`인 한 개체를 스폰한다.
  대체된 일반 웨이브의 총 HP 배수를 가지며 일반 좀비보다 빠른 5초 공격 주기를 사용한다.
- **웨이브 난도**: 일반 웨이브 신규 스폰은 3마리에서 시작해 웨이브마다 3마리씩 증가하고,
  한 웨이브당 최대 30마리로 제한한다. 개체 HP는
  `ZombieHpGrowthPerWave^(wave-1)`, 개별 벽 공격 피해는
  `ZombieAttackDamageGrowthPerWave^(wave-1)`로 각각 지수 성장한다.
  시간 안에 잡지 못한 생존자는 기존처럼 다음 웨이브에 누적된다.
- **세션 함수**: `StartSession(state, logger)`가 벽을 최대치로 복구하고 낮에 웨이브 1을 스폰한다.
  `ReturnToLobby(state)`는 자원·업그레이드·매크로 진행을 유지한 채 전투 상태만 정리한다.
  방벽이 무너지면 온라인/오프라인 모두 `SessionActive=false`, `Breached=true`가 되고 `SessionEnded`를 기록한다.
- **매크로**: [RoutineConfig.cs](../Assets/Scripts/Sim/RoutineConfig.cs) — 프리셋마다 독립된 명령 배열을 보유하고 시뮬레이션은 선택한 배열만 읽는다.
  저장 시 기존 Slots에 활성 구성을 유지하고 Presets와 ActivePreset도 기록한다. 기존 세이브는 1번에 복원한다.
  전환 시 SlotCursor만 초기화하고 AutoCharge는 유지한다. 다음 MacroExecuted부터 실행 칸을 강조한다.
  모든 블록은 버튼 누르기(Tap/Buy계열)이며 실패 시 no-op.
  빈칸 없음 — `Tap`(수동수집)이 0번 기본 블록이라 enum 기본값 = 기본 동작.
  슬롯 수는 가변 — `Resize`로 늘리거나 줄인다 (업그레이드로 슬롯 확장 대비).
  시뮬·커서는 길이를 modulo로 다루므로 어떤 길이에도 안전하다.
  자동 실행은 간격을 줄이는 대신 레벨마다 초당 실행 횟수가 일정량 증가한다. 매 틱 정수 충전량을
  누적하고 임계값마다 슬롯을 실행해 소수 속도를 결정론적으로 처리한다. 최대 속도는 시뮬 틱마다 슬롯
  하나를 실행하는 수준이며 한 틱에 여러 슬롯을 실행하지 않는다.
- **기지와 전투 레벨**은 `PermanentBunkerLevel`과 `BunkerLevel`로 분리한다. `BuyStartLevel`은 로비에서 골드를 쓰고 즉시 저장한다.
  `EarnXp`와 `BuyXp`는 전투 중 경험치와 레벨을 갱신하고 `SettleSession`에서 영구 시작 레벨로 복원한다.
  `SimBalance.UnlockLevel`은 카드·블록 목록·시뮬 구매 검증의 공통 기준이다. 기존 블록 번호는 유지한다.
  새 강화는 `ExtraLevels`와 `PermanentExtras`에 저장하며, 구매 시에만 배열을 복사해 원본 상태와 분리한다.
  지원 무기의 주기는 세션 틱 기준이다. `SimEvent.Source`로 발사 지점과 빔 색상을 선택한다.
- **업그레이드**: [Upgrades.cs](../Assets/Scripts/Sim/Upgrades.cs) — 비용 계산과 `TryBuy`.
  UI 버튼과 매크로 블록이 같은 함수를 호출한다 (효과 단일 출처). 가격은 스탯별 기본 가격에 증가율을
  현재 런 레벨만큼 거듭제곱한 기하 곡선이다. 영구 시작 레벨은 실제 스탯에는 합산되지만 새 런의 첫 구매
  가격을 올리지 않는다. 고철 수집은 영구 보너스를 제외한 탭 수익에 전투 내 구매 횟수에 따라 4부터 2씩 늘어나는 목표 탭 수를 곱하고 할인을 적용한다.
  자동 실행 속도는 일반 `TryBuy`에서 거부하고 `TryBuyAutoExecutionWithRedCoins`만 허용한다.
  가격은 `ceil(BaseCost × Growth^RedCoinAutoSpeedLevel)`, 효과는 레벨당 초당 0.1회이며 최대 초당 10회다.
  골드 상점은 `TryBuyPermanentWithGold`를 호출하며 자동 실행 속도를 제외한 기본 업그레이드의 영구 필드를
  증가시킨다. 가격은 `ceil(PermanentUpgradeGoldBaseCost × PermanentUpgradeGoldCostGrowth^영구레벨)`이고,
  현재 런 레벨은 골드 가격과 새 런의 첫 고철 가격에 영향을 주지 않는다.
- **이벤트**: [SimEvent.cs](../Assets/Scripts/Sim/SimEvent.cs) — `ISimLogger`로 틱 내 사건을 통지.
  세션/웨이브 이벤트(`SessionStarted`, `WaveSpawned`, `WaveCleared`, `SessionEnded`),
  오프라인 리포트(AwayReport), 온라인 연출(`BunkerFired`/`WallDamaged`의 `Value`=좀비 ID,
  `Amount`=개별 타격 피해 → 해당 오브젝트의 빔·공격 모션·데미지 숫자,
  `AmmoDelivered` Value=배달량 → 벙커 위 "+N 탄약" 팝업),
  이벤트의 `Value`는 슬롯 인덱스·탄약처럼 정수인 값을, `Amount`는 데미지·벽 피해·골드처럼
  `BigNumber`인 값을 운반한다. 매크로 실행 집계(`MacroExecuted` → 부재중 자동 실행 횟수,
  `MacroFailed` → 부재중 실패 집계와 온라인 슬롯 빨간색).
- **숫자 표기**: [NumberFormat.cs](../Assets/Scripts/Sim/NumberFormat.cs) — idle 게임식 알파벳 축약
  (1000 = 1a, 10^6 = 1b, …, z 다음 aa). 유효숫자 3자리, 반올림 없이 잘라 표시. 뷰 전반이 공유한다.

### 결정론 규칙 (오프라인 시뮬의 전제)

- 틱 내부에서 `Time.*`, `DateTime.Now`, `UnityEngine.Random` 사용 금지.
- 난수는 상태에 포함된 xorshift 시드(`BunkerState.RngState`)만 사용.
- 일반 틱은 힙 할당 금지. 웨이브 스폰에서 개체 배열 용량이 부족할 때만 확장한다.
- 같은 (상태, 매크로, 틱 수) 입력 → 항상 같은 결과. 테스트로 보증한다.

## 3. 오프라인 시뮬레이션 (idle 핵심)

- 온라인과 오프라인이 **같은 `Tick` 함수**를 사용한다. 오프라인 복귀 = 경과 초를 틱으로 환산해 재생
  (`Simulator.Run`, 상한은 BunkerState.OfflineSeconds 참조). 24시간치도 1초 미만에 끝난다 (성능 테스트로 보증).
- `TryBuyOffline`으로 올리는 배율·시간 레벨과 정산 잔액은 `BunkerState`에 저장한다. 이전 저장 파일의 누락 필드는 0으로 시작하며 로드 시 허용 범위로 제한한다.
- `SettleSession`은 오프라인일 때만 정산 금액에 배율을 적용하고 실제 지급액을 이벤트로 기록한다. 두 재화의 잔액은 10분의 1 단위로 각각 보관하며 정수 정밀도를 넘는 대형 골드는 `BigNumber`로 직접 환산한다.
- 시간 소스: `DateTimeOffset.UtcNow` − 저장 시각. 상한이 시계 조작 이득을 제한한다.
- 로비에서는 catch-up을 실행하지 않는다. 활성 세션에서 시작한 `Simulator.Run`은 붕괴 틱의 정산 직후 `ReturnToLobby`와 `StartSession`으로 전투를 교체하고 남은 틱을 처리한다. `AfterTick`은 교체 후 상태를 받는다.
- 앱 시작과 백그라운드 복귀, 설정의 빠른 시뮬레이션은 `GameLoop.SimulateAway`를 공유한다. 일시정지 후 복귀 시에는 일시정지 시각부터 계산한다.
- [AwayReport.cs](../Assets/Scripts/Core/AwayReport.cs)는 `IOfflineObserver`로 실제 틱과 이벤트를 기록한다. 배열이 차면 표본 간격을 두 배로 늘리고 마지막 상태는 별도로 보존한다.
  결과를 먼저 저장하고 HUD는 표본만 재생한다. 표시 중에는 온라인 틱을 멈추며 건너뛰거나 닫을 때 재정산하지 않는다.

## 4. 유니티 계층 (`Core/`, `View/`)

- **진입점**: [GameLoop.cs](../Assets/Scripts/Core/GameLoop.cs) —
  `[RuntimeInitializeOnLoadMethod]`로 자동 생성되므로 **씬 편집이 필요 없다**.
  역할: 저장 로드 + 활성 세션 오프라인 catch-up → 세션 중 틱 길이(0.1초) 누적마다 `TickInPlace` → HUD/뷰 갱신.
  배속(x1/x2/x3/x5 순환)은 여기서 deltaTime을 곱해 틱을 가속하는 프레젠테이션 기능.
  **뷰 시간 규칙**: 실시간(deltaTime)은 틱 누적기에만 들어가고, 뷰 연출(좀비 걷기·팝업·사망 페이드·
  낮밤 블렌드)은 "(처리한 틱 수 + 다음 틱 진행률) × 틱 길이"로 진행한다 — 진행률도 틱 누적기에서
  읽으므로 시계는 틱 스케줄러 하나뿐이고(렌더 보간), 프레임 스파이크에도 뷰가 시뮬과 어긋나거나
  1틱 이상 앞설 수 없다. 시뮬이 정지한 로비에서도 뷰 틱은 x1로 소비해
  잔여 연출을 정리한다. UI 입력 타이밍(버튼 홀드 반복, 실패 하이라이트)만 실시간을 쓴다.
  좀비 렌더 보간 속도는 시뮬의 정수 반지름 이동량과 같은 초속 2.0이다.
- **웨이브별 시간대**: [DayNightController.cs](../Assets/Scripts/Core/DayNightController.cs) —
  `Simulator.ThemeBlend`(낮=0, 밤=1)를 전역 쉐이더 프로퍼티 `_GlobalDayNight`로 송출한다.
  노을과 새벽에는 `TickInPhase`와 렌더 틱 진행률을 합쳐 부드럽게 보간한다. 세션 종료 시에는 진행률을 고정한다.
  배경은 [DayNightSky.shader](../Assets/Shaders/DayNightSky.shader) (URP, 지면 그라데이션 블렌딩).
  스프라이트들은 `Ambient` 색을 곱해 함께 어두워진다.
- **뷰 (로직 없음, 상태를 읽어 표현만)**:
  - [BunkerView.cs](../Assets/Scripts/View/BunkerView.cs) — 흙바닥과 시드 고정 자갈, 부품을 조립한 벙커를 그린다.
    방벽 체력이 낮아지면 벙커가 붉어지고 전투 중에는 지붕 위에 체력 바를 표시한다. 밤에는 총안구 안의 눈이 빛난다.
    포신은 `MainTargetIndex`로 시뮬레이션의 고정 표적을 찾아 포탑 중심축으로 추적하며 발사 시에도 실제 시간 기준 초당 900도, 프레임당 최대 18도로 회전한다. 조준이 끝나면 반동과 섬광을 표시하고 MainShot으로 탄환을 그린다. 피해 계산은 지연하지 않으며 조준 중 추가 발사 연출은 최신 한 발만 대기한다. 관통·도탄·폭발의 부수 피해는 조준을 바꾸지 않는다.
    `BunkerArt.GunPose`가 로비·강화 화면과 전투에 공통 포신 위치와 길이를 제공한다. 주포 한 개가 포탑 중심축을 따라 회전한다. 앞뒤로 향할수록 짧아 보이며 발사 반동은 포신 전체를 이동시킨다. 외장 단계에 따라 반동 거리와 섬광 크기가 커지고 탄환은 반동이 반영된 총구에서 출발한다. 발사 횟수는 시뮬레이션이 결정한다.
    전투 중 레벨 상승은 배속과 무관하게 0.59초 동안 연출한다. 0.13초에 외장을 바꾸며 포탑과 총구는 같은 높이 보정을 사용한다. 전투 종료 시 연출과 대기 중인 사격을 초기화한다.
    로비에는 `camp_hills` 배경 위에 벙커와 초록 좀비를 배치한다. 강화 성공 시 저장 후 `ShowAssembly`가 외형 전환을 재생하고 `UnlockLevel`과 블록 목록에서 안내를 구성한다.
  - [ZombieHorde.cs](../Assets/Scripts/View/ZombieHorde.cs) — 표시 상한 없이 `state.Zombies` 전체를
    ID별 실제 오브젝트로 풀링 스폰/제거한다. 시뮬 상태의 각도·반지름을 렌더 보간해 중앙으로 접근하고,
    일반 좀비와 보스는 각각 4열 3행 시트를 공유하며 이동 거리에 따라 걷기 프레임을 고르고 좌우로 반전한다.
    방벽 앞에서 개별 공격 쿨다운에 맞춰 팔을 올리고 `WallDamaged` 이벤트가 발생한 ID만 제자리에서 내리치며 피해 숫자를 표시한다.
    `BunkerFired`는 주포 총구에서 날아가는 탄환, 지원 무기 빔과 피격 ID별 데미지 팝업을 내며, 처치된 ID는 뒤로 넘어져 누운 뒤 페이드하고 풀로 돌아간다.
  - [DamagePopups.cs](../Assets/Scripts/View/DamagePopups.cs) — 월드 숫자 팝업 풀(TextMesh, 떠오르며 페이드).
    벽 피해(빨강)와 공격 데미지(노랑)가 색만 달리해 공유. 숫자는 NumberFormat 축약 표기.
  - [ArtLibrary.cs](../Assets/Scripts/View/ArtLibrary.cs) — `Assets/Resources/Art/` 스프라이트 로더.
    로비 골드 강화와 전투 강화는 고정 높이의 2열 카드(`BuildUpgradeCard`)를 공유한다. 전투에서는 행 수에 맞춰 스크롤 높이를 계산한다. 카드 전체가 연속 강화 입력을 받는다.
    상단 자원과 강화 목록은 `hud_icons`의 4×4 아이콘을 공유한다. 자동 실행 속도에는 프로그래밍 단말기와 시계를 조합한 아이콘을 쓴다. 자원 네 종류는 그림의 투명 여백을 보정하고 수량을 같은 위치에서 왼쪽 정렬한다. 강화 카드에는 현재 수치만 표시한다. 수치는 왼쪽에 고정한다. `PricePress`는 입력 중 가격 버튼만 축소하고 손을 떼면 원래 크기로 복원한다.
    `BunkerArt`는 `bunker_parts.png`를 `bunker_layout.json`의 사각형으로 잘라 캐시한다. 레벨별로 완성된 본체 한 장과 해당 외장 단계의 포탑과 포신을 선택한다. 로비는 `PermanentBunkerLevel`, 진행 중인 전투는 `BunkerLevel`로 그림을 선택하며 섬광은 발사 시에만 표시한다.
    좀비는 `walker_motion`, `brute_motion` 투명 PNG를 사용한다.
    로비 상점의 보급품 그림은 `hud_icons`의 탄약함과 두 코인 아이콘을 조합한다.
    임포트 설정(PPU 64, FullRect)은 [ArtImportSettings.cs](../Assets/Editor/ArtImportSettings.cs)가 강제한다.
  - [SpriteFactory.cs](../Assets/Scripts/View/SpriteFactory.cs) — 런타임 단색 스프라이트(빔·HP 바·불빛 등
    플랫 요소 전용). 그림 있는 스프라이트는 ArtLibrary로 로드한다.
  - [SoundManager.cs](../Assets/Scripts/View/SoundManager.cs) — 효과음 (발사/피격/탄약 배달/붕괴/구매).
    외부 에셋 없이 파형을 코드로 생성. 온/오프는 PlayerPrefs에 저장 (세이브 초기화와 무관).
    GameLoop이 틱 이벤트 집계에 맞춰 재생을 호출한다.
- **UI (`View/UI/`, 전부 런타임 조립 UGUI — 씬/프리팹 없음)**:
  - [UiFactory.cs](../Assets/Scripts/View/UI/UiFactory.cs) — 패널/라벨/버튼/세로 스크롤(`ScrollView`, 휠 지원) 헬퍼,
    모서리를 깎은 금속 패널·버튼 공용 9슬라이스와 팔레트, Canvas+EventSystem 생성 (새 Input System 전용이므로 `InputSystemUIInputModule` 사용).
    `HoldRepeatButton`은 업그레이드 버튼의 마우스·터치 입력을 받아 짧은 입력은 1회,
    0.45초 이상 누른 입력은 0.08초 간격으로 반복을 시작한다. 이후 4초 동안 반복 간격이
    0.02초까지 점진적으로 짧아지며, 한 프레임에는 최대 한 번만 실행한다.
  - [GameHud.cs](../Assets/Scripts/View/UI/GameHud.cs) — 전체 HUD 조립·갱신. GameLoop과는
    `HudCallbacks`(델리게이트 묶음)로만 통신한다.
    최하층의 `CollectTap`은 직접 누른 위치를 전투 패널 좌표로 변환한다. `Simulator.Collect`가 지급한 값을 `GameHud.ShowCollection`에서 재사용 팝업으로 표시한다. 팝업은 입력을 막지 않으며 실시간으로 갱신한다.
    전투 하단 패널은 화면 높이의 40%를 사용한다. 안전 영역 위에 강화와 프로그래밍 아이콘을 둔다.
    로비의 `SelectLobbyTab`은 홈의 하단 메뉴와 하위 화면의 나가기 바를 교대로 표시한다.
    공격·방어·자원·특수 카드는 표시 위치와 관계없이 원래 능력치 인덱스로 갱신한다. 로비와 전투는 매크로 편집기 하나를 공유한다.
    슬롯을 탭하면 `BlockPicker` 팝업이 열리고, 선택한 블록을 해당 슬롯에 배치한다.
    슬롯 UI는 `RebuildSlots`가 활성 슬롯만 4열로 배치한다. 조절 바와 슬롯 행은 고정 높이로 위에서부터 배치하며, 영역을 넘으면 세로로 스크롤한다. 각 칸에 순번·아이콘·동작 이름을 표시하고 같은 줄의 칸을 화살표로 잇는다.
    사용 수는 −/+ 버튼(`OnResizeSlots`)으로 1 ~ `BunkerState.SlotCapacity`(현재 기본 12칸) 사이에서 조절.
    방금 실행된 칸은 금색, 고철 부족으로 실패한 칸은 빨간색이다. 우측 상단에 실패 횟수를 표시한다.
    실행 슬롯 수가 바뀌면 재조립하고 보유 한도만 바뀌면 개수 표시만 갱신한다.
  - 전투 설정의 로비 복귀는 확인 후 `Simulator.RetireSession`으로 방벽 붕괴와 같은 `SettleSession`을 거친다.
    진행 중인 세션만 정산하고 `GameLoop.ReturnToLobby`에서 저장한다.
  - `LobbyTab.WavePass`는 `SpawnWave`에서 갱신한 `HighestWave`와 단계별 `ClaimedPassMask`로 무료 보상 버튼을 갱신한다. 보상 단계는 32비트 마스크 범위 내에서 구성한다.
    기존 저장은 로드 시 현재·직전 웨이브로 최고 기록을 보완한다. `TryClaimPass`가 지급과 수령 표시를 함께 처리하며 성공 시 즉시 저장한다.
  - `LobbyTab.Cash`는 강화 카테고리와 독립된 `CashShop` 패널을 연다. 하단 탭은 각자 스크롤 영역을 가지며 상점에 들어가면 첫 탭을 연다. 잠수 배율 표시는 현재 저장 상태에서 계산하며 결제 콜백이나 지급 처리는 연결하지 않는다.
  - 전투 설정의 빠른 시뮬레이션은 `Simulator.Run`을 사용한다. 실제로 처리한 틱 수로 전투 시간을 계산한다.
  - 로비에서 전투 시작 버튼으로 전투에 진입한다. 일반 온라인 전투에서 방벽이 붕괴하면
    `GameLoop.ReturnToLobby`에서 전투 상태를 정리해 저장한다. 이전 종료 세이브도 보상 중복 없이 로비로 전환한다.
    `LastRunWave`와 `LastRunRedCoins`로 로비에 직전 결과를 표시한다.
    사망 골드는 완료한 각 웨이브의 `BaseGold × GoldGrowth^(wave-1)`을 기하급수 합으로 정산한다.
    레드코인은 완료 웨이브 수를 `SimBalance.ClearedWavesPerRedCoin`으로 나눈 몫만큼 지급하고 int 상한에서 제한한다.
  - 전투와 로비 우상단의 `설정` 버튼 → 설정 패널: 사운드 온/오프 토글, 저장 초기화(두 번 눌러 확인 —
    `HudCallbacks.OnResetSave` → GameLoop이 세이브 삭제 후 새 게임 상태로 재시작).
  - 개발 테스트용 `Insert` 키는 치트 패널을 토글한다. 고철·레드코인 지급 버튼은 각각
    `SimBalance`의 개발 치트 상수만큼 지급하고 즉시 저장·HUD 갱신한다.
  - 유저 노출 문구에는 "틱"을 쓰지 않는다 — 시간은 초 단위로 표기 (GDD 용어 원칙).

## 5. 저장

- [SaveSystem.cs](../Assets/Scripts/Core/SaveSystem.cs) — `BunkerState` + 매크로 + 저장 시각을
  JSON으로 `Application.persistentDataPath/save.json`에 기록.
- 포맷이 바뀌면 `SaveVersion`을 올리고 `Migrate`가 구버전 세이브를 현재 포맷으로 끌어올린다 —
  **플레이어 진행은 항상 보존**한다. 미래 버전(알 수 없는 포맷)만 새 게임으로 취급.
- V4 → V5는 기존 시간 순환 상태를 로비 상태로 옮기고 성장·매크로·선택되어 있던 테마를 보존한다.
- V5 → V6는 정수였던 고철·골드·HP 필드를 레거시 상태로 먼저 읽은 뒤 `BigNumber`로 변환한다.
  새 저장은 `Mantissa`와 `Tier`를 직렬화하며 기존 수치와 업그레이드 진행을 보존한다.
- V6 → V7은 자동 실행 간격을 초당 실행 횟수와 누적 충전 방식으로 교체하며 기존 자동 실행 레벨은 보존한다.
- V7 → V8은 `Zombies + FrontZombieHp`로 압축했던 적 무리를 저장 가능한 `ZombieState[]`로 복원한다.
- V8 → V9는 기존 고철 기반 `TickLevel + PermanentTickLevel`을 `RedCoinAutoSpeedLevel`로 옮겨 실제 속도를
  보존하고, 더 이상 선택할 수 없는 `BuyTick` 매크로 블록을 `Tap`으로 교체한다.
- V9 → V10은 기존 기본 강화와 블록 사용 권한을 유지하는 레벨을 부여한다. V10 → V11은 기존 누적 레벨을 영구 기지 레벨로 이전한다.
  전투 중에는 현재 벙커 레벨, 경험치, 강화, 지원 무기 상태도 함께 저장한다.
- 저장 시점: 세션 시작·종료, 로비 복귀, 앱 일시정지(`OnApplicationPause`)와 종료. 로드 실패(손상)면 새 게임으로 시작.

## 6. 테스트

- [SimulatorTests.cs](../Assets/Scripts/Sim.Tests/SimulatorTests.cs) — EditMode 테스트.
  실행: `Window > General > Test Runner > EditMode > Run All`.
- 보증 항목: 결정론, 로비 정지, 웨이브별 낮밤 순환, 연속 웨이브, 온라인/오프라인 세션 종료,
  자동 공격(탄약 소모·탄약 없으면 발사 불가·기본탄의 단일 대상 처리와 강화에 따른 추가 타격),
  좀비 HP 성장, 탄약 수집, 업그레이드(구매/비용/간격 하한/치명타 확률 상한/치명타 데미지/잔액 부족),
  매크로 구매 블록(성공/조용한 실패), 슬롯 수 변경 안전성, 로비 복귀 시 성장 보존, 오프라인 상한·성능,
  큰 수 정규화·연산·알파벳 접미사, 기하 가격 증가, 영구 시작 레벨과 런 가격의 분리,
  개별 좀비 이동·공격 쿨다운·ID 이벤트와 정산 전 온라인/오프라인 전투 상태 일치, 잠수 정산 잔액 이월과 강화 상한.
- 에디터 밖 빠른 컴파일 검증: Sim은 유니티 비의존이라 `dotnet build`로 단독 빌드 가능.

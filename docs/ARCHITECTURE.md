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
  `SessionActive`, 고정 `SessionTheme`, 현재 `Wave`/`WaveSize`, 벽·좀비·자원과 업그레이드를 보유한다.
  저장 필드 `Day`, `Phase`, `TickInPhase` 일부 이름은 구세이브 호환을 위해 유지하고,
  런타임에서는 `Theme` 프로퍼티로 레거시 `Phase` 필드에 접근한다.
  업그레이드 파생값(공격력, 최대 벽 HP, 자동 실행 간격)은 계산 프로퍼티.
- **틱 함수**: [Simulator.cs](../Assets/Scripts/Sim/Simulator.cs)의 `Tick(state, routines, mode, logger)` —
  활성 세션의 1틱(=0.1초, `SimBalance.TicksPerSecond`)을 진행한 새 상태를 반환한다. 로비와 종료 상태는 no-op.
  내부 순서: 매크로 슬롯 실행 → 벙커 자동 공격
  (충전식 — 틱마다 `AttackRate` 충전, 임계값 도달 시 탄약 소모 발사; 치명타 = 데미지 배수,
  한 발당 맨 앞 좀비 한 마리에만 피해 적용) → 탄약 배달(`AmmoDelivered` 이벤트) →
  벽 체력 재생 → 좀비의 방벽 공격(방어력 감산, `WallDamaged` 이벤트) →
  웨이브 전환(고정 주기 — 일찍 클리어해도 앞당겨지지 않고, 시간 초과 시 남은 좀비 위로 합류).
- **보스 웨이브**: `IsBossWave(wave)`가 참인 웨이브는 스폰 시 마릿수 1 + 맨 앞 개체의 남은 HP 슬롯
  (`FrontZombieHp`)에 보스 HP를 싣는다 — 별도 엔티티/필드 없이 기존 "마릿수 + 맨 앞 좀비 HP" 모델을
  그대로 재사용하므로 전투·저장·오프라인 시뮬 어디에도 특수 분기가 없다.
  뷰(`ZombieHorde`)와 HUD만 `IsBossWave`로 대형 개체·보스 배지를 구분해 그린다.
- **세션 함수**: `StartSession(state, theme, logger)`가 벽을 최대치로 복구하고 선택 테마로 웨이브 1을 스폰한다.
  `ReturnToLobby(state)`는 자원·업그레이드·매크로 진행을 유지한 채 전투 상태만 정리한다.
  방벽이 무너지면 온라인/오프라인 모두 `SessionActive=false`, `Breached=true`가 되고 `SessionEnded`를 기록한다.
- **매크로**: [RoutineConfig.cs](../Assets/Scripts/Sim/RoutineConfig.cs) — `SimCommandType[]` 단일 시퀀스.
  모든 블록은 버튼 누르기(Tap/Buy계열)이며 실패 시 no-op.
  빈칸 없음 — `Tap`(수동수집)이 0번 기본 블록이라 enum 기본값 = 기본 동작.
  슬롯 수는 가변 — `Resize`로 늘리거나 줄인다 (업그레이드로 슬롯 확장 대비).
  시뮬·커서는 길이를 modulo로 다루므로 어떤 길이에도 안전하다.
- **업그레이드**: [Upgrades.cs](../Assets/Scripts/Sim/Upgrades.cs) — 비용 계산과 `TryBuy`.
  UI 버튼과 매크로 블록이 같은 함수를 호출한다 (효과 단일 출처).
- **이벤트**: [SimEvent.cs](../Assets/Scripts/Sim/SimEvent.cs) — `ISimLogger`로 틱 내 사건을 통지.
  세션/웨이브 이벤트(`SessionStarted`, `WaveSpawned`, `WaveCleared`, `SessionEnded`),
  오프라인 리포트(AwayReport), 온라인 연출(`BunkerFired` Value=가한 데미지 → 빔 + 데미지 숫자,
  `AmmoDelivered` Value=배달량 → 벙커 위 "+N 탄약" 팝업),
  매크로 실행 집계(`MacroExecuted` → 부재중 자동 실행 횟수,
  `MacroFailed` → 부재중 실패 집계와 온라인 슬롯 빨간색).
- **숫자 표기**: [NumberFormat.cs](../Assets/Scripts/Sim/NumberFormat.cs) — idle 게임식 알파벳 축약
  (1000 = 1a, 10^6 = 1b, …, z 다음 aa). 유효숫자 3자리, 반올림 없이 잘라 표시. 뷰 전반이 공유한다.

### 결정론 규칙 (오프라인 시뮬의 전제)

- 틱 내부에서 `Time.*`, `DateTime.Now`, `UnityEngine.Random` 사용 금지.
- 난수는 상태에 포함된 xorshift 시드(`BunkerState.RngState`)만 사용.
- 틱 루프 안에서 힙 할당 금지 (GC 스파이크 방지).
- 같은 (상태, 매크로, 틱 수) 입력 → 항상 같은 결과. 테스트로 보증한다.

## 3. 오프라인 시뮬레이션 (idle 핵심)

- 온라인과 오프라인이 **같은 `Tick` 함수**를 사용한다. 오프라인 복귀 = 경과 초를 틱으로 환산해 재생
  (`Simulator.Run`, 상한은 SimBalance 참조). 24시간치도 1초 미만에 끝난다 (성능 테스트로 보증).
- 시간 소스: `DateTimeOffset.UtcNow` − 저장 시각. 상한이 시계 조작 이득을 제한한다.
- 로비에서는 catch-up을 실행하지 않는다. 진행 중 세션만 재생하며, 방벽 붕괴 시 남은 경과 시간을 처리하지 않고 종료한다.
- [AwayReport.cs](../Assets/Scripts/Core/AwayReport.cs)가 catch-up 중 이벤트를 모아 부재중 리포트 문자열을 만든다.

## 4. 유니티 계층 (`Core/`, `View/`)

- **진입점**: [GameLoop.cs](../Assets/Scripts/Core/GameLoop.cs) —
  `[RuntimeInitializeOnLoadMethod]`로 자동 생성되므로 **씬 편집이 필요 없다**.
  역할: 저장 로드 + 활성 세션 오프라인 catch-up → 세션 중 틱 길이(0.1초) 누적마다 `Tick` → HUD/뷰 갱신.
  배속(x1/x2/x3/x5 순환)은 여기서 deltaTime을 곱해 틱을 가속하는 프레젠테이션 기능.
- **세션 테마**: [DayNightController.cs](../Assets/Scripts/Core/DayNightController.cs) —
  `Simulator.ThemeBlend`(낮=0, 밤=1)를 전역 쉐이더 프로퍼티 `_GlobalDayNight`로 송출한다.
  목표값은 웨이브나 시간에 따라 바뀌지 않고 세션 시작 시 선택한 테마에 고정된다.
  배경은 [DayNightSky.shader](../Assets/Shaders/DayNightSky.shader) (URP, 지면 그라데이션 블렌딩).
  스프라이트들은 `Ambient` 색을 곱해 함께 어두워진다.
- **뷰 (로직 없음, 상태를 읽어 표현만)**:
  - [BunkerView.cs](../Assets/Scripts/View/BunkerView.cs) — 잔디 지면·수풀 데코(시드 고정 산포),
    중앙 벙커(콘크리트 타일), 방벽 크레이트 바리케이드 링(HP에 따라 붉어지고 투명해짐),
    벙커 위 벽 HP 바(월드), 밤 불빛
  - [ZombieHorde.cs](../Assets/Scripts/View/ZombieHorde.cs) — `state.Zombies` 수에 맞춰 풀링 스폰/제거.
    사방 랜덤 각도에서 중앙으로 접근, 방벽 도달 시 정지(피해 연출은 팝업이 담당),
    사망 페이드, 자동 공격 빔 + 발사별 데미지 팝업(`ShowAttack(damages)` — 프레임 내 발사를 합치지 않고
    각각 띄우며 겹침 방지로 살짝 흩뿌린다),
    벽 피해 팝업(`ShowWallDamage(total)` — 시뮬의 틱당 합산 피해를 방벽에 도달한 좀비 개체별로 나눠
    각자 머리 위에 띄운다)
  - [DamagePopups.cs](../Assets/Scripts/View/DamagePopups.cs) — 월드 숫자 팝업 풀(TextMesh, 떠오르며 페이드).
    벽 피해(빨강)와 공격 데미지(노랑)가 색만 달리해 공유. 숫자는 NumberFormat 축약 표기.
  - [ArtLibrary.cs](../Assets/Scripts/View/ArtLibrary.cs) — `Assets/Resources/Art/` 스프라이트 로더.
    아트는 Kenney "Top-down Shooter" 팩(CC0, 라이선스 파일 동봉) 기반이며,
    임포트 설정(PPU 64, FullRect)은 [ArtImportSettings.cs](../Assets/Editor/ArtImportSettings.cs)가 강제한다.
  - [SpriteFactory.cs](../Assets/Scripts/View/SpriteFactory.cs) — 런타임 단색 스프라이트(빔·HP 바·불빛 등
    플랫 요소 전용). 그림 있는 스프라이트는 ArtLibrary로 로드한다.
  - [SoundManager.cs](../Assets/Scripts/View/SoundManager.cs) — 효과음 (발사/피격/탄약 배달/붕괴/구매).
    외부 에셋 없이 파형을 코드로 생성. 온/오프는 PlayerPrefs에 저장 (세이브 초기화와 무관).
    GameLoop이 틱 이벤트 집계에 맞춰 재생을 호출한다.
- **UI (`View/UI/`, 전부 런타임 조립 UGUI — 씬/프리팹 없음)**:
  - [UiFactory.cs](../Assets/Scripts/View/UI/UiFactory.cs) — 패널/라벨/버튼/바/세로 스크롤(`ScrollView`, 휠 지원) 헬퍼,
    팔레트, Canvas+EventSystem 생성 (새 Input System 전용이므로 `InputSystemUIInputModule` 사용)
  - [GameHud.cs](../Assets/Scripts/View/UI/GameHud.cs) — 전체 HUD 조립·갱신. GameLoop과는
    `HudCallbacks`(델리게이트 묶음)로만 통신한다.
    최하층에 투명 풀스크린 탭 캐처가 깔려 있어 다른 UI가 없는 곳을 탭하면 수동 수집이 된다.
    하단 패널은 탭에 따라 높이가 달라진다 — 업그레이드 탭은 상세 스크롤 그리드,
    프로그래밍 탭은 더 낮은 패널에 활성 매크로 슬롯 스크롤만 크게 담는다.
    슬롯을 탭하면 `BlockPicker` 팝업이 열리고, 선택한 블록을 해당 슬롯에 배치한다.
    슬롯 UI는 `RebuildSlots`가 활성 슬롯만 3열 스크롤로 동적 조립한다.
    사용 수는 −/+ 버튼(`OnResizeSlots`)으로 1 ~ `BunkerState.SlotCapacity`(현재 기본 12칸) 사이에서 조절.
    방금 실행된 슬롯을 하이라이트(하늘색)하고, 그 실행이 고철 부족으로 실패했으면
    같은 자리에 하늘색 대신 빨간색을 보여준다 (다음 실행으로 하이라이트가 넘어갈 때까지 유지).
    슬롯 하단에 실패 누적 횟수 배지를 표시한다 (성공은 표시 없음, 세션 시작마다 초기화).
    보유량이 바뀌면(언락) `Refresh`가 감지해 자동 재조립한다
  - 중앙 로비 패널에서 낮/밤 테마 세션을 시작한다. 벽 붕괴 후에는 도달 웨이브,
    강화 초기화 안내와 획득 골드·레드코인, `로비로 돌아가기` 버튼이 있는 세션 종료 패널을 표시한다.
  - 우상단 `설정` 버튼 → 설정 패널: 사운드 온/오프 토글, 저장 초기화(두 번 눌러 확인 —
    `HudCallbacks.OnResetSave` → GameLoop이 세이브 삭제 후 새 게임 상태로 재시작).
  - 유저 노출 문구에는 "틱"을 쓰지 않는다 — 시간은 초 단위로 표기 (GDD 용어 원칙).

## 5. 저장

- [SaveSystem.cs](../Assets/Scripts/Core/SaveSystem.cs) — `BunkerState` + 매크로 + 저장 시각을
  JSON으로 `Application.persistentDataPath/save.json`에 기록.
- 포맷이 바뀌면 `SaveVersion`을 올리고 `Migrate`가 구버전 세이브를 현재 포맷으로 끌어올린다 —
  **플레이어 진행은 항상 보존**한다. 미래 버전(알 수 없는 포맷)만 새 게임으로 취급.
- V4 → V5는 기존 시간 순환 상태를 로비 상태로 옮기고 성장·매크로·선택되어 있던 테마를 보존한다.
- 저장 시점: 세션 시작·종료, 로비 복귀, 앱 일시정지(`OnApplicationPause`)와 종료. 로드 실패(손상)면 새 게임으로 시작.

## 6. 테스트

- [SimulatorTests.cs](../Assets/Scripts/Sim.Tests/SimulatorTests.cs) — EditMode 테스트.
  실행: `Window > General > Test Runner > EditMode > Run All`.
- 보증 항목: 결정론, 로비 정지, 테마 고정, 연속 웨이브, 온라인/오프라인 세션 종료,
  자동 공격(탄약 소모·탄약 없으면 발사 불가·한 발당 최대 한 마리 처치),
  좀비 HP 성장, 탄약 수집, 업그레이드(구매/비용/간격 하한/치명타 확률 상한/치명타 데미지/잔액 부족),
  매크로 구매 블록(성공/조용한 실패), 슬롯 수 변경 안전성, 로비 복귀 시 성장 보존, 오프라인 상한·성능.
- 에디터 밖 빠른 컴파일 검증: Sim은 유니티 비의존이라 `dotnet build`로 단독 빌드 가능.

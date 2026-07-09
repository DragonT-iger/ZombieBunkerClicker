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
  업그레이드 파생값(공격력, 최대 벽 HP, 자동 실행 간격)은 계산 프로퍼티.
- **틱 함수**: [Simulator.cs](../Assets/Scripts/Sim/Simulator.cs)의 `Tick(state, routines, mode, logger)` —
  1틱(=0.1초, `SimBalance.TicksPerSecond`) 진행한 새 상태를 반환. 내부 순서: 매크로 슬롯 실행 → 벙커 자동 공격
  (탄약 소모, 치명타 = 데미지 배수, 좀비 HP에 데미지 이월 적용) → 탄약 수집 →
  벽 체력 재생 → 좀비의 방벽 공격(방어력 감산, `WallDamaged` 이벤트) → 낮/밤 전환.
- **매크로**: [RoutineConfig.cs](../Assets/Scripts/Sim/RoutineConfig.cs) — `SimCommandType[]` 단일 시퀀스.
  모든 블록은 버튼 누르기(Tap/Buy계열)이며 실패 시 no-op.
  빈칸 없음 — `Tap`(수동수집)이 0번 기본 블록이라 enum 기본값 = 기본 동작.
  슬롯 수는 가변 — `Resize`로 늘리거나 줄인다 (업그레이드로 슬롯 확장 대비).
  시뮬·커서는 길이를 modulo로 다루므로 어떤 길이에도 안전하다.
- **업그레이드**: [Upgrades.cs](../Assets/Scripts/Sim/Upgrades.cs) — 비용 계산과 `TryBuy`.
  UI 버튼과 매크로 블록이 같은 함수를 호출한다 (효과 단일 출처).
- **이벤트**: [SimEvent.cs](../Assets/Scripts/Sim/SimEvent.cs) — `ISimLogger`로 틱 내 사건을 통지.
  소비자: 오프라인 리포트(AwayReport), 온라인 연출(발사 이벤트 → 빔).

### 결정론 규칙 (오프라인 시뮬의 전제)

- 틱 내부에서 `Time.*`, `DateTime.Now`, `UnityEngine.Random` 사용 금지.
- 난수는 상태에 포함된 xorshift 시드(`BunkerState.RngState`)만 사용.
- 틱 루프 안에서 힙 할당 금지 (GC 스파이크 방지).
- 같은 (상태, 매크로, 틱 수) 입력 → 항상 같은 결과. 테스트로 보증한다.

## 3. 오프라인 시뮬레이션 (idle 핵심)

- 온라인과 오프라인이 **같은 `Tick` 함수**를 사용한다. 오프라인 복귀 = 경과 초를 틱으로 환산해 재생
  (`Simulator.Run`, 상한은 SimBalance 참조). 24시간치도 1초 미만에 끝난다 (성능 테스트로 보증).
- 시간 소스: `DateTimeOffset.UtcNow` − 저장 시각. 상한이 시계 조작 이득을 제한한다.
- `SimMode.Offline`에서는 방벽 붕괴 시 함락 대신 자원 손실 정책이 적용된다 (정책 의도는 GDD §5).
- [AwayReport.cs](../Assets/Scripts/Core/AwayReport.cs)가 catch-up 중 이벤트를 모아 부재중 리포트 문자열을 만든다.

## 4. 유니티 계층 (`Core/`, `View/`)

- **진입점**: [GameLoop.cs](../Assets/Scripts/Core/GameLoop.cs) —
  `[RuntimeInitializeOnLoadMethod]`로 자동 생성되므로 **씬 편집이 필요 없다**.
  역할: 저장 로드 + 오프라인 catch-up → 틱 길이(0.1초) 누적마다 `Tick` → HUD/뷰 갱신.
  배속(x1~x3)은 여기서 deltaTime을 곱해 틱을 가속하는 프레젠테이션 기능.
- **낮밤**: [DayNightController.cs](../Assets/Scripts/Core/DayNightController.cs) —
  `Simulator.DayNightBlend`(0=낮, 1=밤)를 전역 쉐이더 프로퍼티 `_GlobalDayNight`로 송출.
  배경은 [DayNightSky.shader](../Assets/Shaders/DayNightSky.shader) (URP, 지면 그라데이션 블렌딩).
  스프라이트들은 `Ambient` 색을 곱해 함께 어두워진다.
- **뷰 (로직 없음, 상태를 읽어 표현만)**:
  - [BunkerView.cs](../Assets/Scripts/View/BunkerView.cs) — 중앙 벙커, 방벽 링(HP에 따라 붉어지고 투명해짐),
    벙커 위 벽 HP 바(월드), 받는 피해 숫자 팝업(`ShowDamage`, TextMesh 풀링), 밤 불빛
  - [ZombieHorde.cs](../Assets/Scripts/View/ZombieHorde.cs) — `state.Zombies` 수에 맞춰 풀링 스폰/제거.
    사방 랜덤 각도에서 중앙으로 접근, 방벽 도달 시 정지(피해 연출은 팝업이 담당),
    사망 페이드, 자동 공격 빔(`ShowAttack`)
  - [SpriteFactory.cs](../Assets/Scripts/View/SpriteFactory.cs) — 코드 생성 픽셀 스프라이트.
    실제 아트 도입 시 이 팩토리 호출부만 교체하면 된다.
- **UI (`View/UI/`, 전부 런타임 조립 UGUI — 씬/프리팹 없음)**:
  - [UiFactory.cs](../Assets/Scripts/View/UI/UiFactory.cs) — 패널/라벨/버튼/바/세로 스크롤(`ScrollView`, 휠 지원) 헬퍼,
    팔레트, Canvas+EventSystem 생성 (새 Input System 전용이므로 `InputSystemUIInputModule` 사용)
  - [GameHud.cs](../Assets/Scripts/View/UI/GameHud.cs) — 전체 HUD 조립·갱신. GameLoop과는
    `HudCallbacks`(델리게이트 묶음)로만 통신한다.
    최하층에 투명 풀스크린 탭 캐처가 깔려 있어 다른 UI가 없는 곳을 탭하면 수동 수집이 된다.
    하단 패널은 탭에 따라 높이가 달라진다 — 프로그래밍 탭은 패널을 키워
    업그레이드 그리드(세로 스크롤, 두 탭이 하나를 공유 — 전환 시 재부모화)와 매크로 슬롯을 함께 담는다.
    별도 블록 팔레트는 없다 — 업그레이드 버튼에 `BlockDragSource`가 붙어 버튼 자체가
    드래그 소스다 (탭=실행, 드래그=블록 배치). 슬롯을 탭하면 기본 블록(수동수집)으로 되돌아간다.
    슬롯 UI는 `RebuildSlots`가 사용/보유 수에 맞춰 동적 조립한다 — 셀 3단계
    (사용 중 / 미사용 / 잠금 미리보기 한 줄), 사용 수는 −/+ 버튼(`OnResizeSlots`)으로
    1 ~ `BunkerState.SlotCapacity`(보유량, 상한 없음) 사이에서 조절.
    보유량이 바뀌면(언락) `Refresh`가 감지해 자동 재조립한다
  - [BlockDragDrop.cs](../Assets/Scripts/View/UI/BlockDragDrop.cs) — 매크로 블록 드래그&드롭
    (`BlockDragSource` 고스트 드래그 — `GhostLabel`로 고스트 표기 지정, `BlockDropSlot` 드롭 수신)

## 5. 저장

- [SaveSystem.cs](../Assets/Scripts/Core/SaveSystem.cs) — `BunkerState` + 매크로 + 저장 시각을
  JSON으로 `Application.persistentDataPath/save.json`에 기록.
- 포맷이 바뀌면 `SaveVersion`을 올리고 `Migrate`가 구버전 세이브를 현재 포맷으로 끌어올린다 —
  **플레이어 진행은 항상 보존**한다. 미래 버전(알 수 없는 포맷)만 새 게임으로 취급.
- 저장 시점: 앱 일시정지(`OnApplicationPause`)와 종료. 로드 실패(손상)면 새 게임으로 시작.

## 6. 테스트

- [SimulatorTests.cs](../Assets/Scripts/Sim.Tests/SimulatorTests.cs) — EditMode 테스트.
  실행: `Window > General > Test Runner > EditMode > Run All`.
- 보증 항목: 결정론, 낮밤 전환·웨이브, 자동 공격(탄약 소모·탄약 없으면 발사 불가·데미지 이월),
  좀비 HP 성장, 탄약 수집, 업그레이드(구매/비용/간격 하한/치명타 확률 상한/치명타 데미지/잔액 부족),
  매크로 구매 블록(성공/조용한 실패), 슬롯 수 변경 안전성, 오프라인 정책(무함락·상한·성능).
- 에디터 밖 빠른 컴파일 검증: Sim은 유니티 비의존이라 `dotnet build`로 단독 빌드 가능.

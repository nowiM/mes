# Part A. 가짜 PLC (Task 1~7)

> 전체 맥락(Goal·Global Constraints·Review Focus·파일 구조)은 [00-index.md](00-index.md)를 먼저 읽는다. 이 파일의 Task도 그 제약을 따른다.
> **For agentic workers:** superpowers:subagent-driven-development 또는 superpowers:executing-plans로 Task 단위 실행. 체크박스(`- [ ]`)로 진행을 기록한다.

### Task 1: 솔루션 뼈대와 레지스터 맵

**Files:**
- Create: `MesPoc.sln`, `src/FakePlc.Core/FakePlc.Core.csproj`, `src/FakePlc.Core/RegisterMap.cs`, `tests/FakePlc.Tests/FakePlc.Tests.csproj`, `tests/FakePlc.Tests/RegisterMapTests.cs`, `.gitignore`

**Interfaces:**
- Produces: `static class Reg` — `const ushort Equipment=0, CurrentProduct=1, NextProduct=2, Qty=3, Running=4, CurrentSpm=5, TargetSpm=6, TargetQty=7, PlanCount=100, PlanBase=101, N=200, M=201, K=202; const int PlanRowSize=6, MaxPlanRows=12;` 그리고 `static ushort PlanRowAddress(int rowNo1Based)`.

- [ ] **Step 1: 실패하는 테스트** — `RegisterMapTests.PlanRowAddress_row1_is_101_row12_is_167`: `Reg.PlanRowAddress(1)==101`, `Reg.PlanRowAddress(12)==167`, `Reg.PlanBase + Reg.MaxPlanRows*Reg.PlanRowSize - 1 == 172`.
- [ ] **Step 2: 실행해 실패 확인** — `dotnet test tests/FakePlc.Tests --filter RegisterMapTests` → 컴파일 실패(`Reg` 없음).
- [ ] **Step 3: 구현** — `git init`, 솔루션·두 프로젝트(net8.0, xUnit) 생성, `.gitignore`(bin/obj/node_modules/log/), `Reg` 작성.
- [ ] **Step 4: 통과 확인** — 같은 명령 → PASS.
- [ ] **Step 5: 커밋** — `git add -A && git commit -m "scaffold solution and register map"`

### Task 2: 계획 모델·코덱·기본 계획 (PLC-010, 012)

**Files:**
- Create: `src/FakePlc.Core/PlanRow.cs`, `PlanCodec.cs`, `DefaultPlan.cs`
- Test: `tests/FakePlc.Tests/PlanCodecTests.cs`

**Interfaces:**
- Produces:
  - `record PlanRow(int StartMin, int EndMin, ushort ProductCode, ushort TargetQty)` — 분 단위(0:00 기준), `StartMin` 0~1439, `EndMin` 1~1440, `ProductCode==0`이면 `TargetQty==0`. `bool IsProduction => ProductCode != 0`.
  - `static class PlanCodec` — `ushort[] Encode(IReadOnlyList<PlanRow> rows)`(길이 73: 인덱스 0=행 수(주소 100), 이후 행당 6칸), `IReadOnlyList<PlanRow> Decode(ushort[] regs)`(길이 73 입력). `EndMin==1440`은 시 24, 분 0으로 쓰고, 읽을 때 종료 24:00은 1440으로, **시작 24:00은 0으로 정규화**한다 **[RF-1]**.
  - `static class DefaultPlan { static IReadOnlyList<PlanRow> Rows }` — Global Constraints의 6행.

- [ ] **Step 1: 실패하는 테스트** (`PlanCodecTests`)
  - `Encode_default_plan_row1`: 기본 계획 인코딩 후 `regs[0]==6`, `regs[1..6]=={9,0,12,0,1,5000}`.
  - `Encode_lunch_row_has_product0_target0`: 2번째 행 `{12,0,13,0,0,0}`.
  - `Encode_last_row_end_24h`: 3행 `18:00~24:00`이 `{18,0,24,0,3,10000}`.
  - `Decode_roundtrips_default_plan`: `Decode(Encode(x))` 동등.
  - `Decode_start_24h_is_normalized_to_0` **[RF-1]**: 행 `{24,0,9,0,4,20000}` → `StartMin==0, EndMin==540`.
  - `Decode_count_zero_returns_empty`.
- [ ] **Step 2: 실행해 실패 확인** — `dotnet test tests/FakePlc.Tests --filter PlanCodecTests` → FAIL.
- [ ] **Step 3: 구현** — 위 시그니처 그대로.
- [ ] **Step 4: 통과 확인** — PASS.
- [ ] **Step 5: 커밋** — `git commit -m "plan row model, codec and default plan"`

### Task 3: 현재 시각의 행 찾기와 다음 생산 행 (PLC-009, 014)

**Files:**
- Create: `src/FakePlc.Core/PlanCursor.cs`
- Test: `tests/FakePlc.Tests/PlanCursorTests.cs`

**Interfaces:**
- Consumes: `PlanRow`, `DefaultPlan`.
- Produces: `static class PlanCursor`
  - `int FindRowIndexAt(IReadOnlyList<PlanRow> rows, int minuteOfDay)` — `StartMin <= m < EndMin`인 행의 인덱스, 없으면 -1.
  - `int NextProductionIndex(IReadOnlyList<PlanRow> rows, int fromIndex)` — `fromIndex` 다음부터 순서대로 생산 행을 찾고 끝을 넘으면 처음부터 돈다. 생산 행이 하나뿐이면 자기 자신, 없으면 -1.
  - `int NextProductionIndexAfterTime(IReadOnlyList<PlanRow> rows, int minuteOfDay)` — 대기용: 시작 시각이 `minuteOfDay` 이후인 가장 가까운 생산 행, 없으면 처음 생산 행(하루 넘김), 없으면 -1.

- [ ] **Step 1: 실패하는 테스트** (기본 계획 기준, 동작 상세 시나리오 ①②③ 값 그대로)
  - `FindRowIndexAt_10_00_is_row0`, `..._12_30_is_lunch_row1`, `..._02_00_is_last_row5`(24:00~09:00은 시작 0으로 정규화된 상태), `..._00_00_is_row5`, `..._24h_boundary_09_00_is_row0`.
  - `NextProductionIndex_from_row0_skips_lunch_returns_row2`, `..._from_last_wraps_to_row0`, `..._single_production_row_returns_itself`, `..._no_production_rows_returns_minus1`.
  - `NextProductionIndexAfterTime_12_30_returns_row2`(13:00 코드2), `..._after_last_start_wraps_to_first`.
- [ ] **Step 2: 실행해 실패 확인** — `--filter PlanCursorTests` → FAIL.
- [ ] **Step 3: 구현** — 위 시그니처.
- [ ] **Step 4: 통과 확인** — PASS.
- [ ] **Step 5: 커밋** — `git commit -m "plan cursor: row lookup and next production row"`

### Task 4: 가동/비가동 주기 시계 (PLC-008)

**Files:**
- Create: `src/FakePlc.Core/DutyCycleClock.cs`
- Test: `tests/FakePlc.Tests/DutyCycleClockTests.cs`

**Interfaces:**
- Produces: `class DutyCycleClock` — 생성자 `(int runMinutes, int stopMinutes)`; `void AdvanceSeconds(int seconds)`; `bool IsRunning { get; }`; `void Reset(int runMinutes, int stopMinutes)`(경과 0, 가동 구간부터).

- [ ] **Step 1: 실패하는 테스트** (M=5, K=1)
  - `Running_during_first_5_minutes`: 299초 후 가동, 300초 후 비가동.
  - `Stopped_between_5_and_6_minutes`: 359초 비가동, 360초 가동.
  - `Cycle_repeats`: 660초(11분) 비가동, 719초 비가동, 720초 가동.
  - `Reset_restarts_from_run_phase`: 310초 비가동 상태에서 `Reset(5,1)` → 가동.
- [ ] **Step 2: 실행해 실패 확인** — FAIL.
- [ ] **Step 3: 구현** — 누적 경과 초를 `(M+K)*60`으로 나눈 나머지로 판정.
- [ ] **Step 4: 통과 확인** — PASS.
- [ ] **Step 5: 커밋** — `git commit -m "duty cycle clock"`

### Task 5: PLC 엔진 — 1초 틱, 대기, 목표 도달 전환 (PLC-002~005, 007, 009, 011, 014)

**Files:**
- Create: `src/FakePlc.Core/PlcEngine.cs`, `IClock.cs`(같은 파일 가능)
- Test: `tests/FakePlc.Tests/PlcEngineTests.cs`

**Interfaces:**
- Consumes: `PlanRow`, `PlanCursor`, `DutyCycleClock`, `DefaultPlan`.
- Produces:
  - `interface IClock { DateTime Now { get; } }`
  - `record PlcSettings(ushort N, ushort M, ushort K, ushort TargetSpm) { static PlcSettings Default => new(1,5,1,60); }`
  - `record PlcSnapshot(ushort Equipment, ushort CurrentProduct, ushort NextProduct, ushort Qty, ushort Running, ushort CurrentSpm, ushort TargetSpm, ushort TargetQty)`
  - `class PlcEngine` — 생성자 `(IClock clock, IReadOnlyList<PlanRow> plan, PlcSettings settings)`(생성 시 FN-PLC-09 규칙으로 초기 행 결정); `void Tick()`(1초 분); `void ApplyPlan(IReadOnlyList<PlanRow> plan)`(교체 후 FN-PLC-09 재시작, 수량 0, **주기 시계는 유지**); `void ApplySettings(PlcSettings s)`(수량 유지, N·목표SPM은 즉시, **M 또는 K가 바뀌면 주기 시계 Reset**); `PlcSnapshot Snapshot { get; }`; `IReadOnlyList<PlanRow> Plan`; `PlcSettings Settings`. 설비 코드는 항상 1.

- [ ] **Step 1: 실패하는 테스트** (`FakeClock : IClock`로 시각 주입. 동작 상세 시나리오 ①~⑩ 그대로)
  - `Start_10_00_begins_row0_immediately`(①): 현재 1, 다음 2, 수량 0, 목표 5000, 가동 1.
  - `Start_12_30_waits_then_starts_code2_at_13_00`(②): 12:30 스냅샷 현재 0·다음 2·수량 0·목표 0·가동 0·SPM 0; 시계를 13:00으로 옮기고 `Tick()` → 현재 2, 다음 3, 목표 6000, 가동 시작.
  - `Start_02_00_begins_code4_next_code1`(③).
  - `Reaching_target_switches_immediately_and_skips_lunch`(④): 10:30에 수량을 목표까지 올린 틱 직후 현재 2, 다음 3, 수량 0, 목표 6000.
  - `Last_row_wraps_to_first_row`(⑤), `Single_production_row_repeats_itself`(⑥), `No_production_rows_keeps_zero_and_stopped`(⑦, 행 0개·전부 코드 0 두 경우).
  - `Apply_plan_restarts_from_current_time_row_with_qty0`(⑧): 13:20 적용 → 코드 2 행, 수량 0.
  - `Stop_phase_freezes_qty_and_spm0`(⑨): M=5,K=1에서 301초째 이후 수량 불변·가동 0·SPM 0, 360초 이후 재개.
  - `Changing_N_applies_next_second_without_resetting_qty`(⑩): N=1→2, 다음 틱 +2, SPM 120.
  - `Changing_M_or_K_resets_duty_cycle`: 비가동 중 K 변경 → 즉시 가동 구간부터.
  - `Duty_clock_keeps_running_while_waiting`: 대기 30분 후 대기 종료 시점의 주기 위치가 30분 경과 상태.
  - `Overshoot_does_not_carry_over_and_stays_within_16bit` **[RF-2]**: N=1000, 남은 300에서 틱 → 수량 0, 새 행 목표수량; 어떤 스냅샷 값도 ≤ 65,535.
- [ ] **Step 2: 실행해 실패 확인** — `--filter PlcEngineTests` → FAIL.
- [ ] **Step 3: 구현** — `Tick()`은 동작 상세 'B. 1초마다 하는 일' 순서(주기 시계 진행 → 대기 종료 확인 → 가동 중이면 +N → 목표 이상이면 즉시 다음 생산 행, 수량 0 → 스냅샷 갱신)를 따른다. 대기 중에는 `Running=0`이고 `TargetQty=0`. `PlcSnapshot.CurrentSpm = Running ? N*60 : 0`을 `ushort`로 캐스팅하기 전에 65,535로 클램프.
- [ ] **Step 4: 통과 확인** — PASS.
- [ ] **Step 5: 커밋** — `git commit -m "plc engine: tick, waiting, target switch"`

### Task 6: 계획·설정 파일 저장 (PLC-010, 013)

**Files:**
- Create: `src/FakePlc.Core/PlcStore.cs`
- Test: `tests/FakePlc.Tests/PlcStoreTests.cs`

**Interfaces:**
- Produces: `class PlcStore` — 생성자 `(string directory)`; `IReadOnlyList<PlanRow> LoadPlan()`(파일 없으면 `DefaultPlan.Rows`); `void SavePlan(IReadOnlyList<PlanRow>)`; `PlcSettings LoadSettings()`(파일 없으면 `PlcSettings.Default`); `void SaveSettings(PlcSettings)`. 파일명 `plan.json`, `settings.json`. 파일이 깨졌으면 기본값으로 대체(예외 던지지 않음).

- [ ] **Step 1: 실패하는 테스트** — `LoadPlan_without_file_returns_default`, `SaveThenLoad_plan_roundtrips_including_empty_plan`, `LoadSettings_without_file_returns_1_5_1_60`, `SaveThenLoad_settings_roundtrips`, `Corrupt_file_falls_back_to_default`. 임시 디렉터리 사용.
- [ ] **Step 2: 실행해 실패 확인** — FAIL.
- [ ] **Step 3: 구현** — `System.Text.Json`.
- [ ] **Step 4: 통과 확인** — PASS.
- [ ] **Step 5: 커밋** — `git commit -m "plc file store"`

### Task 7: Modbus TCP 슬레이브 호스트 (PLC-001, 002, 005, 012, 013)

**Files:**
- Create: `src/FakePlc/FakePlc.csproj`, `Program.cs`, `ModbusHost.cs`
- Test: `tests/FakePlc.Tests/ModbusHostTests.cs` (실제 TCP 로컬 포트 사용)

**Interfaces:**
- Consumes: `PlcEngine`, `PlcStore`, `PlanCodec`, `Reg`.
- Produces: `class ModbusHost : IDisposable` — 생성자 `(PlcEngine engine, PlcStore store, IClock clock, int port)`; `void Start()`(NModbus TCP 슬레이브 unit id 1, 1초 `Tick` 타이머, 틱마다 스냅샷을 레지스터 0~7에 반영); 쓰기 이벤트 처리: ① **주소 100을 포함하는 쓰기**는 100부터 필요한 길이를 읽어 `PlanCodec.Decode` → `engine.ApplyPlan` → `store.SavePlan`; ② 주소 6, 200~202 쓰기는 설정으로 조합해 `engine.ApplySettings` → `store.SaveSettings`; ③ 0~5, 7번과 그 밖의 주소 쓰기는 무시(값 유지). 기본 포트 502, 실행 인자 `--port`로 변경.

- [ ] **Step 1: 실패하는 테스트** — `ModbusHostTests`(포트 15020, NModbus 마스터로 접속, 시계 고정)
  - `Read_0_to_7_returns_snapshot_values`: 10:00 시작 → `{1,1,2,0,1,60,60,5000}`.
  - `FC16_write_plan_replaces_plan_and_restarts`: 3행 계획을 `PlanCodec.Encode` 결과로 100번부터 쓰고 → 1번 레지스터가 해당 시각 행의 제품, 3번이 0. `plan.json`이 저장됨.
  - `Write_settings_registers_applies_and_persists`: 200=2 쓰기 → 다음 틱 후 5번=120, `settings.json` 갱신.
  - `Write_to_read_only_registers_is_ignored`: 3번에 999 쓰기 후 읽기 → 변하지 않음.
  - `Restart_loads_saved_plan_and_settings`.
- [ ] **Step 2: 실행해 실패 확인** — FAIL.
- [ ] **Step 3: 구현** — `Program.cs`는 `PlcStore("plc-data")`로 로드 → 엔진 → 호스트 시작 → Enter 대기. 레지스터 접근은 `lock`으로 엔진과 직렬화.
- [ ] **Step 4: 통과 확인** — PASS. 수동 확인: `dotnet run --project src/FakePlc -- --port 5020` 후 아무 Modbus 클라이언트로 0~7번 읽기.
- [ ] **Step 5: 커밋** — `git commit -m "fake plc modbus slave host"`

---

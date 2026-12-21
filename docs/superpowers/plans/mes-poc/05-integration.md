# Part D. 통합 (Task 24)

> 전체 맥락(Goal·Global Constraints·Review Focus·파일 구조)은 [00-index.md](00-index.md)를 먼저 읽는다. 이 파일의 Task도 그 제약을 따른다.
> **For agentic workers:** superpowers:subagent-driven-development 또는 superpowers:executing-plans로 Task 단위 실행. 체크박스(`- [ ]`)로 진행을 기록한다.

### Task 24: 전체 연동 확인과 실행 문서

**Files:**
- Create: `README.md`(실행 순서·접속 계정 입력 방법·포트), `tests/MesServer.Tests/EndToEnd/EndToEndTests.cs`

**Interfaces:**
- Consumes: 모든 이전 Task.
- Produces: 실행 순서 문서 — ① MariaDB 준비 후 `admin_user`에 계정을 SQL로 직접 INSERT(UI 없음), ② `dotnet run --project src/FakePlc`, ③ `dotnet run --project src/MesServer`, ④ `npm --prefix src/MesWeb run dev`.

- [ ] **Step 1: 실패하는 테스트** (`EndToEndTests`, 실제 `ModbusHost`(포트 15021, 시계 고정) + 서버 + `TestDb`)
  - `Latest_shows_plc_values_after_first_poll`: 폴링 주기 200ms로 올려 로그인 → `/api/equipment/latest`가 `1500T`, `NE FR DR INR`, `OK`.
  - `Saving_plan_changes_plc_and_latest_reflects_it`: 계획 저장 후 PLC 현재 제품이 새 계획 기준으로 바뀌고 `production_plan`과 일치.
  - `Saving_settings_N2_makes_spm_120_in_latest`.
  - `Plc_down_for_10_polls_shows_DOWN_then_recovers_and_resyncs`: 호스트 중지 → 10회 후 `DOWN`, 재시작 → `OK` + PLC에 DB 계획이 다시 쓰임.
  - `Killing_session_row_forces_401`.
- [ ] **Step 2: 실행해 실패 확인** — FAIL(없던 테스트).
- [ ] **Step 3: 구현** — 테스트용 조립 헬퍼와 `README.md`.
- [ ] **Step 4: 통과 확인** — `MES_TEST_DB=... dotnet test` 전체 PASS, 수동: 세 프로그램을 띄우고 브라우저에서 로그인 → 모니터링 수량이 10초마다 증가(N=1이면 약 10씩), 5분 후 비가동 1분을 눈으로 확인.
- [ ] **Step 5: 커밋** — `git commit -m "end-to-end tests and readme"`

---

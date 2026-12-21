# Part B-1. 서버 기반 (Task 8~13)

> 전체 맥락(Goal·Global Constraints·Review Focus·파일 구조)은 [00-index.md](00-index.md)를 먼저 읽는다. 이 파일의 Task도 그 제약을 따른다.
> **For agentic workers:** superpowers:subagent-driven-development 또는 superpowers:executing-plans로 Task 단위 실행. 체크박스(`- [ ]`)로 진행을 기록한다.

### Task 8: 서버 뼈대와 DB 스키마·기본 데이터 (DB-001~009)

**Files:**
- Create: `db/schema.sql`, `src/MesServer/MesServer.csproj`, `Program.cs`, `Data/Db.cs`, `Data/DbInitializer.cs`
- Test: `tests/MesServer.Tests/MesServer.Tests.csproj`, `TestDb.cs`(공용 헬퍼), `Data/DbInitializerTests.cs`

**Interfaces:**
- Produces:
  - `db/schema.sql`: 데이터 명세 B의 7개 테이블(`equipment_reading`, `equipment_status`, `code_master`, `admin_user`, `production_plan`, `equipment_setting`, `user_session`)을 컬럼·타입·키·인덱스 그대로 `CREATE TABLE IF NOT EXISTS`.
  - `class Db` — 생성자 `(string connectionString)`; `Task<MySqlConnection> OpenAsync()`.
  - `class DbInitializer` — `Task InitializeAsync()`: 스키마 적용 후 ① `code_master`가 비어 있으면 기본 코드 5건 삽입, ② `production_plan`이 비어 있으면 기본 계획 6행 삽입(`DefaultPlan` 사용, 24:00 시작은 00:00으로 저장 **[RF-1]**), ③ `equipment_setting`에 설비 1 줄이 없으면 기본 설정 삽입. 이미 있으면 덮어쓰지 않는다. `admin_user`는 건드리지 않는다.
  - `TestDb` — `MES_TEST_DB`로 접속하고 테이블을 DROP 후 재생성하는 헬퍼, 값이 없으면 `Skip`.

- [ ] **Step 1: 실패하는 테스트** — `Initialize_inserts_default_codes_plan_setting`(코드 5건, 계획 6행: 6행째 `start 0:00, end 9:00, 제품4, 20000`, 설정 `1,5,1,60`), `Initialize_twice_does_not_duplicate_or_overwrite`(첫 실행 후 코드 이름을 바꾸고 재실행해도 유지).
- [ ] **Step 2: 실행해 실패 확인** — `MES_TEST_DB=... dotnet test tests/MesServer.Tests --filter DbInitializerTests` → FAIL.
- [ ] **Step 3: 구현** — Dapper 파라미터 쿼리. `Program.cs`는 연결 문자열을 `appsettings.json`의 `ConnectionStrings:Mes`에서 읽는다.
- [ ] **Step 4: 통과 확인** — PASS.
- [ ] **Step 5: 커밋** — `git commit -m "server scaffold, schema and default data"`

### Task 9: 로그 전용 스레드와 4종 로그 (SVR-004/005/011~014/016, COM-003~006)

**Files:**
- Create: `src/MesServer/Logging/LogQueue.cs`, `MesLog.cs`
- Test: `tests/MesServer.Tests/Logging/LogQueueTests.cs`

**Interfaces:**
- Produces:
  - `enum LogKind { Collector, Api, Client, Process }`
  - `interface IMesLog { void Write(LogKind kind, string message); }` — 호출자는 큐에 넣기만 한다.
  - `class LogQueue : IMesLog, IDisposable` — 생성자 `(string rootDir, Func<DateTime> now)`; 전용 스레드 하나가 큐를 비우며 `<rootDir>/log/<yyyy-MM-dd>/<kind>.txt`(`collector.txt`, `api.txt`, `client.txt`, `process.txt`)에 `[yyyy-MM-dd HH:mm:ss] 메시지` 한 줄씩 추가. 날짜는 **로그가 발생한 시각** 기준. `Dispose()`는 큐를 모두 비운 뒤 종료.

- [ ] **Step 1: 실패하는 테스트** — `Writes_line_with_timestamp_prefix`(`[2026-12-21 10:00:10] 폴링 성공 ...`), `Separates_files_by_kind`, `Uses_date_folder_of_log_time`(시계를 자정 전후로 옮겨 두 폴더에 나뉘어 기록), `Preserves_order_from_many_threads`(스레드 8개 × 100줄, 스레드별 순서 유지), `Dispose_flushes_pending_lines`.
- [ ] **Step 2: 실행해 실패 확인** — FAIL.
- [ ] **Step 3: 구현** — `BlockingCollection<(LogKind, DateTime, string)>` + `Thread`.
- [ ] **Step 4: 통과 확인** — PASS.
- [ ] **Step 5: 커밋** — `git commit -m "log queue with dedicated writer thread"`

### Task 10: 코드 테이블 저장소와 이름 변환 (DB-003, SVR-009, FN-SVR-03, 06)

**Files:**
- Create: `src/MesServer/Data/CodeRepository.cs`, `Services/CodeNameResolver.cs`
- Test: `tests/MesServer.Tests/Data/CodeRepositoryTests.cs`, `Services/CodeNameResolverTests.cs`

**Interfaces:**
- Consumes: `Db`, `TestDb`.
- Produces:
  - `record CodeItem(string CodeType, ushort CodeValue, string? Name, string? PartNo)` — `CodeType`은 `"EQUIPMENT"` 또는 `"PRODUCT"`.
  - `class CodeRepository` — `Task<IReadOnlyList<CodeItem>> ListAsync(string? type)`; `Task<bool> InsertAsync(CodeItem)`(중복이면 `false`); `Task<bool> UpdateAsync(CodeItem)`(이름·품번만 변경, 없으면 `false`); `Task<bool> DeleteAsync(string type, ushort value)`.
  - `class CodeNameResolver` — `Task<string?> ResolveAsync(string type, ushort code)`: 코드 0 → `null`(빈 값); 테이블에 없거나 이름이 NULL/빈 문자열/공백 → `"미등록(코드값)"`(예: `미등록(7)`); 그 외 이름.

- [ ] **Step 1: 실패하는 테스트**
  - 저장소: `Insert_duplicate_returns_false`, `Update_changes_name_and_partno_only`, `Delete_removes_row`, `List_filters_by_type`, `Insert_with_null_name_allowed`.
  - 변환: `Resolve_zero_returns_null`, `Resolve_unknown_returns_미등록_7`, `Resolve_null_or_blank_name_returns_미등록`, `Resolve_known_returns_name`.
  - **[RF-4]** `Name_with_sql_special_chars_is_stored_verbatim`: 이름 `NE FR ' OR 1=1 --` 등록 후 조회 값이 동일하고 다른 줄이 영향받지 않음.
- [ ] **Step 2: 실행해 실패 확인** — FAIL.
- [ ] **Step 3: 구현** — 모든 쿼리는 Dapper 파라미터. 코드값 0 거절은 API 계층(Task 15)에서 한다.
- [ ] **Step 4: 통과 확인** — PASS.
- [ ] **Step 5: 커밋** — `git commit -m "code repository and name resolver"`

### Task 11: 로그인·세션 (SVR-015, 016, 021, DB-004, DB-009, FN-SVR-07, 11)

**Files:**
- Create: `src/MesServer/Data/UserRepository.cs`, `SessionRepository.cs`, `Auth/AuthService.cs`, `SessionMiddleware.cs`, `AuthEndpoints.cs`
- Test: `tests/MesServer.Tests/Auth/AuthTests.cs` (WebApplicationFactory + `TestDb`)

**Interfaces:**
- Consumes: `Db`, `IMesLog`(Client 로그), `Func<DateTime> now`.
- Produces:
  - `enum LoginFailure { IdMissing, PwMissing, UnknownId, PwMismatch }`
  - `class AuthService` — `Task<(string? SessionId, LoginFailure? Failure)> LoginAsync(string? id, string? pw, string clientIp)`; `Task<string?> ValidateAsync(string sessionId)`(유효하면 user_id, 없음·만료면 null이고 만료 줄은 삭제); `Task LogoutAsync(string sessionId)`. 세션 ID는 `RandomNumberGenerator` 32바이트의 URL-safe 문자열(64자 이하). 만료 = 로그인 + 12시간.
  - 미들웨어: `/api/auth/login`을 제외한 `/api/**`는 쿠키 `mes_session`이 유효해야 통과, 아니면 401.
  - 엔드포인트: `POST /api/auth/login`(본문 `{id, pw}`; 200 + `Set-Cookie: mes_session=...; HttpOnly; SameSite=Strict; Path=/`(HTTPS면 `Secure`) / 400 미입력 / 401 인증 실패), `POST /api/auth/logout`(204, 세션 삭제·쿠키 만료). 응답 본문에 토큰을 담지 않는다.
  - 로그인 실패는 Client 로그에 `IP:포트 로그인 실패 원인=ID 미입력|PW 미입력|존재하지 않는 ID|PW 불일치`.

- [ ] **Step 1: 실패하는 테스트** (`AuthTests`)
  - `Login_ok_sets_httponly_samesite_strict_cookie_and_no_token_in_body`.
  - `Login_empty_id_400_and_logs_ID_미입력`, `..._empty_pw_400_...`, `Login_unknown_id_401_logs_존재하지_않는_ID`, `Login_wrong_pw_401_logs_PW_불일치`.
  - `Protected_endpoint_without_cookie_401`, `Logout_deletes_session_then_401`.
  - `Session_expires_after_12_hours` **[RF-5]**: 시계 +11:59 → 200, +12:00 → 401이며 `user_session` 줄 삭제.
  - `Deleting_session_row_in_db_forces_401_on_next_request` **[RF-5]**.
  - `Login_with_sql_injection_string_fails` **[RF-4]**: id=`' OR 1=1 --`, pw=`x` → 401, 세션 줄 없음. 한글·공백이 든 ID/PW(`홍 길동`/`비 밀`)는 정상 로그인.
  - `Session_ids_are_unique_and_unpredictable_length`(100회 로그인, 중복 없음, 길이 ≥ 40).
- [ ] **Step 2: 실행해 실패 확인** — FAIL.
- [ ] **Step 3: 구현** — PW는 평문 비교(확정). 보호 대상 판정은 경로 접두사 `/api/`.
- [ ] **Step 4: 통과 확인** — PASS.
- [ ] **Step 5: 커밋** — `git commit -m "login, session cookie auth and middleware"`

### Task 12: PLC 클라이언트 — Modbus 마스터 (SVR-001, 003, FN-SVR-01)

**Files:**
- Create: `src/MesServer/Plc/PlcReading.cs`, `IPlcClient.cs`, `ModbusPlcClient.cs`
- Test: `tests/MesServer.Tests/Plc/ModbusPlcClientTests.cs` (Task 7의 `ModbusHost`를 로컬에서 띄움 — `FakePlc` 프로젝트 참조)

**Interfaces:**
- Consumes: `Reg`, `PlanRow`, `PlanCodec`, `PlcSettings` (FakePlc.Core).
- Produces:
  - `record PlcReading(ushort Equipment, ushort CurrentProduct, ushort NextProduct, ushort Qty, bool Running, ushort CurrentSpm, ushort TargetSpm, ushort TargetQty)`
  - `interface IPlcClient { Task<PlcReading> ReadAsync(CancellationToken ct); Task WritePlanAsync(IReadOnlyList<PlanRow> rows, CancellationToken ct); Task WriteSettingsAsync(PlcSettings s, CancellationToken ct); }`
  - `class ModbusPlcClient : IPlcClient` — 생성자 `(string host, int port, TimeSpan timeout)`. 호출마다 연결(또는 끊긴 연결 재생성), 읽기는 0~7번 8칸 한 번, `WritePlanAsync`는 100번부터 73칸 FC16 한 번, `WriteSettingsAsync`는 6번 1칸 + 200~202 3칸. 이 외 주소에는 쓰는 메서드를 만들지 않는다. 실패는 `PlcCommException(string reason)`으로 감싼다(연결 실패/타임아웃/응답 오류 구분).

- [ ] **Step 1: 실패하는 테스트**
  - `Read_returns_snapshot_from_host`.
  - `WritePlan_then_host_plan_matches`, `WriteSettings_then_host_settings_match`.
  - `Read_when_nothing_listening_throws_PlcCommException_connect_failure`.
  - `Read_times_out_within_timeout` **[RF-3]**: 연결은 받되 응답하지 않는 TCP 리스너, 타임아웃 500ms → 약 500ms 안에 `PlcCommException`(타임아웃).
  - `Client_has_no_method_that_writes_outside_plan_and_settings`: `typeof(IPlcClient)`의 메서드 이름이 정확히 `ReadAsync, WritePlanAsync, WriteSettingsAsync`.
- [ ] **Step 2: 실행해 실패 확인** — FAIL.
- [ ] **Step 3: 구현** — NModbus `ModbusFactory.CreateMaster`, `CancellationToken` + 타임아웃 결합.
- [ ] **Step 4: 통과 확인** — PASS.
- [ ] **Step 5: 커밋** — `git commit -m "modbus plc client"`

### Task 13: 폴링 워커 — 저장·통신 상태·재전송 (SVR-002, 004~007, 022, DB-002, DB-005, FN-SVR-02, 04, 12)

**Files:**
- Create: `src/MesServer/Data/ReadingRepository.cs`, `PlanRepository.cs`, `SettingRepository.cs`, `Polling/CommState.cs`, `PollingWorker.cs`, `Resync.cs`
- Test: `tests/MesServer.Tests/Polling/CommStateTests.cs`, `PollingWorkerTests.cs`

**Interfaces:**
- Consumes: `IPlcClient`, `IMesLog`, `Db`, `PlcReading`.
- Produces:
  - `class CommState` — `bool OnSuccess(PlcReading r, DateTime at)`(**끊김→정상 전이면 true**를 돌려줌 = 재전송 신호), `void OnFailure()`, `bool IsDown`(초기값 true), `int ConsecutiveFailures`, `PlcReading? LastReading`, `DateTime? LastReceivedAt`.
  - `class ReadingRepository` — `Task InsertAsync(DateTime receivedAt, PlcReading r)`(+ `equipment_status` UPSERT 같은 트랜잭션); `Task<DateTime?> GetLastReceivedAtAsync(ushort equipmentCode)`.
  - `class PlanRepository` — `Task<IReadOnlyList<PlanRow>> GetAsync()`; `Task ReplaceAsync(IReadOnlyList<PlanRow>, DateTime now)`(트랜잭션으로 전체 교체).
  - `class SettingRepository` — `Task<PlcSettings> GetAsync(ushort equipmentCode)`; `Task SaveAsync(ushort equipmentCode, PlcSettings, DateTime now)`(없으면 추가).
  - `class PollingWorker : BackgroundService` — 10초마다 `ReadAsync`(주기는 `TimeSpan period` 주입, 기본 10초). 성공: DB 저장, `CommState.OnSuccess`, 수집기 로그 `폴링 성공 설비=1 현재=1 다음=2 수량=120/5000 가동=1`. 실패: DB 쓰기 없음, `OnFailure`, 로그 `폴링 실패 원인=<reason> 연속=<n>`. **끊김→정상 전이 때와 서버 시작 후 첫 성공 때** `Resync.RunAsync()` 호출.
  - `class Resync` — `Task RunAsync()`: DB 계획 → 설정 순으로 PLC에 쓰고 각각 수집기 로그(`재전송 성공 행수=6 N=1 M=5 K=1 목표SPM=60` / 실패 원인). 실패하면 다음 성공 폴링에서 다시 시도(플래그 유지).
  - `CommState` 싱글톤은 DI로 `LatestEndpoints`와 공유한다.

- [ ] **Step 1: 실패하는 테스트**
  - `CommState`: `Initially_down`, `Nine_failures_then_still_down_after_success_becomes_up`(시작 후 첫 성공이면 정상), `Ten_consecutive_failures_marks_down_and_success_recovers_and_signals_resync`, `Failure_count_resets_on_success`. 정상 상태에서 9회 실패는 정상 유지, 10회째에 끊김.
  - `PollingWorker`(가짜 `IPlcClient` + 짧은 주기):
    - `Success_inserts_reading_and_upserts_status_and_logs`: 2회 성공 → `equipment_reading` 2줄(값 같아도), `equipment_status` 1줄, 수집기 로그 2줄.
    - `Failure_writes_nothing_to_db_and_logs_reason_with_consecutive_count`.
    - `Keeps_polling_after_failure`(실패 후 다음 주기에 다시 시도).
    - `Resync_on_first_success_after_start_writes_plan_then_settings_in_order`(호출 순서 검증).
    - `Resync_after_recovery_from_down`, `Resync_failure_retries_on_next_successful_poll`.
    - **[RF-3]** `Hanging_plc_does_not_delay_next_cycle`: `ReadAsync`가 취소 토큰이 올 때까지 안 끝나는 가짜 → 타임아웃 후 다음 주기가 시작됨(워커는 `ReadAsync`에 주기보다 짧은 타임아웃 토큰을 전달).
  - 저장소: `PlanRepository_ReplaceAsync_replaces_all_rows_atomically`(중간 예외 시 기존 유지), `SettingRepository_SaveAsync_inserts_when_missing`.
- [ ] **Step 2: 실행해 실패 확인** — FAIL.
- [ ] **Step 3: 구현** — 주기는 `PeriodicTimer`. DB 저장 실패는 API 로그가 아니라 수집기 로그에 원인을 남기고 상태는 건드리지 않는다.
- [ ] **Step 4: 통과 확인** — PASS.
- [ ] **Step 5: 커밋** — `git commit -m "polling worker, comm state, resync"`

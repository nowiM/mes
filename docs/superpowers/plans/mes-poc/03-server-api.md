# Part B-2. 서버 API (Task 14~18)

> 전체 맥락(Goal·Global Constraints·Review Focus·파일 구조)은 [00-index.md](00-index.md)를 먼저 읽는다. 이 파일의 Task도 그 제약을 따른다.
> **For agentic workers:** superpowers:subagent-driven-development 또는 superpowers:executing-plans로 Task 단위 실행. 체크박스(`- [ ]`)로 진행을 기록한다.

### Task 14: 최신 데이터 API (SVR-008, FN-SVR-05, WEB-015)

**Files:**
- Create: `src/MesServer/Endpoints/LatestEndpoints.cs`
- Test: `tests/MesServer.Tests/Endpoints/LatestEndpointTests.cs`

**Interfaces:**
- Consumes: `CommState`, `CodeNameResolver`, `ReadingRepository.GetLastReceivedAtAsync`.
- Produces: `GET /api/equipment/latest` → 200 JSON
  `{ equipmentName, currentProductName, nextProductName, productionQty, targetQty, running, currentSpm, targetSpm, commStatus, lastReceivedAt }` (`commStatus`는 `"OK"` 또는 `"DOWN"`, 수량·이름이 없으면 `null`). `static void MapLatestEndpoints(this WebApplication app)`.

- [ ] **Step 1: 실패하는 테스트**
  - `Normal_returns_names_and_values`: 설비 1500T, 현재 NE FR DR INR, 다음 NE RR DR INR, `1230/5000`, `commStatus=OK`.
  - `Current_product_zero_returns_null_name_qty_target`(코드 0 → 세 값 `null`, `running=false`, SPM은 PLC 값).
  - `Next_product_zero_returns_null`.
  - `Unregistered_code_returns_미등록_7`.
  - `Before_first_reception_all_null_and_DOWN`.
  - `Down_after_10_failures_returns_last_values_with_DOWN`.
  - `Unauthenticated_401`.
- [ ] **Step 2: 실행해 실패 확인** — FAIL.
- [ ] **Step 3: 구현** — `CommState.LastReading`을 이름으로 변환해 응답.
- [ ] **Step 4: 통과 확인** — PASS.
- [ ] **Step 5: 커밋** — `git commit -m "latest equipment api"`

### Task 15: 코드 관리 API (SVR-010, FN-SVR-06, API-03~06)

**Files:**
- Create: `src/MesServer/Endpoints/CodeEndpoints.cs`
- Test: `tests/MesServer.Tests/Endpoints/CodeEndpointTests.cs`

**Interfaces:**
- Consumes: `CodeRepository`.
- Produces: `GET /api/codes?type=EQUIPMENT|PRODUCT`(200), `POST /api/codes`(본문 `{codeType, codeValue, name?, partNo?}` → 201 / 400 형식 오류·코드값 0·type 잘못됨 / 409 중복), `PUT /api/codes/{type}/{value}`(200 / 400 / 404; 이름·품번만 변경), `DELETE /api/codes/{type}/{value}`(204 / 404). 모두 401 보호. 실패(500)는 API 로그에 `API 실패 함수=<이름> 원인=<메시지>`.

- [ ] **Step 1: 실패하는 테스트** — `Post_creates_201`, `Post_duplicate_409`, `Post_code_zero_400`, `Post_without_name_allowed`, `Post_invalid_type_400`, `Put_updates_name_and_partno_ignores_type_value_change`, `Put_missing_404`, `Delete_204_then_404`, `Get_filters_by_type`, `All_endpoints_401_without_session`, `Unexpected_db_error_returns_500_and_writes_api_log_with_function_name`.
- [ ] **Step 2: 실행해 실패 확인** — FAIL.
- [ ] **Step 3: 구현**
- [ ] **Step 4: 통과 확인** — PASS.
- [ ] **Step 5: 커밋** — `git commit -m "code management api"`

### Task 16: 생산 계획 API (SVR-017, 018, PLC-006, FN-SVR-08, API-07, 08)

**Files:**
- Create: `src/MesServer/Services/PlanValidator.cs`, `Endpoints/PlanEndpoints.cs`
- Test: `tests/MesServer.Tests/Services/PlanValidatorTests.cs`, `Endpoints/PlanEndpointTests.cs`

**Interfaces:**
- Consumes: `IPlcClient.WritePlanAsync`, `PlanRepository`, `CodeRepository`, `IMesLog`.
- Produces:
  - 요청/응답 DTO `PlanRowDto(string Start, string End, ushort ProductCode, ushort TargetQty)` — 시각은 `"HH:mm"`, 종료는 `"24:00"` 허용, **시작 `"24:00"`은 `00:00`으로 정규화** **[RF-1]**.
  - `class PlanValidator` — `IReadOnlyList<PlanError> Validate(IReadOnlyList<PlanRowDto> rows, ISet<ushort> knownProductCodes)`; `record PlanError(int RowNo, string Message)`. 규칙: 행 수 ≤ 12(0행은 허용), 시작 < 종료, 행끼리 겹침 없음(경계 접촉 허용), 제품 코드는 코드 테이블 값 또는 0, 생산 행 목표수량 1~30,000, 비생산 행 목표수량은 0으로 정규화, 시각 형식 오류 거절. 검사 전 시작 시각순으로 정렬해 행 번호를 1부터 매긴다.
  - `GET /api/plan` → 200 DB의 현재 계획. `PUT /api/plan` → 검사 위반 400(위반 행 번호·메시지) / PLC 쓰기 성공 후 DB 교체 200 / PLC 쓰기 실패 **503, DB 불변** / PLC 성공 후 DB 실패 500 + API 로그. PLC 쓰기 결과는 수집기 로그(`계획 쓰기 성공 행수=6` / `계획 쓰기 실패 원인=...`).

- [ ] **Step 1: 실패하는 테스트**
  - `PlanValidatorTests`: `Valid_default_plan_passes`, `Start_after_end_rejected`, `Overlap_rejected_touching_ok`, `Unknown_product_code_rejected_zero_ok`, `Target_zero_or_30001_rejected_for_production_row`, `Target_30000_and_1_accepted`, `More_than_12_rows_rejected`, `Zero_rows_accepted`, `Bad_time_format_rejected`, `Start_24_00_normalized_to_00_00` **[RF-1]**, `Lunch_row_target_normalized_to_zero`.
  - `PlanEndpointTests`: `Put_valid_writes_plc_then_replaces_db_and_logs_success`(가짜 PLC가 받은 행 == DB 행), `Put_invalid_400_plc_not_called_db_unchanged`, `Put_plc_down_503_db_unchanged_and_logs_failure_reason` **[RF-3]**, `Put_db_failure_after_plc_success_returns_500_and_logs_api_failure`, `Get_returns_db_plan_even_when_plc_down`, `Put_default_plan_with_24h_start_accepted` **[RF-1]**, `401_without_session`.
- [ ] **Step 2: 실행해 실패 확인** — FAIL.
- [ ] **Step 3: 구현** — 저장 순서는 검증 → `WritePlanAsync` → `ReplaceAsync`.
- [ ] **Step 4: 통과 확인** — PASS.
- [ ] **Step 5: 커밋** — `git commit -m "production plan api"`

### Task 17: 설비 설정 API (SVR-019, 020, WEB-014, FN-SVR-10, API-09, 10)

**Files:**
- Create: `src/MesServer/Services/SettingValidator.cs`, `Endpoints/SettingEndpoints.cs`
- Test: `tests/MesServer.Tests/Services/SettingValidatorTests.cs`, `Endpoints/SettingEndpointTests.cs`

**Interfaces:**
- Consumes: `IPlcClient.WriteSettingsAsync`, `SettingRepository`, `IMesLog`.
- Produces: `GET /api/settings` → `{ n, m, k, targetSpm }`(DB). `PUT /api/settings`(본문 같은 형태) → 범위 위반·누락 400 / PLC 성공 후 DB 저장 200 / PLC 실패 503 DB 불변. 범위: N 1~1000, M·K 1~1440, 목표 SPM 1~60,000. 수집기 로그 `설정 쓰기 성공 N=1 M=5 K=1 목표SPM=60`.
  `static IReadOnlyList<string> SettingValidator.Validate(int? n, int? m, int? k, int? targetSpm)`.

- [ ] **Step 1: 실패하는 테스트** — `SettingValidatorTests`: 경계값 0/1/1000/1001(N), 0/1/1440/1441(M·K), 0/1/60000/60001(SPM), null 각각 거절. `SettingEndpointTests`: `Put_valid_writes_plc_then_db`, `Put_out_of_range_400_plc_not_called`, `Put_plc_down_503_db_unchanged` **[RF-3]**, `Get_returns_defaults_1_5_1_60_when_initialized`, `Get_works_when_plc_down`, `401_without_session`.
- [ ] **Step 2: 실행해 실패 확인** — FAIL.
- [ ] **Step 3: 구현**
- [ ] **Step 4: 통과 확인** — PASS.
- [ ] **Step 5: 커밋** — `git commit -m "equipment settings api"`

### Task 18: 클라이언트·API·프로세스 로그 연결과 서버 조립 (SVR-011~014, FN-SVR-09)

**Files:**
- Modify: `src/MesServer/Program.cs`
- Create: `src/MesServer/Logging/RequestLogMiddleware.cs`
- Test: `tests/MesServer.Tests/Logging/RequestLogTests.cs`

**Interfaces:**
- Consumes: `IMesLog`, 앞 Task의 모든 서비스·`MapXxxEndpoints`.
- Produces: `RequestLogMiddleware` — 모든 요청을 Client 로그에 `IP:포트 METHOD /경로`로 기록, 요청 처리 중 `HttpContext.RequestAborted`가 발동하면 `IP:포트 연결 끊김(요청 처리 중)` 기록(연결 유지 감지는 하지 않음). 처리되지 않은 예외는 500 응답과 API 로그(`API 실패 함수=<엔드포인트 이름> 원인=...`). `Program.cs`는 서버 시작 시 DB 초기화 → 프로세스 로그 `서버 시작`, 종료 시 `서버 종료`(`ApplicationStopping`)를 남기고 DI·미들웨어·엔드포인트·워커를 조립한다.

- [ ] **Step 1: 실패하는 테스트** — `Request_logs_ip_port_method_path`, `Client_abort_during_request_logs_disconnect_line`(처리가 느린 테스트 엔드포인트 + 요청 취소), `Unhandled_exception_returns_500_and_api_log_has_function_name_and_reason`, `Process_log_has_start_and_stop_lines`(호스트 시작/중지).
- [ ] **Step 2: 실행해 실패 확인** — FAIL.
- [ ] **Step 3: 구현**
- [ ] **Step 4: 통과 확인** — PASS. 서버 전체 테스트 `dotnet test tests/MesServer.Tests` 통과.
- [ ] **Step 5: 커밋** — `git commit -m "request logging and server composition"`

---

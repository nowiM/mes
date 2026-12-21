# Part C. 웹 (Task 19~23)

> 전체 맥락(Goal·Global Constraints·Review Focus·파일 구조)은 [00-index.md](00-index.md)를 먼저 읽는다. 이 파일의 Task도 그 제약을 따른다.
> **For agentic workers:** superpowers:subagent-driven-development 또는 superpowers:executing-plans로 Task 단위 실행. 체크박스(`- [ ]`)로 진행을 기록한다.

### Task 19: 웹 뼈대·API 클라이언트·로그인·메뉴 (WEB-001, 009, FN-WEB-01, SCR-01)

**Files:**
- Create: `src/MesWeb/`(Vite React TS), `src/api/client.ts`, `src/App.tsx`, `src/pages/Login.tsx`, `src/components/NavBar.tsx`
- Test: `src/MesWeb/src/pages/Login.test.tsx`, `src/api/client.test.ts`

**Interfaces:**
- Produces:
  - `api/client.ts` — `async function api<T>(method: string, path: string, body?: unknown): Promise<T>`(`credentials: 'include'`, JSON). 401을 받으면 `onUnauthorized()` 리스너를 호출하고 `ApiError(status, body)`를 던진다. `function setUnauthorizedHandler(fn: () => void): void`.
  - `App.tsx` — 로그인 안 한 상태에서는 `Login`만 렌더. 로그인 후 상단 메뉴 `[모니터링] [코드 관리] [생산 계획] [설비 설정] [수신 상태] [로그아웃]`. 로그인 여부는 `/api/equipment/latest` 호출 결과(200이면 로그인 상태)로 판단하지 않고 로그인 응답과 401 핸들러로만 관리한다.
  - 로그인 화면 문구: `ID를 입력해 주세요.`, `PW를 입력해 주세요.`, `로그인에 실패했습니다.`, 만료 시 `로그인이 만료되었습니다.`. 계정 생성 UI 없음.

- [ ] **Step 1: 실패하는 테스트**
  - `Login.test`: `Empty_id_shows_ID를_입력해_주세요_without_calling_api`, `Empty_pw_shows_PW를_입력해_주세요`, `Failed_login_shows_로그인에_실패했습니다_only`(실패 원인 비노출), `Success_navigates_to_monitor`, `Password_input_is_masked`, `Unauthorized_event_returns_to_login_with_만료_message`.
  - `client.test`: `Sends_credentials_include`, `401_triggers_handler_and_throws_ApiError`.
- [ ] **Step 2: 실행해 실패 확인** — `npm --prefix src/MesWeb test -- --run` → FAIL.
- [ ] **Step 3: 구현** — Vite 프록시로 `/api`를 서버로 전달.
- [ ] **Step 4: 통과 확인** — PASS.
- [ ] **Step 5: 커밋** — `git commit -m "web scaffold, api client, login, navbar"`

### Task 20: MES 모니터링 화면 (WEB-002~007, 011~013, 015, COM-007, SCR-02)

**Files:**
- Create: `src/MesWeb/src/pages/Monitor.tsx`
- Test: `src/MesWeb/src/pages/Monitor.test.tsx`

**Interfaces:**
- Consumes: `api`, `/api/equipment/latest` 응답 형태(Task 14).
- Produces: `Monitor` — 마운트 즉시 + 10초마다 조회(`setInterval`, 언마운트 시 해제). 표시: 설비명, 현재 생산, 다음 생산 예정, `1,230 / 5,000`(천 단위 구분), 가동/비가동, 현재 SPM / 목표 SPM, 통신 상태(끊김일 때만 `통신 끊김`). `null` 값은 `-`. 조회 실패(네트워크·5xx)는 직전 값 유지.

- [ ] **Step 1: 실패하는 테스트**(fake timers) — `Renders_values_with_thousand_separators`, `Null_current_product_shows_dash_for_name_qty_target_and_running_shows_비가동`, `Null_next_shows_dash`, `Unregistered_name_shown_as_is`, `DOWN_shows_통신_끊김_with_last_values`, `OK_hides_통신_끊김`, `Before_first_reception_all_dash_and_통신_끊김`, `Refetches_every_10_seconds`(9.9초에 1회, 10초에 2회), `Failure_keeps_previous_values`, `Unmount_stops_polling`, `Value_updates_within_1_second_after_response`.
- [ ] **Step 2: 실행해 실패 확인** — FAIL.
- [ ] **Step 3: 구현**
- [ ] **Step 4: 통과 확인** — PASS.
- [ ] **Step 5: 커밋** — `git commit -m "monitor page"`

### Task 21: 코드 관리 화면 (WEB-008, SCR-03)

**Files:**
- Create: `src/MesWeb/src/pages/Codes.tsx`
- Test: `src/MesWeb/src/pages/Codes.test.tsx`

**Interfaces:**
- Consumes: Task 15의 API.
- Produces: 목록(종류·코드값·이름·품번), 등록 폼, 수정(이름·품번만; 종류·코드값은 읽기 전용), 삭제(`confirm` 확인 후). 코드값 0·중복은 서버 응답(400/409)에 따라 안내.

- [ ] **Step 1: 실패하는 테스트** — `Lists_codes`, `Create_without_name_allowed`, `Create_duplicate_409_shows_message`, `Create_code_zero_shows_message`, `Edit_disables_type_and_value_inputs`, `Delete_asks_confirmation_and_cancel_does_not_call_api`, `Delete_confirmed_calls_api_and_refreshes`.
- [ ] **Step 2: 실행해 실패 확인** — FAIL.
- [ ] **Step 3: 구현**
- [ ] **Step 4: 통과 확인** — PASS.
- [ ] **Step 5: 커밋** — `git commit -m "code management page"`

### Task 22: 생산 계획 화면 (PLC-006, WEB 계획 입력, SCR-04)

**Files:**
- Create: `src/MesWeb/src/pages/Plan.tsx`, `src/MesWeb/src/lib/planValidation.ts`
- Test: `src/MesWeb/src/lib/planValidation.test.ts`, `src/MesWeb/src/pages/Plan.test.tsx`

**Interfaces:**
- Produces: `validatePlan(rows: PlanRowInput[], knownProductCodes: number[]): { rowIndex: number; message: string }[]` — 서버 `PlanValidator`와 같은 규칙(행 ≤ 12, 시작 < 종료, 겹침 없음, 제품 코드는 알려진 값 또는 0, 목표수량 1~30,000, 24:00 시작은 00:00 취급 **[RF-1]**). `Plan` 페이지 — 진입 시 `GET /api/plan`으로 표 채움, 행 추가/삭제(최대 12행), 저장 전 `진행 중인 생산이 처음부터 다시 시작됩니다` 확인창, 성공 `저장되었습니다.`, 400이면 위반 행에 메시지, 503이면 실패 안내. 저장 버튼은 요청 중 비활성(중복 저장 방지).

- [ ] **Step 1: 실패하는 테스트** — `planValidation.test`: 서버 PlanValidator 테스트와 같은 경계 케이스(겹침, 시작≥종료, 코드 0 허용, 30,000/30,001, 13행, 24:00 시작). `Plan.test`: `Fills_table_from_api`, `Add_row_disabled_at_12`, `Invalid_row_blocks_save_and_shows_message_on_that_row`, `Confirm_cancel_does_not_call_put`, `Success_shows_저장되었습니다`, `Server_503_shows_failure_and_keeps_input`, `Save_button_disabled_while_request_in_flight`.
- [ ] **Step 2: 실행해 실패 확인** — FAIL.
- [ ] **Step 3: 구현**
- [ ] **Step 4: 통과 확인** — PASS.
- [ ] **Step 5: 커밋** — `git commit -m "production plan page"`

### Task 23: 설비 설정·수신 상태 화면 (WEB-010, 014, SCR-05, 06)

**Files:**
- Create: `src/MesWeb/src/pages/Settings.tsx`, `Status.tsx`
- Test: `src/MesWeb/src/pages/Settings.test.tsx`, `Status.test.tsx`

**Interfaces:**
- Consumes: `GET/PUT /api/settings`, `GET /api/equipment/latest`(`lastReceivedAt`, `commStatus`).
- Produces: `Settings` — 진입 시 DB 값 표시, 입력 범위 검사(N 1~1000, M·K 1~1440, 목표 SPM 1~60,000, 빈 값 거절) 후 저장, 성공 `저장되었습니다.`, 503 실패 안내. `Status` — 마지막 수신 시각(`yyyy-MM-dd HH:mm:ss`, 없으면 `-`)과 통신 상태(`정상`/`통신 끊김`).

- [ ] **Step 1: 실패하는 테스트** — `Settings`: `Fills_from_api`, `Empty_field_blocks_save`, `Boundary_values_accepted_and_out_of_range_rejected`(0, 1001 / 1441 / 60001), `Success_message`, `503_shows_failure`. `Status`: `Shows_last_received_time_formatted`, `Null_shows_dash`, `DOWN_shows_통신_끊김`.
- [ ] **Step 2: 실행해 실패 확인** — FAIL.
- [ ] **Step 3: 구현**
- [ ] **Step 4: 통과 확인** — PASS. `npm --prefix src/MesWeb test -- --run` 전체 통과.
- [ ] **Step 5: 커밋** — `git commit -m "settings and status pages"`

---

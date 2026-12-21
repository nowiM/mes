# MES PoC (가짜 PLC + 서버 + 웹) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 가짜 PLC(Modbus TCP 슬레이브)의 생산수량을 서버가 10초마다 폴링해 MariaDB에 저장하고, React 웹 화면에서 보고 관리자 페이지로 코드·생산 계획·설비 설정을 관리하는 MES PoC를 만든다.

**Architecture:** 세 프로그램 — ① `FakePlc`(C# 콘솔, 로직은 `FakePlc.Core` 라이브러리로 분리해 시계 주입으로 테스트), ② `MesServer`(ASP.NET Core 한 프로세스: 폴링 BackgroundService + REST API + 로그 전용 스레드), ③ `MesWeb`(React). 읽기 흐름은 PLC → 서버 → DB → API → 웹, 쓰기 흐름은 웹 → 서버 → PLC 먼저, 성공하면 DB. 서버는 `FakePlc.Core`의 레지스터 맵·`PlanCodec`을 참조해 공유한다(DRY).

**Tech Stack:** .NET 8, xUnit, NModbus(슬레이브·마스터), MySqlConnector + Dapper, MariaDB, React 18 + Vite + TypeScript + Vitest + React Testing Library.

**Spec:**
- `C:\workspace_c\mesSeerver\MES 요구사항 정의서_최종본.xlsx` (요구사항 ID: PLC-001~014, SVR-001~022, DB-001~009, WEB-001~015, COM-001~007)
- `C:\workspace_c\mesSeerver\MES 기능명세서.xlsx` (시트: 기능 목록 / 화면 명세 / API 명세 / 데이터 명세 / 로그 명세 / 동작 상세 / 결정·확인 사항)
- `v2~v7` 정의서는 이전 버전이므로 쓰지 않는다.

## Global Constraints

- 설비는 1대(설비 코드 1). 폴링 주기 **10초**, 연속 **10회** 실패 시 '통신 끊김', 이후 한 번 성공하면 정상. 서버 시작 직후 첫 수신 전도 '통신 끊김'.
- PLC 레지스터(홀딩, 16비트 0~65,535): 0 설비코드 / 1 현재 생산 제품(0=없음) / 2 다음 생산 예정(0=미지정) / 3 생산수량 / 4 가동여부(1/0) / 5 현재 SPM / 6 목표 SPM(읽기·쓰기) / 7 목표수량 / 100 계획 행 수(0~12) / 101~172 계획(행당 6칸: 시작 시, 시작 분, 종료 시, 종료 분, 제품 코드, 목표수량; 행 n 시작 주소 = 101+(n-1)×6) / 200 N / 201 M / 202 K.
- 서버가 PLC에 쓸 수 있는 것은 **생산 계획(100~172)과 설정값(6, 200~202)뿐**. 나머지 주소에는 절대 쓰지 않는다.
- 기본값: N=1, M=5, K=1, 목표 SPM=60. 입력 범위: N 1~1000, M·K 1~1440, 목표 SPM 1~60,000, 목표수량 1~30,000, 계획 최대 12행, 제품 코드 0=비생산 구간. 현재 SPM = N×60(비가동·대기 중 0).
- 기본 생산 계획: 09:00~12:00 코드1/5,000 · 12:00~13:00 점심(0) · 13:00~17:00 코드2/6,000 · 17:00~18:00 저녁(0) · 18:00~24:00 코드3/10,000 · 24:00~09:00 코드4/20,000.
- 기본 코드 데이터: 설비 1=1500T / 제품 1=NE FR DR INR(PN-0001) · 2=NE RR DR INR(PN-0002) · 3=QX FR DS INR(PN-0003) · 4=QX RR DS INR(PN-0004). 코드값 0은 예약값(테이블에 넣지 않고 등록 거절).
- 이름이 없거나 NULL인 코드는 `미등록(코드값)`. 현재/다음 제품 코드 0은 API에서 빈 값, 화면에서 `-`.
- 쓰기 순서: **PLC 먼저 → 성공하면 DB 저장**. PLC 쓰기 실패 시 DB 불변, 응답 503.
- 인증: 세션 쿠키(JWT 금지). 쿠키 `HttpOnly; SameSite=Strict`(HTTPS면 `Secure`), 세션 12시간 만료, 로그인 API 외 모든 API는 세션 없으면 401. PW는 평문 저장·비교(확정). 계정 생성 UI 없음.
- 로그: txt, `log/<yyyy-MM-dd>/` 아래 종류별 파일(수집기·API·클라이언트·프로세스), 줄 앞에 `[yyyy-MM-dd HH:mm:ss]`, 로그 전용 스레드 + 큐.
- 웹은 10초마다 `/api/equipment/latest` 조회, 응답 후 1초 이내 반영. 조회 실패 시 직전 값 유지.
- 폴링 실패는 DB에 쓰지 않고 로그만. 수신 이력은 매번 INSERT, `equipment_status`는 UPSERT.

## Review Focus

각 줄의 테스트는 해당 Task 안에 `[RF-n]`로 표시했다.

1. **[RF-1] 시작 시각이 24:00인 계획 행** (기본 계획의 `24:00~09:00`) — DB `start_hour`는 0~23이라 명세 내부가 충돌한다. 입력·PLC 레지스터의 `24:00` 시작은 `00:00`으로 정규화해 받아들이고 거절하지 않는다(Task 2, 16).
2. **[RF-2] N이 커서 목표수량을 한 번에 넘김**(N=1000, 남은 수량 300) — 넘친 만큼 이월하지 않고 수량 0으로 다음 행 전환, 레지스터 값이 65,535를 넘지 않음(Task 5).
3. **[RF-3] PLC가 꺼져 있거나 응답이 없을 때 폴링·저장** — 타임아웃으로 10초 주기가 밀리지 않고, 계획/설정 저장은 503이며 DB 불변(Task 12, 13, 16, 17).
4. **[RF-4] ID/PW·코드 이름에 SQL 특수문자·한글·공백** (`' OR 1=1 --`, `NE FR '`) — 파라미터 바인딩으로 안전하게 처리, 로그인 우회 불가(Task 10, 11).
5. **[RF-5] DB에서 세션 줄을 지운 직후·만료 직전/직후 요청** — 즉시 401, 만료 세션은 거부 후 삭제(Task 11).

## 의존 관계와 병렬 가능 구간

```
Task 1 ─ 2 ─ 3 ─ 4 ─ 5 ─ 6 ─ 7            (가짜 PLC: 순서대로)
Task 8 ─ 9 ─ 10 ─ 11 ─ 12 ─ 13            (서버 기반: 순서대로, 8 이후 PLC 쪽과 병렬 가능; 12는 Task 2·7 필요)
         13 ─ 14, 15, 16, 17 (API: 서로 독립, 병렬 가능) ─ 18
Task 19 ─ 20, 21, 22, 23 (화면: 19 이후 독립, 병렬 가능; API 계약만 필요)
Task 24 (전체 통합 확인, 마지막)
```

- 같은 파일을 건드리는 Task는 동시에 진행하지 않는다. 서버 Task 14~17은 각자 별도 엔드포인트 파일을 만들고 `Program.cs`의 등록 한 줄만 겹친다(`app.MapXxxEndpoints()` 호출 추가).

## File Structure

```
mesSeerver/
├─ MesPoc.sln
├─ db/schema.sql                         # 7개 테이블 DDL + 기본 데이터는 코드에서 삽입
├─ src/
│  ├─ FakePlc.Core/                      # 순수 로직(시계 주입, 네트워크 없음)
│  │  ├─ RegisterMap.cs  PlanRow.cs  PlanCodec.cs  DefaultPlan.cs
│  │  ├─ PlanCursor.cs   DutyCycleClock.cs  PlcEngine.cs
│  │  └─ PlcStore.cs                     # 계획·설정 JSON 파일 저장
│  ├─ FakePlc/                           # 콘솔 호스트: NModbus 슬레이브 + 1초 타이머
│  │  └─ Program.cs  ModbusHost.cs
│  ├─ MesServer/
│  │  ├─ Program.cs
│  │  ├─ Data/        Db.cs  DbInitializer.cs  CodeRepository.cs  ReadingRepository.cs
│  │  │               PlanRepository.cs  SettingRepository.cs  SessionRepository.cs  UserRepository.cs
│  │  ├─ Logging/     LogQueue.cs  MesLog.cs
│  │  ├─ Plc/         IPlcClient.cs  ModbusPlcClient.cs  PlcReading.cs
│  │  ├─ Polling/     CommState.cs  PollingWorker.cs  Resync.cs
│  │  ├─ Auth/        AuthService.cs  SessionMiddleware.cs  AuthEndpoints.cs
│  │  ├─ Services/    CodeNameResolver.cs  PlanValidator.cs  SettingValidator.cs
│  │  └─ Endpoints/   LatestEndpoints.cs  CodeEndpoints.cs  PlanEndpoints.cs  SettingEndpoints.cs
│  └─ MesWeb/
│     └─ src/ api/client.ts  App.tsx  pages/{Login,Monitor,Codes,Plan,Settings,Status}.tsx  components/NavBar.tsx
└─ tests/ FakePlc.Tests/  MesServer.Tests/  (웹 테스트는 src/MesWeb/src/**/*.test.tsx)
```

서버 통합 테스트는 환경변수 `MES_TEST_DB`(예: `Server=localhost;Database=mes_test;User=root;Password=...`)의 MariaDB를 쓴다. 각 테스트 클래스는 시작 시 `schema.sql`로 테이블을 비우고 다시 만든다. 값이 없으면 해당 테스트는 `Skip`된다.

---

## 파일 목차

| 파일 | 내용 |
|---|---|
| [01-fake-plc.md](01-fake-plc.md) | Task 1~7: 가짜 PLC |
| [02-server-core.md](02-server-core.md) | Task 8~13: DB·로그·코드·세션·Modbus 클라이언트·폴링 |
| [03-server-api.md](03-server-api.md) | Task 14~18: 최신 데이터·코드·계획·설정 API, 요청 로그 |
| [04-web.md](04-web.md) | Task 19~23: 로그인·모니터링·코드·계획·설정·수신 상태 화면 |
| [05-integration.md](05-integration.md) | Task 24: 연동 테스트·실행 문서 |
| [06-self-review.md](06-self-review.md) | 스펙 커버리지와 계획이 정한 것 |

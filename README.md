# MES PoC (가짜 PLC + 서버 + 웹)

가짜 PLC(Modbus TCP 슬레이브)의 생산수량을 서버가 10초마다 폴링해 MariaDB에 저장하고, React 웹 화면에서 보고 관리자 페이지로 코드·생산 계획·설비 설정을 관리한다.

```
FakePlc (502) <-Modbus TCP- MesServer (5080) <-HTTP /api- MesWeb (Vite 5173)
                                 |
                              MariaDB
```

## 준비물

- .NET 8 SDK
- Node.js 20
- MariaDB

## DB 준비

1. 빈 데이터베이스만 만든다. 테이블 7개(`db/schema.sql`)와 기본 데이터(코드·생산 계획·설비 설정)는 서버가 시작할 때 자동으로 만든다.

   ```sql
   CREATE DATABASE mes CHARACTER SET utf8mb4;
   ```

2. 로그인 계정은 화면에서 만들 수 없으므로 `admin_user`에 SQL로 직접 넣는다. 비밀번호는 평문으로 저장·비교한다(해시 절차 없음, PoC 확정 사항).

   ```sql
   INSERT INTO admin_user (user_id, password) VALUES ('<아이디>', '<비밀번호>');
   ```

   서버를 한 번 시작해 테이블이 생긴 뒤에 실행한다.

## 설정

`src/MesServer/appsettings.json`:

| 키 | 기본값 | 설명 |
|---|---|---|
| `ConnectionStrings:Mes` | `...Port=3307;...Password=CHANGE_ME` | MariaDB 연결 문자열. 기본값은 포트 3307을 쓴다. 자리표시자를 실제 값으로 바꾼다. |
| `Plc:Host` / `Plc:Port` | `127.0.0.1` / `502` | 가짜 PLC 주소 |
| `Plc:TimeoutMs` | `3000` | PLC 호출 제한 시간 |
| `Polling:Enabled` | `true` | 폴링 사용 여부 |
| `Polling:PeriodMs` | `10000` | 폴링 주기 (ms) |
| `Polling:ReadTimeoutMs` | `3000` | 읽기 제한 시간 (ms, 반드시 주기보다 짧아야 함) |

연결 문자열은 커밋된 `appsettings.json`을 고치지 말고 환경변수 `ConnectionStrings__Mes`로 설정하는 것을 권장한다.

```powershell
$env:ConnectionStrings__Mes = "Server=<호스트>;Port=<포트>;Database=mes;User=<사용자>;Password=<비밀번호>"
```

명령줄로도 덮어쓸 수 있다. 예: `dotnet run --project src/MesServer -- --Plc:Port=1502`

## 실행 순서

1. 가짜 PLC. 기본 포트 502는 관리자 권한이 필요할 수 있다. 그러면 다른 포트를 쓰고 서버의 `Plc:Port`도 같은 값으로 맞춘다.

   ```
   dotnet run --project src/FakePlc
   dotnet run --project src/FakePlc -- --port 1502     # 포트 변경 시
   ```

2. 서버 (포트 5080).

   ```
   dotnet run --project src/MesServer -- --urls http://localhost:5080
   dotnet run --project src/MesServer -- --urls http://localhost:5080 --Plc:Port=1502   # PLC를 1502로 띄운 경우
   ```

3. 웹.

   ```
   npm --prefix src/MesWeb install
   npm --prefix src/MesWeb run dev
   ```

   터미널에 나온 Vite 주소(보통 http://localhost:5173)를 브라우저로 열고 위에서 INSERT한 계정으로 로그인한다. `/api`는 `http://localhost:5080`으로 프록시된다(다른 서버면 `VITE_API_TARGET` 환경변수). 웹은 PoC라 Vite 개발 서버로만 실행한다(프로덕션 배포 구성 없음).

모니터링 화면의 3D 공장은 WebGL2로 그린다. 프레스가 아래부터 파랗게 차오른 높이가 생산 달성률(생산수량/목표수량)이고, 슬라이드는 현재 SPM 속도로 움직인다(72 SPM 초과는 72로 표시). WebGL2를 쓸 수 없는 PC에서는 3D 없이 데이터 박스만 나온다. 테마와 사이드바 상태는 브라우저에 저장된다.

## 포트와 로그

| 프로그램 | 포트 |
|---|---|
| FakePlc | 502 (`--port`로 변경) |
| MesServer | 5080 |
| MesWeb (Vite dev) | 5173 |

- 서버 로그: 서버 프로젝트 폴더(`src/MesServer`) 아래 `log/<yyyy-MM-dd>/` 에 종류별 txt 파일(`collector.txt`, `api.txt`, `client.txt`, `process.txt`). 각 줄은 `[yyyy-MM-dd HH:mm:ss]`로 시작한다.
- 가짜 PLC는 실행 폴더의 `plc-data/`에 계획·설정을 저장한다.

## 테스트

```
MES_TEST_DB="Server=...;Database=mes_test;User=...;Password=<비밀번호>" dotnet test MesPoc.sln
npm --prefix src/MesWeb test -- --run
```

PowerShell:

```powershell
$env:MES_TEST_DB = "Server=...;Database=mes_test;User=...;Password=<비밀번호>"; dotnet test MesPoc.sln
```

`MES_TEST_DB`는 테스트 전용 DB(테이블을 지우고 다시 만든다)를 가리켜야 한다. 값이 없으면 DB 테스트는 건너뛴다. 연동 테스트(`EndToEndTests`)는 로컬 포트 15021을 쓴다.

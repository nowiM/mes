using System.Net;
using System.Net.Sockets;
using FakePlc.Core;
using NModbus;

namespace FakePlc;

/// <summary>
/// NModbus TCP 슬레이브(unit id 1). 1초마다 엔진을 진행시키고 스냅샷을 레지스터 0~7에 반영한다.
/// 쓰기: ① 주소 100을 포함하면 계획 적용·저장, ② 6·200~202는 설정 적용·저장, ③ 그 밖의 주소는 무시.
/// 레지스터 접근과 엔진 호출은 하나의 잠금으로 직렬화한다.
/// </summary>
public sealed class ModbusHost : IDisposable
{
    private const byte UnitId = 1;
    private const ushort PlanEnd = Reg.PlanCount + PlanCodec.BlockLength - 1; // 172

    private readonly object _sync = new();
    private readonly ushort[] _regs = new ushort[ushort.MaxValue + 1];
    private readonly PlcEngine _engine;
    private readonly PlcStore _store;
    private readonly int _port;
    private readonly TimeSpan _tickInterval;
    private readonly CancellationTokenSource _cts = new();

    private TcpListener? _listener;
    private IModbusSlaveNetwork? _network;
    private Task? _listenTask;
    private Timer? _timer;

    /// <param name="clock">엔진과 같은 시계(엔진이 시각을 읽는다).</param>
    /// <param name="tickInterval">틱 주기, 기본 1초. <see cref="Timeout.InfiniteTimeSpan"/>이면 타이머 없음(테스트는 <see cref="TickOnce"/>).</param>
    public ModbusHost(PlcEngine engine, PlcStore store, IClock clock, int port, TimeSpan? tickInterval = null)
    {
        _ = clock;
        _engine = engine;
        _store = store;
        _port = port;
        _tickInterval = tickInterval ?? TimeSpan.FromSeconds(1);
        lock (_sync)
        {
            MirrorPlan();
            MirrorSettings();
            MirrorSnapshot();
        }
    }

    public void Start()
    {
        var factory = new ModbusFactory();
        _listener = new TcpListener(IPAddress.Any, _port);
        _listener.Start();
        _network = factory.CreateSlaveNetwork(_listener);
        _network.AddSlave(factory.CreateSlave(UnitId, new DataStore(this)));
        _listenTask = _network.ListenAsync(_cts.Token);

        if (_tickInterval != Timeout.InfiniteTimeSpan)
            _timer = new Timer(_ => SafeTick(), null, _tickInterval, _tickInterval);
    }

    /// <summary>엔진 1초 진행 후 스냅샷을 레지스터 0~7에 반영.</summary>
    public void TickOnce()
    {
        lock (_sync)
        {
            _engine.Tick();
            MirrorSnapshot();
        }
    }

    /// <summary>타이머 콜백: 틱 실패가 프로세스를 죽이지 않도록 잡아서 콘솔에 남긴다.</summary>
    private void SafeTick()
    {
        try { TickOnce(); }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] tick failed: {ex.Message}");
        }
    }

    public void Dispose()
    {
        _timer?.Dispose();
        _cts.Cancel();
        _listener?.Stop();
        _network?.Dispose();
        try { _listenTask?.Wait(TimeSpan.FromSeconds(2)); }
        catch (AggregateException) { } // 리스너 중지로 끝난 수락 루프
        _cts.Dispose();
    }

    private ushort[] Read(ushort start, ushort count)
    {
        lock (_sync)
        {
            var result = new ushort[count];
            Array.Copy(_regs, start, result, 0, count);
            return result;
        }
    }

    private void Write(ushort start, ushort[] points)
    {
        lock (_sync)
        {
            bool plan = false, settings = false;
            for (int i = 0; i < points.Length; i++)
            {
                int addr = start + i;
                if (addr >= Reg.PlanCount && addr <= PlanEnd)
                {
                    _regs[addr] = points[i];
                    if (addr == Reg.PlanCount) plan = true;
                }
                else if (addr == Reg.TargetSpm || (addr >= Reg.N && addr <= Reg.K))
                {
                    _regs[addr] = points[i];
                    settings = true;
                }
                // ③ 0~5, 7 및 그 밖의 주소: 저장하지 않음(값 유지)
            }

            var newSettings = new PlcSettings(_regs[Reg.N], _regs[Reg.M], _regs[Reg.K], _regs[Reg.TargetSpm]);
            if (settings && !IsValid(newSettings))
            {
                // 범위 밖 설정은 적용하지 않고 레지스터를 엔진 값으로 되돌린 뒤 예외 응답(03).
                RestoreFromEngine();
                throw new InvalidModbusRequestException(SlaveExceptionCodes.IllegalDataValue);
            }

            try
            {
                if (plan)
                {
                    var block = new ushort[PlanCodec.BlockLength];
                    Array.Copy(_regs, Reg.PlanCount, block, 0, block.Length);
                    var rows = PlanCodec.Decode(block);
                    _store.SavePlan(rows); // 저장 먼저: 저장 실패 시 엔진은 이전 상태 그대로
                    _engine.ApplyPlan(rows);
                    MirrorPlan();
                }

                if (settings)
                {
                    _store.SaveSettings(newSettings);
                    _engine.ApplySettings(newSettings);
                    MirrorSettings();
                }

                if (plan || settings) MirrorSnapshot();
            }
            catch (Exception ex)
            {
                // 적용·저장 실패(예: 파일 IO): 레지스터가 엔진과 어긋나지 않게 되돌리고 예외 응답(04).
                RestoreFromEngine();
                Console.Error.WriteLine($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] write {start}+{points.Length} failed: {ex.Message}");
                throw new InvalidModbusRequestException(SlaveExceptionCodes.SlaveDeviceFailure, ex);
            }
        }
    }

    /// <summary>Global Constraints 입력 범위: N 1~1000, M·K 1~1440, 목표 SPM 1~60,000.</summary>
    private static bool IsValid(PlcSettings s) =>
        s.N is >= 1 and <= 1000 &&
        s.M is >= 1 and <= 1440 &&
        s.K is >= 1 and <= 1440 &&
        s.TargetSpm is >= 1 and <= 60000;

    private void RestoreFromEngine()
    {
        MirrorPlan();
        MirrorSettings();
        MirrorSnapshot();
    }

    private void MirrorPlan() =>
        PlanCodec.Encode(_engine.Plan).CopyTo(_regs, Reg.PlanCount);

    private void MirrorSettings()
    {
        var s = _engine.Settings;
        _regs[Reg.TargetSpm] = s.TargetSpm;
        _regs[Reg.N] = s.N;
        _regs[Reg.M] = s.M;
        _regs[Reg.K] = s.K;
    }

    private void MirrorSnapshot()
    {
        var s = _engine.Snapshot;
        _regs[Reg.Equipment] = s.Equipment;
        _regs[Reg.CurrentProduct] = s.CurrentProduct;
        _regs[Reg.NextProduct] = s.NextProduct;
        _regs[Reg.Qty] = s.Qty;
        _regs[Reg.Running] = s.Running;
        _regs[Reg.CurrentSpm] = s.CurrentSpm;
        _regs[Reg.TargetSpm] = s.TargetSpm;
        _regs[Reg.TargetQty] = s.TargetQty;
    }

    private sealed class DataStore : ISlaveDataStore
    {
        public DataStore(ModbusHost host) => HoldingRegisters = new HoldingRegisterSource(host);

        public IPointSource<bool> CoilDiscretes { get; } = new UnusedSource<bool>();
        public IPointSource<bool> CoilInputs { get; } = new UnusedSource<bool>();
        public IPointSource<ushort> HoldingRegisters { get; }
        public IPointSource<ushort> InputRegisters { get; } = new UnusedSource<ushort>();
    }

    private sealed class HoldingRegisterSource : IPointSource<ushort>
    {
        private readonly ModbusHost _host;
        public HoldingRegisterSource(ModbusHost host) => _host = host;
        public ushort[] ReadPoints(ushort startAddress, ushort numberOfPoints) => _host.Read(startAddress, numberOfPoints);
        public void WritePoints(ushort startAddress, ushort[] points) => _host.Write(startAddress, points);
    }

    /// <summary>코일·입력 레지스터는 쓰지 않는다: 읽으면 0, 쓰기는 무시.</summary>
    private sealed class UnusedSource<T> : IPointSource<T>
    {
        public T[] ReadPoints(ushort startAddress, ushort numberOfPoints) => new T[numberOfPoints];
        public void WritePoints(ushort startAddress, T[] points) { }
    }
}

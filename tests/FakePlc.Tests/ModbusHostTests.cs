using System.Net.Sockets;
using FakePlc;
using FakePlc.Core;
using NModbus;

namespace FakePlc.Tests;

public class ModbusHostTests : IDisposable
{
    private const int Port = 15020;
    private const byte Unit = 1;

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "fakeplc-host-" + Guid.NewGuid().ToString("N"));
    private readonly FakeClock _clock = FakeClock.At(10, 0);
    private readonly List<IDisposable> _disposables = new();

    private ModbusHost StartHost()
    {
        var store = new PlcStore(_dir);
        var engine = new PlcEngine(_clock, store.LoadPlan(), store.LoadSettings());
        // 테스트는 타이머 대신 TickOnce 로 결정적으로 진행한다.
        var host = new ModbusHost(engine, store, _clock, Port, Timeout.InfiniteTimeSpan);
        host.Start();
        _disposables.Add(host);
        return host;
    }

    private IModbusMaster Connect()
    {
        var client = new TcpClient("127.0.0.1", Port);
        var master = new ModbusFactory().CreateMaster(client);
        master.Transport.ReadTimeout = 2000;
        _disposables.Add(client);
        _disposables.Add(master);
        return master;
    }

    private void CloseAll()
    {
        // 마스터(클라이언트)를 먼저 닫고 호스트를 닫는다.
        for (int i = _disposables.Count - 1; i >= 0; i--) _disposables[i].Dispose();
        _disposables.Clear();
    }

    public void Dispose()
    {
        CloseAll();
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    [Fact]
    public void Read_0_to_7_returns_snapshot_values()
    {
        StartHost();
        var master = Connect();

        var regs = master.ReadHoldingRegisters(Unit, 0, 8);

        Assert.Equal(new ushort[] { 1, 1, 2, 0, 1, 60, 60, 5000 }, regs);
    }

    [Fact]
    public void FC16_write_plan_replaces_plan_and_restarts()
    {
        var host = StartHost();
        var master = Connect();
        host.TickOnce(); // 수량 1 → 계획 교체 후 0 으로 돌아가는지 본다
        Assert.Equal(1, master.ReadHoldingRegisters(Unit, Reg.Qty, 1)[0]);

        var plan = new[]
        {
            new PlanRow(0, 9 * 60, 4, 100),
            new PlanRow(9 * 60, 11 * 60, 3, 200),
            new PlanRow(11 * 60, 1440, 2, 300),
        };
        master.WriteMultipleRegisters(Unit, Reg.PlanCount, PlanCodec.Encode(plan));

        var regs = master.ReadHoldingRegisters(Unit, 0, 8);
        Assert.Equal(3, regs[Reg.CurrentProduct]);
        Assert.Equal(2, regs[Reg.NextProduct]);
        Assert.Equal(0, regs[Reg.Qty]);
        Assert.Equal(200, regs[Reg.TargetQty]);
        Assert.Equal(plan, new PlcStore(_dir).LoadPlan());
        Assert.True(File.Exists(Path.Combine(_dir, "plan.json")));
    }

    [Fact]
    public void Write_settings_registers_applies_and_persists()
    {
        var host = StartHost();
        var master = Connect();

        master.WriteSingleRegister(Unit, Reg.N, 2);
        host.TickOnce();

        Assert.Equal(120, master.ReadHoldingRegisters(Unit, Reg.CurrentSpm, 1)[0]);
        Assert.Equal(2, master.ReadHoldingRegisters(Unit, Reg.N, 1)[0]);
        Assert.Equal(new PlcSettings(2, 5, 1, 60), new PlcStore(_dir).LoadSettings());
    }

    [Fact]
    public void Write_to_read_only_registers_is_ignored()
    {
        StartHost();
        var master = Connect();

        master.WriteSingleRegister(Unit, Reg.Qty, 999);

        Assert.Equal(0, master.ReadHoldingRegisters(Unit, Reg.Qty, 1)[0]);
    }

    [Fact]
    public void Invalid_settings_write_is_rejected_and_registers_keep_previous_values()
    {
        var host = StartHost();
        var master = Connect();
        master.WriteSingleRegister(Unit, Reg.N, 2); // 유효한 설정 → settings.json 생성
        var settingsPath = Path.Combine(_dir, "settings.json");
        var savedBefore = File.ReadAllText(settingsPath);

        Assert.Throws<SlaveException>(() => master.WriteMultipleRegisters(Unit, Reg.M, new ushort[] { 0, 0 }));
        Assert.Throws<SlaveException>(() => master.WriteSingleRegister(Unit, Reg.N, 0));
        Assert.Throws<SlaveException>(() => master.WriteSingleRegister(Unit, Reg.TargetSpm, 60001));

        Assert.Equal(new ushort[] { 2, 5, 1 }, master.ReadHoldingRegisters(Unit, Reg.N, 3));
        Assert.Equal(60, master.ReadHoldingRegisters(Unit, Reg.TargetSpm, 1)[0]);
        Assert.Equal(savedBefore, File.ReadAllText(settingsPath));
        host.TickOnce(); // 0 나누기 없이 진행
        Assert.Equal(120, master.ReadHoldingRegisters(Unit, Reg.CurrentSpm, 1)[0]);
    }

    [Fact]
    public void Plan_write_that_fails_to_save_is_rejected_and_registers_match_engine()
    {
        StartHost();
        var master = Connect();
        Directory.CreateDirectory(Path.Combine(_dir, "plan.json")); // 파일 자리에 폴더 → 저장 실패
        var plan = new[] { new PlanRow(0, 1440, 3, 700) };

        Assert.Throws<SlaveException>(() => master.WriteMultipleRegisters(Unit, Reg.PlanCount, PlanCodec.Encode(plan)));

        Assert.Equal(PlanCodec.Encode(DefaultPlan.Rows), master.ReadHoldingRegisters(Unit, Reg.PlanCount, PlanCodec.BlockLength));
        Assert.Equal(new ushort[] { 1, 1, 2, 0, 1, 60, 60, 5000 }, master.ReadHoldingRegisters(Unit, 0, 8));
    }

    [Fact]
    public void Restart_loads_saved_plan_and_settings()
    {
        StartHost();
        var master = Connect();
        var plan = new[]
        {
            new PlanRow(0, 600, 0, 0),
            new PlanRow(600, 1440, 3, 700),
        };
        master.WriteMultipleRegisters(Unit, Reg.PlanCount, PlanCodec.Encode(plan));
        master.WriteSingleRegister(Unit, Reg.TargetSpm, 90);
        master.WriteMultipleRegisters(Unit, Reg.N, new ushort[] { 3, 7, 2 });
        CloseAll();

        StartHost();
        master = Connect();

        Assert.Equal(PlanCodec.Encode(plan), master.ReadHoldingRegisters(Unit, Reg.PlanCount, PlanCodec.BlockLength));
        Assert.Equal(new ushort[] { 3, 7, 2 }, master.ReadHoldingRegisters(Unit, Reg.N, 3));
        Assert.Equal(new ushort[] { 1, 3, 3, 0, 1, 180, 90, 700 }, master.ReadHoldingRegisters(Unit, 0, 8));
    }
}

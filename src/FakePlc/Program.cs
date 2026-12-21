using FakePlc;
using FakePlc.Core;

int port = 502;
int i = Array.IndexOf(args, "--port");
if (i >= 0 && i + 1 < args.Length && int.TryParse(args[i + 1], out var p)) port = p;

var store = new PlcStore("plc-data");
var clock = new SystemClock();
var engine = new PlcEngine(clock, store.LoadPlan(), store.LoadSettings());

using var host = new ModbusHost(engine, store, clock, port);
host.Start();
Console.WriteLine($"Fake PLC: Modbus TCP slave (unit 1) listening on port {port}. Press Enter to stop.");
Console.ReadLine();

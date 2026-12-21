namespace MesServer.Plc;

/// <summary>PLC 홀딩 레지스터 0~7 한 번 읽은 값. Running = 레지스터 4 != 0.</summary>
public record PlcReading(
    ushort Equipment,
    ushort CurrentProduct,
    ushort NextProduct,
    ushort Qty,
    bool Running,
    ushort CurrentSpm,
    ushort TargetSpm,
    ushort TargetQty);

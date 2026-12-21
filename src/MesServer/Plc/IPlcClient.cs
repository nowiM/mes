using FakePlc.Core;

namespace MesServer.Plc;

/// <summary>
/// 서버가 PLC와 주고받는 유일한 통로. 쓰기는 생산 계획(100~172)과 설정값(6, 200~202)뿐이다.
/// 실패는 <see cref="PlcCommException"/>. 호출자 토큰이 취소되면 <see cref="OperationCanceledException"/>.
/// </summary>
public interface IPlcClient
{
    Task<PlcReading> ReadAsync(CancellationToken ct);
    Task WritePlanAsync(IReadOnlyList<PlanRow> rows, CancellationToken ct);
    Task WriteSettingsAsync(PlcSettings s, CancellationToken ct);
}

public enum PlcCommFailure
{
    /// <summary>TCP 연결 실패(꺼짐·거부·주소 오류).</summary>
    ConnectFailure,
    /// <summary>제한 시간 안에 연결 또는 응답이 끝나지 않음.</summary>
    Timeout,
    /// <summary>예외 응답(Modbus exception)·잘못된 응답·연결 끊김.</summary>
    ResponseError,
}

/// <summary>PLC 통신 실패. <see cref="Reason"/>은 로그에 그대로 쓸 수 있는 문장.</summary>
public sealed class PlcCommException : Exception
{
    public PlcCommException(string reason) : this(PlcCommFailure.ResponseError, reason) { }

    public PlcCommException(PlcCommFailure kind, string reason, Exception? inner = null)
        : base(reason, inner)
    {
        Kind = kind;
        Reason = reason;
    }

    public PlcCommFailure Kind { get; }
    public string Reason { get; }
}

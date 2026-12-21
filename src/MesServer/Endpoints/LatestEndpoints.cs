using MesServer.Data;
using MesServer.Polling;
using MesServer.Services;

namespace MesServer.Endpoints;

public static class LatestEndpoints
{
    private const ushort EquipmentCode = 1;

    public static void MapLatestEndpoints(this WebApplication app)
    {
        app.MapGet("/api/equipment/latest", async (CommState state, CodeNameResolver names, ReadingRepository readings) =>
        {
            var snap = state.Snapshot(); // 한 번의 잠금으로 읽은 일관된 값
            var r = snap.LastReading;
            var receivedAt = snap.LastReceivedAt ?? await readings.GetLastReceivedAtAsync(EquipmentCode);
            var lastReceivedAt = receivedAt?.ToString("yyyy-MM-ddTHH:mm:ss");
            var commStatus = snap.IsDown ? "DOWN" : "OK";

            if (r is null)
                return Results.Ok(new
                {
                    equipmentName = (string?)null, currentProductName = (string?)null, nextProductName = (string?)null,
                    productionQty = (int?)null, targetQty = (int?)null, running = (bool?)null,
                    currentSpm = (int?)null, targetSpm = (int?)null, commStatus, lastReceivedAt,
                });

            var noCurrent = r.CurrentProduct == 0;
            return Results.Ok(new
            {
                equipmentName = await names.ResolveAsync("EQUIPMENT", r.Equipment),
                currentProductName = await names.ResolveAsync("PRODUCT", r.CurrentProduct),
                nextProductName = await names.ResolveAsync("PRODUCT", r.NextProduct),
                productionQty = noCurrent ? (int?)null : r.Qty,
                targetQty = noCurrent ? (int?)null : r.TargetQty,
                running = (bool?)(!noCurrent && r.Running),
                currentSpm = (int?)r.CurrentSpm,
                targetSpm = (int?)r.TargetSpm,
                commStatus,
                lastReceivedAt,
            });
        }).WithName("GetLatest");
    }
}

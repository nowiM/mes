using System.Text.Json;

namespace FakePlc.Core;

/// <summary>생산 계획·설정값을 JSON 파일로 저장/복원한다. 파일이 없거나 깨졌으면 기본값.</summary>
public class PlcStore
{
    private readonly string _directory;

    public PlcStore(string directory)
    {
        _directory = directory;
        Directory.CreateDirectory(_directory);
    }

    private string PlanPath => Path.Combine(_directory, "plan.json");
    private string SettingsPath => Path.Combine(_directory, "settings.json");

    public IReadOnlyList<PlanRow> LoadPlan() =>
        TryLoad<List<PlanRow>>(PlanPath, "StartMin", "EndMin", "ProductCode", "TargetQty") is { } rows ? rows : DefaultPlan.Rows;

    public void SavePlan(IReadOnlyList<PlanRow> rows) => Save(PlanPath, rows);

    public PlcSettings LoadSettings() =>
        TryLoad<PlcSettings>(SettingsPath, "N", "M", "K", "TargetSpm") ?? PlcSettings.Default;

    public void SaveSettings(PlcSettings settings) => Save(SettingsPath, settings);

    private static T? TryLoad<T>(string path, params string[] required) where T : class
    {
        try
        {
            if (!File.Exists(path)) return null;
            var json = File.ReadAllText(path);
            using (var doc = JsonDocument.Parse(json))
            {
                // 모양 검증: 필수 속성이 없으면 깨진 파일로 본다 (record 는 누락 값을 0 으로 채우므로).
                var root = doc.RootElement;
                var items = root.ValueKind == JsonValueKind.Array ? root.EnumerateArray().ToArray() : new[] { root };
                foreach (var item in items)
                {
                    if (item.ValueKind != JsonValueKind.Object) return null;
                    foreach (var name in required)
                        if (!item.TryGetProperty(name, out _)) return null;
                }
            }
            return JsonSerializer.Deserialize<T>(json);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private void Save<T>(string path, T value)
    {
        Directory.CreateDirectory(_directory);
        File.WriteAllText(path, JsonSerializer.Serialize(value));
    }
}

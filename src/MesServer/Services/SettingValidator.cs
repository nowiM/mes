namespace MesServer.Services;

public static class SettingValidator
{
    public static IReadOnlyList<string> Validate(int? n, int? m, int? k, int? targetSpm)
    {
        var errors = new List<string>();
        Check(errors, "N", n, 1000);
        Check(errors, "M", m, 1440);
        Check(errors, "K", k, 1440);
        Check(errors, "목표 SPM", targetSpm, 60000);
        return errors;
    }

    private static void Check(List<string> errors, string name, int? value, int max)
    {
        if (value is null) errors.Add($"{name}을(를) 입력하세요");
        else if (value < 1 || value > max) errors.Add($"{name}은(는) 1~{max} 범위여야 합니다");
    }
}

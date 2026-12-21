using MesServer.Services;

namespace MesServer.Tests.Services;

public class SettingValidatorTests
{
    [Fact]
    public void Defaults_are_valid() => Assert.Empty(SettingValidator.Validate(1, 5, 1, 60));

    [Theory]
    [InlineData(1, true)] [InlineData(1000, true)] [InlineData(0, false)] [InlineData(1001, false)]
    public void N_boundaries(int n, bool ok) =>
        Assert.Equal(ok, SettingValidator.Validate(n, 5, 1, 60).Count == 0);

    [Theory]
    [InlineData(1, true)] [InlineData(1440, true)] [InlineData(0, false)] [InlineData(1441, false)]
    public void M_boundaries(int m, bool ok) =>
        Assert.Equal(ok, SettingValidator.Validate(1, m, 1, 60).Count == 0);

    [Theory]
    [InlineData(1, true)] [InlineData(1440, true)] [InlineData(0, false)] [InlineData(1441, false)]
    public void K_boundaries(int k, bool ok) =>
        Assert.Equal(ok, SettingValidator.Validate(1, 5, k, 60).Count == 0);

    [Theory]
    [InlineData(1, true)] [InlineData(60000, true)] [InlineData(0, false)] [InlineData(60001, false)]
    public void Spm_boundaries(int spm, bool ok) =>
        Assert.Equal(ok, SettingValidator.Validate(1, 5, 1, spm).Count == 0);

    [Fact]
    public void Null_each_rejected()
    {
        Assert.NotEmpty(SettingValidator.Validate(null, 5, 1, 60));
        Assert.NotEmpty(SettingValidator.Validate(1, null, 1, 60));
        Assert.NotEmpty(SettingValidator.Validate(1, 5, null, 60));
        Assert.NotEmpty(SettingValidator.Validate(1, 5, 1, null));
    }

    [Fact]
    public void All_violations_collected() =>
        Assert.Equal(4, SettingValidator.Validate(0, 0, 0, 0).Count);
}

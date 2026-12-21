using MesServer.Data;
using MesServer.Services;

namespace MesServer.Tests.Services;

[Collection("Db")]
public class CodeNameResolverTests
{
    static async Task<(CodeRepository Repo, CodeNameResolver Resolver)> SetupAsync()
    {
        var db = await TestDb.ResetAsync();
        await new DbInitializer(db).InitializeAsync();
        var repo = new CodeRepository(db);
        return (repo, new CodeNameResolver(repo));
    }

    [DbFact]
    public async Task Resolve_zero_returns_null()
    {
        var (_, r) = await SetupAsync();
        Assert.Null(await r.ResolveAsync("PRODUCT", 0));
    }

    [DbFact]
    public async Task Resolve_unknown_returns_미등록_7()
    {
        var (_, r) = await SetupAsync();
        Assert.Equal("미등록(7)", await r.ResolveAsync("PRODUCT", 7));
    }

    [DbFact]
    public async Task Resolve_null_or_blank_name_returns_미등록()
    {
        var (repo, r) = await SetupAsync();
        await repo.InsertAsync(new CodeItem("PRODUCT", 5, null, null));
        await repo.InsertAsync(new CodeItem("PRODUCT", 6, "", null));
        await repo.InsertAsync(new CodeItem("PRODUCT", 7, "   ", null));
        Assert.Equal("미등록(5)", await r.ResolveAsync("PRODUCT", 5));
        Assert.Equal("미등록(6)", await r.ResolveAsync("PRODUCT", 6));
        Assert.Equal("미등록(7)", await r.ResolveAsync("PRODUCT", 7));
    }

    [DbFact]
    public async Task Resolve_known_returns_name()
    {
        var (_, r) = await SetupAsync();
        Assert.Equal("NE FR DR INR", await r.ResolveAsync("PRODUCT", 1));
        Assert.Equal("1500T", await r.ResolveAsync("EQUIPMENT", 1));
    }
}

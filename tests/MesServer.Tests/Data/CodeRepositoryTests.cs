using Dapper;
using MesServer.Data;

namespace MesServer.Tests.Data;

[Collection("Db")]
public class CodeRepositoryTests
{
    static async Task<(Db Db, CodeRepository Repo)> SetupAsync()
    {
        var db = await TestDb.ResetAsync();
        await new DbInitializer(db).InitializeAsync();
        return (db, new CodeRepository(db));
    }

    [DbFact]
    public async Task Insert_duplicate_returns_false()
    {
        var (_, repo) = await SetupAsync();
        Assert.True(await repo.InsertAsync(new CodeItem("PRODUCT", 9, "A", "PN-9")));
        Assert.False(await repo.InsertAsync(new CodeItem("PRODUCT", 9, "B", "PN-X")));
        var item = Assert.Single(await repo.ListAsync("PRODUCT"), c => c.CodeValue == 9);
        Assert.Equal("A", item.Name);
    }

    [DbFact]
    public async Task Update_changes_name_and_partno_only()
    {
        var (_, repo) = await SetupAsync();
        Assert.True(await repo.UpdateAsync(new CodeItem("PRODUCT", 1, "New", "PN-NEW")));
        var all = await repo.ListAsync(null);
        Assert.Equal(new CodeItem("PRODUCT", 1, "New", "PN-NEW"), all.Single(c => c.CodeType == "PRODUCT" && c.CodeValue == 1));
        Assert.Equal("NE RR DR INR", all.Single(c => c.CodeType == "PRODUCT" && c.CodeValue == 2).Name);
        Assert.Equal("1500T", all.Single(c => c.CodeType == "EQUIPMENT").Name);
        Assert.False(await repo.UpdateAsync(new CodeItem("PRODUCT", 99, "x", null)));
    }

    [DbFact]
    public async Task Delete_removes_row()
    {
        var (_, repo) = await SetupAsync();
        Assert.True(await repo.DeleteAsync("PRODUCT", 4));
        Assert.DoesNotContain(await repo.ListAsync("PRODUCT"), c => c.CodeValue == 4);
        Assert.False(await repo.DeleteAsync("PRODUCT", 4));
    }

    [DbFact]
    public async Task List_filters_by_type()
    {
        var (_, repo) = await SetupAsync();
        var products = await repo.ListAsync("PRODUCT");
        Assert.Equal(4, products.Count);
        Assert.All(products, c => Assert.Equal("PRODUCT", c.CodeType));
        Assert.Equal(new ushort[] { 1, 2, 3, 4 }, products.Select(c => c.CodeValue).ToArray());
        Assert.Single(await repo.ListAsync("EQUIPMENT"));
        Assert.Equal(5, (await repo.ListAsync(null)).Count);
    }

    [DbFact]
    public async Task Insert_with_null_name_allowed()
    {
        var (_, repo) = await SetupAsync();
        Assert.True(await repo.InsertAsync(new CodeItem("PRODUCT", 7, null, null)));
        var item = (await repo.ListAsync("PRODUCT")).Single(c => c.CodeValue == 7);
        Assert.Null(item.Name);
        Assert.Null(item.PartNo);
    }

    [DbFact]
    public async Task Name_with_sql_special_chars_is_stored_verbatim()
    {
        var (_, repo) = await SetupAsync();
        const string name = "NE FR ' OR 1=1 --";
        Assert.True(await repo.InsertAsync(new CodeItem("PRODUCT", 8, name, "PN '; DROP TABLE code_master; --")));
        var all = await repo.ListAsync(null);
        Assert.Equal(6, all.Count);
        var item = all.Single(c => c.CodeValue == 8 && c.CodeType == "PRODUCT");
        Assert.Equal(name, item.Name);
        Assert.Equal("PN '; DROP TABLE code_master; --", item.PartNo);
        Assert.Equal("NE FR DR INR", all.Single(c => c.CodeType == "PRODUCT" && c.CodeValue == 1).Name);
    }
}

using MesServer.Data;

namespace MesServer.Services;

public class CodeNameResolver
{
    private readonly CodeRepository _repo;

    public CodeNameResolver(CodeRepository repo) => _repo = repo;

    /// <summary>Code 0 -> null; missing/blank name -> "미등록(code)"; otherwise the name.</summary>
    public async Task<string?> ResolveAsync(string type, ushort code)
    {
        if (code == 0) return null;
        var item = (await _repo.ListAsync(type)).FirstOrDefault(c => c.CodeValue == code);
        return string.IsNullOrWhiteSpace(item?.Name) ? $"미등록({code})" : item.Name;
    }
}

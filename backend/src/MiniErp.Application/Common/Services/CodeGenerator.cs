namespace MiniErp.Application.Common.Services;

/// <summary>Sinh số chứng từ dạng {prefix}{yyMM}-{0001}, tính cả chứng từ đã thêm trong DbContext nhưng chưa lưu.</summary>
public static class CodeGenerator
{
    public static async Task<string> NextAsync(IQueryable<string> codes, IEnumerable<string> pending, string prefix, CancellationToken ct, int width = 4)
    {
        var last = await codes.Where(c => c.StartsWith(prefix)).OrderByDescending(c => c).FirstOrDefaultAsync(ct);
        var max = Parse(last, prefix);
        foreach (var p in pending.Where(c => c != null && c.StartsWith(prefix))) max = Math.Max(max, Parse(p, prefix));
        return prefix + (max + 1).ToString(new string('0', width));
    }

    private static int Parse(string? code, string prefix) =>
        code != null && int.TryParse(code[prefix.Length..], out var n) ? n : 0;
}

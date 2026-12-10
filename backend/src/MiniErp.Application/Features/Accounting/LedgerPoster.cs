using MiniErp.Application.Common.Services;

namespace MiniErp.Application.Features.Accounting;

/// <summary>
/// Ghi bút toán tự động cho chứng từ nghiệp vụ. Luôn gọi bên trong cùng transaction với chứng từ,
/// nên chứng từ và sổ cái không bao giờ lệch nhau. Kỳ đã khoá sổ thì không ghi / không bỏ ghi được.
/// </summary>
public class LedgerPoster(IAppDbContext db)
{
    public async Task EnsureOpenAsync(DateTime date, CancellationToken ct)
    {
        if (await db.AccountingPeriods.AnyAsync(p => p.Year == date.Year && p.Month == date.Month, ct))
            throw new DomainException($"Kỳ {date:MM/yyyy} đã khoá sổ, không ghi hoặc huỷ chứng từ trong kỳ này được.");
    }

    /// <summary>Ghi 1 bút toán; bỏ qua nếu mọi số tiền bằng 0 (ví dụ xuất hàng chưa có giá vốn).</summary>
    public async Task<JournalEntry?> PostAsync(DateTime date, JournalSource source, string? sourceCode, string description,
        CancellationToken ct, params JournalLine[] lines)
    {
        if (lines.All(l => l.Debit == 0 && l.Credit == 0)) return null;
        await EnsureOpenAsync(date, ct);
        var entry = JournalEntry.Create(date, source, sourceCode, description, lines);
        var prefix = $"BT{date:yyMM}-";
        entry.Code = await CodeGenerator.NextAsync(db.JournalEntries.Select(j => j.Code),
            db.JournalEntries.Local.Select(j => j.Code), prefix, ct, 5);
        db.JournalEntries.Add(entry);
        return entry;
    }

    /// <summary>Bỏ ghi: xoá các bút toán tự động của một chứng từ (khi huỷ chứng từ trong kỳ còn mở).</summary>
    public async Task UnpostAsync(JournalSource source, string sourceCode, CancellationToken ct)
    {
        var entries = await db.JournalEntries.Include(e => e.Lines).Where(e => e.Source == source && e.SourceCode == sourceCode).ToListAsync(ct);
        foreach (var e in entries) await EnsureOpenAsync(e.Date, ct);
        db.JournalEntries.RemoveRange(entries);
    }
}

namespace MiniErp.Application.Features.Accounting;

public record AccountDto(string Code, string Name, AccountType Type, string? ParentCode, bool IsDebitNormal, decimal Balance);
public record JournalLineDto(string AccountCode, string AccountName, decimal Debit, decimal Credit, string? PartnerCode);
public record JournalEntryDto(int Id, string Code, DateTime Date, JournalSource Source, string? SourceCode, string Description,
    decimal TotalAmount, string? CreatedBy, IReadOnlyList<JournalLineDto> Lines);
public record LedgerRowDto(int EntryId, DateTime Date, string EntryCode, string? SourceCode, JournalSource Source, string Description,
    string CounterAccounts, string? PartnerCode, decimal Debit, decimal Credit, decimal Balance);
public record LedgerDto(string AccountCode, string AccountName, bool IsDebitNormal, DateTime From, DateTime To, decimal Opening,
    decimal TotalDebit, decimal TotalCredit, decimal Closing, IReadOnlyList<LedgerRowDto> Rows);
public record TrialBalanceRow(string Code, string Name, AccountType Type, bool IsParent, decimal OpeningDebit, decimal OpeningCredit,
    decimal PeriodDebit, decimal PeriodCredit, decimal ClosingDebit, decimal ClosingCredit);
public record ReconciliationRow(string Name, string AccountCode, decimal LedgerBalance, decimal SubledgerBalance, decimal Difference, string Note);
public record TrialBalanceDto(DateTime From, DateTime To, IReadOnlyList<TrialBalanceRow> Rows, TrialBalanceRow Total,
    IReadOnlyList<ReconciliationRow> Reconciliations);
public record IncomeStatementLine(string Code, string Name, decimal Amount, bool IsTotal);
public record IncomeStatementDto(DateTime From, DateTime To, IReadOnlyList<IncomeStatementLine> Lines, decimal GrossMargin);
public record PeriodDto(int Year, int Month, bool IsClosed, string? ClosedBy, DateTime? ClosedAt, int EntryCount, decimal Amount);

public record GetAccountsQuery : IRequest<IReadOnlyList<AccountDto>>;
public record GetJournalQuery : PagedRequest, IRequest<PagedResult<JournalEntryDto>>
{
    public DateTime? From { get; init; }
    public DateTime? To { get; init; }
    public JournalSource? Source { get; init; }
    public string? AccountCode { get; init; }
}
public record GetLedgerQuery(string AccountCode, DateTime? From, DateTime? To, string? PartnerCode) : IRequest<LedgerDto>;
public record GetTrialBalanceQuery(DateTime? From, DateTime? To) : IRequest<TrialBalanceDto>;
public record GetIncomeStatementQuery(DateTime? From, DateTime? To) : IRequest<IncomeStatementDto>;
public record GetPeriodsQuery : IRequest<IReadOnlyList<PeriodDto>>;
public record ClosePeriodCommand(int Year, int Month) : IRequest<IReadOnlyList<PeriodDto>>;
public record ReopenPeriodCommand(int Year, int Month) : IRequest<IReadOnlyList<PeriodDto>>;
public record ManualLineInput(string AccountCode, decimal Debit, decimal Credit, string? PartnerCode);
public record CreateManualEntryCommand(DateTime Date, string Description, IReadOnlyList<ManualLineInput> Lines) : IRequest<JournalEntryDto>;
public record DeleteManualEntryCommand(int Id) : IRequest;

public class CreateManualEntryValidator : AbstractValidator<CreateManualEntryCommand>
{
    public CreateManualEntryValidator()
    {
        RuleFor(x => x.Description).NotEmpty().MaximumLength(300);
        RuleFor(x => x.Lines).Must(l => l != null && l.Count >= 2).WithMessage("Bút toán phải có ít nhất 2 dòng.");
        RuleForEach(x => x.Lines).ChildRules(l =>
        {
            l.RuleFor(x => x.AccountCode).NotEmpty();
            l.RuleFor(x => x.Debit).GreaterThanOrEqualTo(0);
            l.RuleFor(x => x.Credit).GreaterThanOrEqualTo(0);
        });
    }
}

public class AccountingHandlers(IAppDbContext db, ICurrentUser user, IDateTimeProvider clock, LedgerPoster ledger) :
    IRequestHandler<GetAccountsQuery, IReadOnlyList<AccountDto>>,
    IRequestHandler<GetJournalQuery, PagedResult<JournalEntryDto>>,
    IRequestHandler<GetLedgerQuery, LedgerDto>,
    IRequestHandler<GetTrialBalanceQuery, TrialBalanceDto>,
    IRequestHandler<GetIncomeStatementQuery, IncomeStatementDto>,
    IRequestHandler<GetPeriodsQuery, IReadOnlyList<PeriodDto>>,
    IRequestHandler<ClosePeriodCommand, IReadOnlyList<PeriodDto>>,
    IRequestHandler<ReopenPeriodCommand, IReadOnlyList<PeriodDto>>,
    IRequestHandler<CreateManualEntryCommand, JournalEntryDto>,
    IRequestHandler<DeleteManualEntryCommand>
{
    /// <summary>Các tài khoản có sổ chi tiết riêng: chỉ ghi qua chứng từ nghiệp vụ để sổ cái luôn khớp sổ chi tiết.</summary>
    private static readonly string[] SubledgerAccounts = [Accounts.Inventory, Accounts.Receivable, Accounts.Payable];

    private record Line(int EntryId, DateTime Date, string Account, decimal Debit, decimal Credit, string? Partner);

    private async Task<List<Line>> LinesAsync(DateTime? before, DateTime? to, string? account, CancellationToken ct)
    {
        var q = db.JournalLines.AsNoTracking().Join(db.JournalEntries, l => l.JournalEntryId, e => e.Id,
            (l, e) => new { l.JournalEntryId, e.Date, l.AccountCode, l.Debit, l.Credit, l.PartnerCode });
        if (to.HasValue) q = q.Where(x => x.Date < to.Value);
        if (before.HasValue) q = q.Where(x => x.Date < before.Value);
        if (account != null) q = q.Where(x => x.AccountCode == account || x.AccountCode.StartsWith(account));
        return (await q.ToListAsync(ct)).Select(x => new Line(x.JournalEntryId, x.Date, x.AccountCode, x.Debit, x.Credit, x.PartnerCode)).ToList();
    }

    private (DateTime From, DateTime To) Range(DateTime? from, DateTime? to)
    {
        var now = clock.UtcNow;
        var f = (from ?? new DateTime(now.Year, now.Month, 1)).Date;
        var t = (to ?? now).Date.AddDays(1); // độc quyền
        if (t <= f) throw new DomainException("Ngày kết thúc phải sau ngày bắt đầu.");
        return (f, t);
    }

    public async Task<IReadOnlyList<AccountDto>> Handle(GetAccountsQuery r, CancellationToken ct)
    {
        var accounts = await db.Accounts.AsNoTracking().OrderBy(a => a.Code).ToListAsync(ct);
        var sums = (await LinesAsync(null, null, null, ct)).GroupBy(l => l.Account).ToDictionary(g => g.Key, g => g.Sum(x => x.Debit - x.Credit));
        return accounts.Select(a =>
        {
            var net = sums.Where(kv => kv.Key == a.Code || kv.Key.StartsWith(a.Code) && a.Code.Length < kv.Key.Length).Sum(kv => kv.Value);
            return new AccountDto(a.Code, a.Name, a.Type, a.ParentCode, a.IsDebitNormal, a.IsDebitNormal ? net : -net);
        }).ToList();
    }

    public async Task<PagedResult<JournalEntryDto>> Handle(GetJournalQuery r, CancellationToken ct)
    {
        var q = db.JournalEntries.AsNoTracking();
        if (r.From.HasValue) q = q.Where(e => e.Date >= r.From.Value.Date);
        if (r.To.HasValue) q = q.Where(e => e.Date < r.To.Value.Date.AddDays(1));
        if (r.Source.HasValue) q = q.Where(e => e.Source == r.Source);
        if (!string.IsNullOrWhiteSpace(r.AccountCode)) q = q.Where(e => e.Lines.Any(l => l.AccountCode.StartsWith(r.AccountCode)));
        if (!string.IsNullOrWhiteSpace(r.Search))
            q = q.Where(e => e.Code.Contains(r.Search) || e.Description.Contains(r.Search) || (e.SourceCode != null && e.SourceCode.Contains(r.Search)));
        var page = await q.OrderByDescending(e => e.Date).ThenByDescending(e => e.Id).Select(e => e.Id).ToPagedAsync(r, ct);
        var names = await db.Accounts.AsNoTracking().ToDictionaryAsync(a => a.Code, a => a.Name, ct);
        var entries = await db.JournalEntries.AsNoTracking().Include(e => e.Lines).Where(e => page.Items.Contains(e.Id)).ToListAsync(ct);
        var items = page.Items.Select(id => entries.First(e => e.Id == id)).Select(e => ToDto(e, names)).ToList();
        return new PagedResult<JournalEntryDto>(items, page.Total, page.Page, page.PageSize);
    }

    private static JournalEntryDto ToDto(JournalEntry e, IReadOnlyDictionary<string, string> names) => new(e.Id, e.Code, e.Date, e.Source, e.SourceCode,
        e.Description, e.TotalAmount, e.CreatedBy,
        e.Lines.OrderByDescending(l => l.Debit > 0).ThenBy(l => l.Id)
            .Select(l => new JournalLineDto(l.AccountCode, names.GetValueOrDefault(l.AccountCode, l.AccountCode), l.Debit, l.Credit, l.PartnerCode)).ToList());

    public async Task<LedgerDto> Handle(GetLedgerQuery r, CancellationToken ct)
    {
        var account = await db.Accounts.AsNoTracking().FirstOrDefaultAsync(a => a.Code == r.AccountCode, ct) ?? throw new NotFoundException("Account", r.AccountCode);
        var (from, to) = Range(r.From, r.To);
        var lines = await LinesAsync(null, to, account.Code, ct);
        if (!string.IsNullOrWhiteSpace(r.PartnerCode)) lines = lines.Where(l => l.Partner == r.PartnerCode).ToList();
        var sign = account.IsDebitNormal ? 1 : -1;
        var opening = sign * lines.Where(l => l.Date < from).Sum(l => l.Debit - l.Credit);
        var period = lines.Where(l => l.Date >= from).OrderBy(l => l.Date).ThenBy(l => l.EntryId).ToList();

        var entryIds = period.Select(l => l.EntryId).Distinct().ToList();
        var entries = await db.JournalEntries.AsNoTracking().Include(e => e.Lines).Where(e => entryIds.Contains(e.Id)).ToDictionaryAsync(e => e.Id, ct);
        var balance = opening;
        var rows = new List<LedgerRowDto>();
        foreach (var l in period)
        {
            var e = entries[l.EntryId];
            balance += sign * (l.Debit - l.Credit);
            var counter = e.Lines.Where(x => !x.AccountCode.StartsWith(account.Code) && (l.Debit > 0 ? x.Credit > 0 : x.Debit > 0))
                .Select(x => x.AccountCode).Distinct();
            rows.Add(new LedgerRowDto(e.Id, e.Date, e.Code, e.SourceCode, e.Source, e.Description, string.Join(", ", counter), l.Partner, l.Debit, l.Credit, balance));
        }
        return new LedgerDto(account.Code, account.Name, account.IsDebitNormal, from, to.AddDays(-1), opening,
            period.Sum(l => l.Debit), period.Sum(l => l.Credit), balance, rows);
    }

    public async Task<TrialBalanceDto> Handle(GetTrialBalanceQuery r, CancellationToken ct)
    {
        var (from, to) = Range(r.From, r.To);
        var accounts = await db.Accounts.AsNoTracking().OrderBy(a => a.Code).ToListAsync(ct);
        var lines = await LinesAsync(null, to, null, ct);
        TrialBalanceRow Build(Account a, IEnumerable<Line> ls)
        {
            var list = ls.ToList();
            var open = list.Where(l => l.Date < from).Sum(l => l.Debit - l.Credit);
            var pd = list.Where(l => l.Date >= from).Sum(l => l.Debit);
            var pc = list.Where(l => l.Date >= from).Sum(l => l.Credit);
            var close = open + pd - pc;
            var isParent = accounts.Any(x => x.ParentCode == a.Code);
            return new TrialBalanceRow(a.Code, a.Name, a.Type, isParent, Math.Max(open, 0), Math.Max(-open, 0), pd, pc, Math.Max(close, 0), Math.Max(-close, 0));
        }
        var rows = accounts.Select(a => Build(a, lines.Where(l => l.Account == a.Code || (accounts.Any(x => x.ParentCode == a.Code) && l.Account.StartsWith(a.Code)))))
            .Where(x => x.OpeningDebit + x.OpeningCredit + x.PeriodDebit + x.PeriodCredit != 0).ToList();
        var leaf = rows.Where(x => !x.IsParent).ToList();
        var total = new TrialBalanceRow("", "Tổng cộng", AccountType.Asset, false, leaf.Sum(x => x.OpeningDebit), leaf.Sum(x => x.OpeningCredit),
            leaf.Sum(x => x.PeriodDebit), leaf.Sum(x => x.PeriodCredit), leaf.Sum(x => x.ClosingDebit), leaf.Sum(x => x.ClosingCredit));

        var recon = new List<ReconciliationRow>();
        if (to > clock.UtcNow.Date)
        {
            decimal Bal(string code) => lines.Where(l => l.Account == code).Sum(l => l.Debit - l.Credit);
            var stock = (await db.StockItems.AsNoTracking().Select(s => new { s.Quantity, s.Product!.CostPrice }).ToListAsync(ct)).Sum(s => s.Quantity * s.CostPrice);
            var payable = (await db.GoodsReceipts.AsNoTracking().Select(g => new { g.TotalAmount, g.PaidAmount }).ToListAsync(ct)).Sum(g => g.TotalAmount - g.PaidAmount);
            var receivable = (await db.SalesOrders.AsNoTracking().Where(o => o.Status == SalesOrderStatus.Delivered)
                .Select(o => new { o.TotalAmount, o.PaidAmount }).ToListAsync(ct)).Sum(o => o.TotalAmount - o.PaidAmount);
            void Add(string name, string code, decimal ledgerBal, decimal sub, string note) =>
                recon.Add(new ReconciliationRow(name, code, ledgerBal, sub, ledgerBal - sub, note));
            Add("Hàng hoá trên sổ cái ↔ tồn kho × giá vốn bình quân", Accounts.Inventory, Bal(Accounts.Inventory), stock,
                "Chênh lệch nhỏ là do làm tròn giá vốn bình quân tới 2 chữ số thập phân");
            Add("Phải trả NCC trên sổ cái ↔ phiếu nhập còn nợ", Accounts.Payable, -Bal(Accounts.Payable), payable, "Phải khớp tuyệt đối");
            Add("Phải thu KH trên sổ cái ↔ đơn đã giao còn phải thu", Accounts.Receivable, Bal(Accounts.Receivable), receivable, "Phải khớp tuyệt đối");
        }
        return new TrialBalanceDto(from, to.AddDays(-1), rows, total, recon);
    }

    public async Task<IncomeStatementDto> Handle(GetIncomeStatementQuery r, CancellationToken ct)
    {
        var (from, to) = Range(r.From, r.To);
        var lines = (await LinesAsync(null, to, null, ct)).Where(l => l.Date >= from).ToList();
        decimal Cr(string code) => lines.Where(l => l.Account.StartsWith(code)).Sum(l => l.Credit - l.Debit);
        decimal Dr(string code) => -Cr(code);
        var revenue = Cr(Accounts.Revenue);
        var cogs = Dr(Accounts.Cogs);
        var gross = revenue - cogs;
        var admin = Dr(Accounts.AdminExpense);
        var otherIncome = Cr(Accounts.OtherIncome);
        var otherExpense = Dr(Accounts.OtherExpense);
        var net = gross - admin + otherIncome - otherExpense;
        return new IncomeStatementDto(from, to.AddDays(-1),
        [
            new("511", "Doanh thu bán hàng và cung cấp dịch vụ", revenue, false),
            new("632", "Giá vốn hàng bán", cogs, false),
            new("", "Lợi nhuận gộp", gross, true),
            new("642", "Chi phí quản lý doanh nghiệp (hàng xuất dùng nội bộ)", admin, false),
            new("711", "Thu nhập khác (kiểm kê thừa)", otherIncome, false),
            new("811", "Chi phí khác (hao hụt, hư hỏng)", otherExpense, false),
            new("", "Lợi nhuận trước thuế", net, true)
        ], revenue == 0 ? 0 : Math.Round(gross / revenue * 100, 2));
    }

    public async Task<IReadOnlyList<PeriodDto>> Handle(GetPeriodsQuery r, CancellationToken ct)
    {
        var closed = await db.AccountingPeriods.AsNoTracking().ToListAsync(ct);
        var entries = await db.JournalEntries.AsNoTracking().Select(e => new { e.Date, e.TotalAmount }).ToListAsync(ct);
        var byMonth = entries.GroupBy(e => (e.Date.Year, e.Date.Month)).ToDictionary(g => g.Key, g => (Count: g.Count(), Amount: g.Sum(x => x.TotalAmount)));
        var now = clock.UtcNow;
        var first = byMonth.Keys.Count > 0 ? byMonth.Keys.Min() : (now.Year, now.Month);
        var result = new List<PeriodDto>();
        for (var d = new DateTime(first.Item1, first.Item2, 1); d <= now; d = d.AddMonths(1))
        {
            var c = closed.FirstOrDefault(p => p.Year == d.Year && p.Month == d.Month);
            var s = byMonth.GetValueOrDefault((d.Year, d.Month));
            result.Add(new PeriodDto(d.Year, d.Month, c != null, c?.ClosedBy, c?.ClosedAt, s.Count, s.Amount));
        }
        return result.OrderByDescending(p => p.Year).ThenByDescending(p => p.Month).ToList();
    }

    /// <summary>Khoá sổ theo thứ tự: tháng phải đã kết thúc và mọi tháng trước đó (có phát sinh) đã khoá.</summary>
    public async Task<IReadOnlyList<PeriodDto>> Handle(ClosePeriodCommand r, CancellationToken ct)
    {
        if (!user.IsInRole(UserRole.Admin)) throw new ForbiddenAccessException("Chỉ Admin được khoá sổ.");
        var start = new DateTime(r.Year, r.Month, 1);
        if (start.AddMonths(1) > clock.UtcNow.Date) throw new DomainException($"Tháng {r.Month:00}/{r.Year} chưa kết thúc, chưa khoá sổ được.");
        if (await db.AccountingPeriods.AnyAsync(p => p.Year == r.Year && p.Month == r.Month, ct)) throw new ConflictException("Kỳ này đã khoá sổ.");
        var periods = await Handle(new GetPeriodsQuery(), ct);
        var openBefore = periods.Where(p => new DateTime(p.Year, p.Month, 1) < start && !p.IsClosed && p.EntryCount > 0).OrderBy(p => p.Year).ThenBy(p => p.Month).FirstOrDefault();
        if (openBefore != null) throw new DomainException($"Phải khoá sổ tháng {openBefore.Month:00}/{openBefore.Year} trước.");
        db.AccountingPeriods.Add(new AccountingPeriod { Year = r.Year, Month = r.Month, ClosedBy = user.UserName, ClosedAt = clock.UtcNow });
        await db.SaveChangesAsync(ct);
        return await Handle(new GetPeriodsQuery(), ct);
    }

    public async Task<IReadOnlyList<PeriodDto>> Handle(ReopenPeriodCommand r, CancellationToken ct)
    {
        if (!user.IsInRole(UserRole.Admin)) throw new ForbiddenAccessException("Chỉ Admin được mở khoá sổ.");
        var p = await db.AccountingPeriods.FirstOrDefaultAsync(x => x.Year == r.Year && x.Month == r.Month, ct)
                ?? throw new DomainException("Kỳ này chưa khoá sổ.");
        var later = (await db.AccountingPeriods.AsNoTracking().ToListAsync(ct)).Where(x => x.Year * 12 + x.Month > r.Year * 12 + r.Month)
            .OrderByDescending(x => x.Year * 12 + x.Month).FirstOrDefault();
        if (later != null) throw new DomainException($"Phải mở khoá tháng {later.Month:00}/{later.Year} trước.");
        db.AccountingPeriods.Remove(p);
        await db.SaveChangesAsync(ct);
        return await Handle(new GetPeriodsQuery(), ct);
    }

    public async Task<JournalEntryDto> Handle(CreateManualEntryCommand r, CancellationToken ct)
    {
        var codes = r.Lines.Select(l => l.AccountCode.Trim()).Distinct().ToList();
        var accounts = await db.Accounts.AsNoTracking().Where(a => codes.Contains(a.Code)).ToListAsync(ct);
        var unknown = codes.Except(accounts.Select(a => a.Code)).ToList();
        if (unknown.Count > 0) throw new DomainException($"Tài khoản không tồn tại: {string.Join(", ", unknown)}.");
        var parents = await db.Accounts.AsNoTracking().Where(a => a.ParentCode != null).Select(a => a.ParentCode!).Distinct().ToListAsync(ct);
        if (codes.Any(parents.Contains)) throw new DomainException("Không hạch toán vào tài khoản tổng hợp, chọn tài khoản chi tiết.");
        if (codes.Any(SubledgerAccounts.Contains))
            throw new DomainException("TK 131, 156, 331 chỉ ghi qua chứng từ (phiếu nhập, đơn bán, phiếu thu chi) để khớp sổ chi tiết.");
        var id = await db.ExecuteInTransactionAsync(async c =>
        {
            var e = await ledger.PostAsync(r.Date.Date, JournalSource.Manual, null, r.Description.Trim(), c,
                r.Lines.Select(l => new JournalLine { AccountCode = l.AccountCode.Trim(), Debit = l.Debit, Credit = l.Credit, PartnerCode = l.PartnerCode }).ToArray())
                ?? throw new DomainException("Bút toán phải có số tiền.");
            await db.SaveChangesAsync(c);
            return e.Id;
        }, ct);
        var names = await db.Accounts.AsNoTracking().ToDictionaryAsync(a => a.Code, a => a.Name, ct);
        return ToDto(await db.JournalEntries.AsNoTracking().Include(e => e.Lines).FirstAsync(e => e.Id == id, ct), names);
    }

    public async Task Handle(DeleteManualEntryCommand r, CancellationToken ct)
    {
        var e = await db.JournalEntries.Include(x => x.Lines).FirstOrDefaultAsync(x => x.Id == r.Id, ct) ?? throw new NotFoundException("JournalEntry", r.Id);
        if (e.Source != JournalSource.Manual) throw new DomainException("Chỉ xoá được bút toán thủ công; bút toán tự động huỷ qua chứng từ gốc.");
        await ledger.EnsureOpenAsync(e.Date, ct);
        db.JournalEntries.Remove(e);
        await db.SaveChangesAsync(ct);
    }
}

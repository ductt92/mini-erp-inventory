using MiniErp.Domain.Common;
using MiniErp.Domain.Enums;

namespace MiniErp.Domain.Entities;

/// <summary>Tài khoản kế toán (rút gọn từ hệ thống tài khoản Thông tư 200).</summary>
public class Account : BaseEntity
{
    public string Code { get; set; } = default!;
    public string Name { get; set; } = default!;
    public AccountType Type { get; set; }
    public string? ParentCode { get; set; }
    public bool IsActive { get; set; } = true;

    /// <summary>Tài sản và chi phí có số dư bên Nợ; nợ phải trả, vốn, doanh thu có số dư bên Có.</summary>
    public bool IsDebitNormal => Type is AccountType.Asset or AccountType.Expense;
}

/// <summary>Mã tài khoản dùng khi hạch toán tự động.</summary>
public static class Accounts
{
    public const string Cash = "111";
    public const string Bank = "112";
    public const string Receivable = "131";
    public const string Inventory = "156";
    public const string Payable = "331";
    public const string VatOutput = "33311";
    public const string OwnerCapital = "411";
    public const string Revenue = "511";
    public const string Cogs = "632";
    public const string AdminExpense = "642";
    public const string OtherIncome = "711";
    public const string OtherExpense = "811";

    public static readonly (string Code, string Name, AccountType Type, string? Parent)[] Chart =
    [
        ("111", "Tiền mặt", AccountType.Asset, null),
        ("112", "Tiền gửi ngân hàng", AccountType.Asset, null),
        ("131", "Phải thu của khách hàng", AccountType.Asset, null),
        ("156", "Hàng hoá", AccountType.Asset, null),
        ("331", "Phải trả cho người bán", AccountType.Liability, null),
        ("333", "Thuế và các khoản phải nộp Nhà nước", AccountType.Liability, null),
        ("33311", "Thuế GTGT đầu ra phải nộp", AccountType.Liability, "333"),
        ("411", "Vốn đầu tư của chủ sở hữu", AccountType.Equity, null),
        ("511", "Doanh thu bán hàng và cung cấp dịch vụ", AccountType.Revenue, null),
        ("711", "Thu nhập khác", AccountType.Revenue, null),
        ("632", "Giá vốn hàng bán", AccountType.Expense, null),
        ("642", "Chi phí quản lý doanh nghiệp", AccountType.Expense, null),
        ("811", "Chi phí khác", AccountType.Expense, null)
    ];

    /// <summary>Hình thức thanh toán → tài khoản tiền.</summary>
    public static string ForMethod(string? method) => method?.Trim().ToLowerInvariant() == "tiền mặt" ? Cash : Bank;
}

/// <summary>Bút toán kép: tổng Nợ luôn bằng tổng Có. Không sửa; muốn điều chỉnh thì ghi bút toán khác.</summary>
public class JournalEntry : AuditableEntity
{
    public string Code { get; set; } = default!;
    public DateTime Date { get; set; }
    public JournalSource Source { get; set; }
    public string? SourceCode { get; set; }
    public string Description { get; set; } = default!;
    public decimal TotalAmount { get; private set; }
    public List<JournalLine> Lines { get; private set; } = new();

    public static JournalEntry Create(DateTime date, JournalSource source, string? sourceCode, string description, IEnumerable<JournalLine> lines)
    {
        var list = lines.Where(l => l.Debit != 0 || l.Credit != 0).ToList();
        if (list.Count < 2) throw new DomainException("Bút toán phải có ít nhất 2 dòng.");
        if (list.Any(l => l.Debit < 0 || l.Credit < 0 || (l.Debit > 0 && l.Credit > 0)))
            throw new DomainException("Mỗi dòng bút toán chỉ ghi một bên Nợ hoặc Có, số dương.");
        var debit = list.Sum(l => l.Debit);
        var credit = list.Sum(l => l.Credit);
        if (debit != credit) throw new DomainException($"Bút toán lệch: Nợ {debit:N0} ≠ Có {credit:N0}.");
        var e = new JournalEntry { Date = date, Source = source, SourceCode = sourceCode, Description = description, TotalAmount = debit };
        e.Lines.AddRange(list);
        return e;
    }
}

public class JournalLine : BaseEntity
{
    public int JournalEntryId { get; set; }
    public string AccountCode { get; set; } = default!;
    public decimal Debit { get; set; }
    public decimal Credit { get; set; }
    /// <summary>Mã đối tượng công nợ (NCC / khách) để lập sổ chi tiết.</summary>
    public string? PartnerCode { get; set; }

    public static JournalLine Dr(string account, decimal amount, string? partner = null) => new() { AccountCode = account, Debit = amount, PartnerCode = partner };
    public static JournalLine Cr(string account, decimal amount, string? partner = null) => new() { AccountCode = account, Credit = amount, PartnerCode = partner };
}

/// <summary>Kỳ kế toán (tháng) đã khoá sổ: không ghi thêm / huỷ chứng từ có ngày trong kỳ.</summary>
public class AccountingPeriod : BaseEntity
{
    public int Year { get; set; }
    public int Month { get; set; }
    public string? ClosedBy { get; set; }
    public DateTime ClosedAt { get; set; }
}

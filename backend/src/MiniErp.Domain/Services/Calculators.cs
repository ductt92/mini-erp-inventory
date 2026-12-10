using MiniErp.Domain.Common;
using MiniErp.Domain.Entities;
using MiniErp.Domain.Enums;

namespace MiniErp.Domain.Services;

/// <summary>Giá vốn bình quân gia quyền di động, tính chung toàn công ty cho mỗi sản phẩm.</summary>
public static class CostCalculator
{
    /// <summary>Giá vốn mới = (tồn hiện có × giá vốn cũ + SL nhập × giá nhập) / (tồn hiện có + SL nhập).</summary>
    public static decimal MovingAverage(int onHand, decimal currentAvg, int inQuantity, decimal inUnitCost)
    {
        if (inQuantity <= 0) throw new DomainException("Số lượng nhập phải lớn hơn 0.");
        var baseQty = Math.Max(0, onHand);
        if (baseQty == 0) return Math.Round(inUnitCost, 2);
        return Math.Round((baseQty * currentAvg + inQuantity * inUnitCost) / (baseQty + inQuantity), 2);
    }
}

public record Allocation(int DocumentId, decimal Amount);

/// <summary>Phân bổ một khoản thanh toán vào các chứng từ còn nợ.</summary>
public static class Allocator
{
    /// <summary>FIFO: chứng từ đến hạn sớm nhất được trả trước.</summary>
    public static List<Allocation> Fifo(IEnumerable<(int Id, decimal Open, DateTime Due)> documents, decimal amount)
    {
        if (amount <= 0) throw new DomainException("Số tiền phải lớn hơn 0.");
        var docs = documents.Where(d => d.Open > 0).OrderBy(d => d.Due).ThenBy(d => d.Id).ToList();
        var open = docs.Sum(d => d.Open);
        if (amount > open) throw new DomainException($"Số tiền ({amount:N0}) vượt quá công nợ còn lại ({open:N0}).");
        var result = new List<Allocation>();
        var left = amount;
        foreach (var d in docs)
        {
            if (left == 0) break;
            var take = Math.Min(left, d.Open);
            result.Add(new Allocation(d.Id, take));
            left -= take;
        }
        return result;
    }

    /// <summary>Phân bổ chỉ định: kiểm tra từng dòng không vượt số còn nợ và tổng bằng số tiền phiếu.</summary>
    public static List<Allocation> Manual(IEnumerable<(int Id, decimal Open)> documents, IEnumerable<Allocation> requested, decimal amount)
    {
        var open = documents.ToDictionary(d => d.Id, d => d.Open);
        var list = requested.Where(r => r.Amount != 0).GroupBy(r => r.DocumentId).Select(g => new Allocation(g.Key, g.Sum(x => x.Amount))).ToList();
        foreach (var r in list)
        {
            if (!open.TryGetValue(r.DocumentId, out var o)) throw new DomainException($"Chứng từ #{r.DocumentId} không thuộc đối tượng này hoặc đã hết nợ.");
            if (r.Amount < 0) throw new DomainException("Số tiền phân bổ phải lớn hơn 0.");
            if (r.Amount > o) throw new DomainException($"Chứng từ #{r.DocumentId} chỉ còn nợ {o:N0} ₫.");
        }
        if (list.Sum(r => r.Amount) != amount) throw new DomainException($"Tổng phân bổ ({list.Sum(r => r.Amount):N0}) phải bằng số tiền phiếu ({amount:N0}).");
        return list;
    }
}

public record PricingStep(string Label, decimal Price, bool Applied = true);
public record LinePrice(decimal ListPrice, decimal UnitPrice, IReadOnlyList<PricingStep> Steps, string Source)
{
    public string Note => string.Join(" → ", Steps.Where(s => s.Applied).Select(s => $"{s.Label}: {s.Price:N0}"));
}
public record FeeLine(string Name, decimal Amount, string Note);

/// <summary>
/// Bộ tính giá bán (theo mô hình bảng giá của ACF). Thứ tự áp:
/// 1. Giá niêm yết của sản phẩm.
/// 2. Mức giá P của khách: trừ % chiết khấu.
/// 3. Giá ưu tiên KH (giá cố định khách × sản phẩm): thay cho giá ở bước 2.
/// 4. Giá hợp đồng / khuyến mại còn hiệu lực, đủ số lượng tối thiểu: lấy giá thấp nhất, chỉ áp khi thấp hơn giá hiện tại.
///    Quy tắc theo sản phẩm được xét trước quy tắc theo danh mục (cùng giá thì quy tắc theo sản phẩm thắng).
/// Giá làm tròn tới 100 ₫.
/// </summary>
public static class PriceCalculator
{
    public static decimal Round100(decimal v) => Math.Round(v / 100m, 0, MidpointRounding.AwayFromZero) * 100m;

    public static LinePrice PriceLine(Product product, int quantity, DateTime date, Customer? customer, PriceLevel? level, IEnumerable<PriceRule> rules)
    {
        var steps = new List<PricingStep> { new("Giá niêm yết", product.SalePrice) };
        var price = product.SalePrice;
        var source = "Niêm yết";

        if (level is { DiscountPercent: > 0 })
        {
            price = Round100(product.SalePrice * (1 - level.DiscountPercent / 100m));
            steps.Add(new($"Mức giá {level.Code} (−{level.DiscountPercent:0.##}%)", price));
            source = $"Mức {level.Code}";
        }

        var valid = rules.Where(r => r.IsValidOn(date) && quantity >= r.MinQuantity).ToList();

        var priority = customer == null ? null : valid
            .Where(r => r.Kind == PriceRuleKind.CustomerPrice && r.CustomerId == customer.Id && r.ProductId == product.Id && r.FixedPrice != null)
            .OrderByDescending(r => r.MinQuantity).ThenByDescending(r => r.ValidFrom).FirstOrDefault();
        if (priority != null)
        {
            price = priority.FixedPrice!.Value;
            steps.Add(new(priority.MinQuantity > 1 ? $"Giá ưu tiên KH (từ {priority.MinQuantity})" : "Giá ưu tiên KH", price));
            source = "Ưu tiên KH";
        }

        var candidates = valid
            .Where(r => r.Kind == PriceRuleKind.Contract ? customer != null && r.CustomerId == customer.Id
                     : r.Kind == PriceRuleKind.Promotion && (r.CustomerId == null || r.CustomerId == customer?.Id))
            .Where(r => r.ProductId == product.Id || (r.ProductId == null && r.CategoryId == product.CategoryId))
            .Select(r => (Rule: r, Price: r.FixedPrice ?? Round100(product.SalePrice * (1 - r.DiscountPercent!.Value / 100m))))
            .OrderBy(x => x.Price).ThenBy(x => x.Rule.ProductId == null ? 1 : 0)
            .ToList();
        if (candidates.Count > 0)
        {
            var best = candidates[0];
            var label = (best.Rule.Kind == PriceRuleKind.Contract ? "Giá hợp đồng" : "Khuyến mại")
                        + (string.IsNullOrWhiteSpace(best.Rule.Name) ? "" : $" {best.Rule.Name}")
                        + (best.Rule.DiscountPercent != null ? $" (−{best.Rule.DiscountPercent:0.##}%)" : "");
            if (best.Price < price)
            {
                price = best.Price;
                steps.Add(new(label, price));
                source = best.Rule.Kind == PriceRuleKind.Contract ? "Hợp đồng" : "Khuyến mại";
            }
            else steps.Add(new(label + " — không áp vì không thấp hơn", best.Price, false));
        }
        return new LinePrice(product.SalePrice, price, steps, source);
    }

    /// <summary>Phí theo đơn: phí riêng của khách thay phí chung cùng tên; miễn phí khi tiền hàng đạt ngưỡng.</summary>
    public static List<FeeLine> Fees(decimal subtotal, DateTime date, Customer? customer, IEnumerable<CustomerFee> fees)
    {
        var valid = fees.Where(f => f.IsValidOn(date) && (f.CustomerId == null || f.CustomerId == customer?.Id)).ToList();
        var chosen = valid.GroupBy(f => f.Name.Trim().ToLowerInvariant())
            .Select(g => g.OrderByDescending(f => f.CustomerId != null).First());
        var result = new List<FeeLine>();
        foreach (var f in chosen.OrderBy(f => f.Name))
        {
            var scope = f.CustomerId != null ? "phí riêng KH" : "phí chung";
            if (f.WaiveFromSubtotal != null && subtotal >= f.WaiveFromSubtotal)
            {
                result.Add(new FeeLine(f.Name, 0, $"Miễn ({scope}, tiền hàng từ {f.WaiveFromSubtotal:N0} ₫)"));
                continue;
            }
            var amount = f.Kind == CustomerFeeKind.PerOrder ? f.Value : Round100(subtotal * f.Value / 100m);
            result.Add(new FeeLine(f.Name, amount, f.Kind == CustomerFeeKind.PerOrder ? scope : $"{f.Value:0.##}% tiền hàng, {scope}"));
        }
        return result;
    }
}

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MiniErp.Domain.Entities;

namespace MiniErp.Infrastructure.Persistence.Configurations;

public class CategoryConfig : IEntityTypeConfiguration<Category>
{
    public void Configure(EntityTypeBuilder<Category> b)
    {
        b.Property(x => x.Code).HasMaxLength(20).IsRequired();
        b.Property(x => x.Name).HasMaxLength(100).IsRequired();
        b.Property(x => x.Description).HasMaxLength(500);
        b.HasIndex(x => x.Code).IsUnique();
    }
}

public class SupplierConfig : IEntityTypeConfiguration<Supplier>
{
    public void Configure(EntityTypeBuilder<Supplier> b)
    {
        b.Property(x => x.Code).HasMaxLength(20).IsRequired();
        b.Property(x => x.Name).HasMaxLength(200).IsRequired();
        b.Property(x => x.TaxCode).HasMaxLength(20);
        b.Property(x => x.Phone).HasMaxLength(20);
        b.Property(x => x.Email).HasMaxLength(100);
        b.Property(x => x.Address).HasMaxLength(300);
        b.HasIndex(x => x.Code).IsUnique();
        b.HasIndex(x => x.Name);
    }
}

public class WarehouseConfig : IEntityTypeConfiguration<Warehouse>
{
    public void Configure(EntityTypeBuilder<Warehouse> b)
    {
        b.Property(x => x.Code).HasMaxLength(20).IsRequired();
        b.Property(x => x.Name).HasMaxLength(100).IsRequired();
        b.Property(x => x.Address).HasMaxLength(300);
        b.HasIndex(x => x.Code).IsUnique();
    }
}

public class ProductConfig : IEntityTypeConfiguration<Product>
{
    public void Configure(EntityTypeBuilder<Product> b)
    {
        b.Property(x => x.Sku).HasMaxLength(30).IsRequired();
        b.Property(x => x.Name).HasMaxLength(200).IsRequired();
        b.Property(x => x.Unit).HasMaxLength(20).IsRequired();
        b.Property(x => x.CostPrice).HasPrecision(18, 2);
        b.Property(x => x.SalePrice).HasPrecision(18, 2);
        b.Property(x => x.VatRate).HasDefaultValue(10);
        b.HasIndex(x => x.Sku).IsUnique();
        b.HasIndex(x => new { x.CategoryId, x.IsActive });
        b.HasOne(x => x.Category).WithMany(c => c.Products).HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class StockItemConfig : IEntityTypeConfiguration<StockItem>
{
    public void Configure(EntityTypeBuilder<StockItem> b)
    {
        b.HasIndex(x => new { x.WarehouseId, x.ProductId }).IsUnique();
        b.HasIndex(x => x.ProductId);
        b.HasOne(x => x.Warehouse).WithMany().HasForeignKey(x => x.WarehouseId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
        b.ToTable(t => t.HasCheckConstraint("CK_StockItems_Quantity", "[Quantity] >= 0"));
    }
}

public class StockTransactionConfig : IEntityTypeConfiguration<StockTransaction>
{
    public void Configure(EntityTypeBuilder<StockTransaction> b)
    {
        b.Property(x => x.ReferenceCode).HasMaxLength(30);
        b.Property(x => x.Note).HasMaxLength(300);
        b.Property(x => x.CreatedBy).HasMaxLength(50);
        b.Property(x => x.UnitCost).HasPrecision(18, 2);
        b.Property(x => x.Value).HasPrecision(18, 2);
        b.HasIndex(x => new { x.ProductId, x.CreatedAt });
        b.HasIndex(x => new { x.WarehouseId, x.CreatedAt });
        b.HasIndex(x => x.ReferenceCode);
        b.HasOne(x => x.Warehouse).WithMany().HasForeignKey(x => x.WarehouseId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class PurchaseOrderConfig : IEntityTypeConfiguration<PurchaseOrder>
{
    public void Configure(EntityTypeBuilder<PurchaseOrder> b)
    {
        b.Property(x => x.Code).HasMaxLength(20).IsRequired();
        b.Property(x => x.TotalAmount).HasPrecision(18, 2);
        b.Property(x => x.Note).HasMaxLength(500);
        b.Property(x => x.RejectReason).HasMaxLength(500);
        b.Property(x => x.SubmittedBy).HasMaxLength(50);
        b.Property(x => x.ApprovedBy).HasMaxLength(50);
        b.Property(x => x.ReceivedBy).HasMaxLength(50);
        b.Property(x => x.FirstApprovedBy).HasMaxLength(50);
        b.Property(x => x.ShortCloseReason).HasMaxLength(500);
        b.HasIndex(x => x.Code).IsUnique();
        b.HasIndex(x => x.Status);
        b.HasIndex(x => new { x.SupplierId, x.OrderDate });
        b.HasOne(x => x.Supplier).WithMany().HasForeignKey(x => x.SupplierId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Warehouse).WithMany().HasForeignKey(x => x.WarehouseId).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(x => x.Lines).WithOne().HasForeignKey(l => l.PurchaseOrderId).OnDelete(DeleteBehavior.Cascade);
        b.Ignore(x => x.IsEditable);
        b.Ignore(x => x.RequiresSecondApproval);
        b.Ignore(x => x.ReceivedAmount);
    }
}

public class PurchaseOrderLineConfig : IEntityTypeConfiguration<PurchaseOrderLine>
{
    public void Configure(EntityTypeBuilder<PurchaseOrderLine> b)
    {
        b.Property(x => x.UnitPrice).HasPrecision(18, 2);
        b.Ignore(x => x.LineTotal);
        b.Ignore(x => x.RemainingQuantity);
        b.ToTable(t => t.HasCheckConstraint("CK_PurchaseOrderLines_Received", "[ReceivedQuantity] >= 0 AND [ReceivedQuantity] <= [Quantity]"));
        b.HasIndex(x => new { x.PurchaseOrderId, x.ProductId }).IsUnique();
        b.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class SupplierPaymentConfig : IEntityTypeConfiguration<SupplierPayment>
{
    public void Configure(EntityTypeBuilder<SupplierPayment> b)
    {
        b.Property(x => x.Code).HasMaxLength(20).IsRequired();
        b.Property(x => x.Amount).HasPrecision(18, 2);
        b.Property(x => x.Method).HasMaxLength(30);
        b.Property(x => x.Note).HasMaxLength(500);
        b.HasIndex(x => x.Code).IsUnique();
        b.HasIndex(x => new { x.SupplierId, x.PaidAt });
        b.HasOne(x => x.Supplier).WithMany().HasForeignKey(x => x.SupplierId).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(x => x.Allocations).WithOne().HasForeignKey(a => a.SupplierPaymentId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class GoodsReceiptConfig : IEntityTypeConfiguration<GoodsReceipt>
{
    public void Configure(EntityTypeBuilder<GoodsReceipt> b)
    {
        b.Property(x => x.Code).HasMaxLength(20).IsRequired();
        b.Property(x => x.ReceivedBy).HasMaxLength(50);
        b.Property(x => x.Note).HasMaxLength(500);
        b.Property(x => x.TotalAmount).HasPrecision(18, 2);
        b.Property(x => x.PaidAmount).HasPrecision(18, 2);
        b.Ignore(x => x.OpenAmount);
        b.HasIndex(x => x.Code).IsUnique();
        b.HasIndex(x => new { x.SupplierId, x.DueDate });
        b.ToTable(t => t.HasCheckConstraint("CK_GoodsReceipts_Paid", "[PaidAmount] >= 0 AND [PaidAmount] <= [TotalAmount]"));
        b.HasOne(x => x.PurchaseOrder).WithMany().HasForeignKey(x => x.PurchaseOrderId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Supplier).WithMany().HasForeignKey(x => x.SupplierId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Warehouse).WithMany().HasForeignKey(x => x.WarehouseId).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(x => x.Lines).WithOne().HasForeignKey(l => l.GoodsReceiptId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class GoodsReceiptLineConfig : IEntityTypeConfiguration<GoodsReceiptLine>
{
    public void Configure(EntityTypeBuilder<GoodsReceiptLine> b)
    {
        b.Property(x => x.UnitCost).HasPrecision(18, 2);
        b.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class PaymentAllocationConfig : IEntityTypeConfiguration<PaymentAllocation>
{
    public void Configure(EntityTypeBuilder<PaymentAllocation> b)
    {
        b.Property(x => x.Amount).HasPrecision(18, 2);
        b.HasIndex(x => x.GoodsReceiptId);
        b.HasOne(x => x.GoodsReceipt).WithMany().HasForeignKey(x => x.GoodsReceiptId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class CustomerConfig : IEntityTypeConfiguration<Customer>
{
    public void Configure(EntityTypeBuilder<Customer> b)
    {
        b.Property(x => x.Code).HasMaxLength(20).IsRequired();
        b.Property(x => x.Name).HasMaxLength(200).IsRequired();
        b.Property(x => x.TaxCode).HasMaxLength(20);
        b.Property(x => x.Phone).HasMaxLength(20);
        b.Property(x => x.Email).HasMaxLength(100);
        b.Property(x => x.Address).HasMaxLength(300);
        b.Property(x => x.CreditLimit).HasPrecision(18, 2);
        b.HasIndex(x => x.Code).IsUnique();
        b.HasIndex(x => x.Name);
        b.HasOne(x => x.PriceLevel).WithMany().HasForeignKey(x => x.PriceLevelId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class PriceLevelConfig : IEntityTypeConfiguration<PriceLevel>
{
    public void Configure(EntityTypeBuilder<PriceLevel> b)
    {
        b.Property(x => x.Code).HasMaxLength(10).IsRequired();
        b.Property(x => x.Name).HasMaxLength(100).IsRequired();
        b.Property(x => x.Description).HasMaxLength(300);
        b.Property(x => x.DiscountPercent).HasPrecision(5, 2);
        b.HasIndex(x => x.Code).IsUnique();
    }
}

public class PriceRuleConfig : IEntityTypeConfiguration<PriceRule>
{
    public void Configure(EntityTypeBuilder<PriceRule> b)
    {
        b.Property(x => x.Name).HasMaxLength(100);
        b.Property(x => x.FixedPrice).HasPrecision(18, 2);
        b.Property(x => x.DiscountPercent).HasPrecision(5, 2);
        b.HasIndex(x => new { x.Kind, x.CustomerId, x.ProductId });
        b.HasIndex(x => x.CategoryId);
        b.HasOne(x => x.Customer).WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Category).WithMany().HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class CustomerFeeConfig : IEntityTypeConfiguration<CustomerFee>
{
    public void Configure(EntityTypeBuilder<CustomerFee> b)
    {
        b.Property(x => x.Name).HasMaxLength(100).IsRequired();
        b.Property(x => x.Value).HasPrecision(18, 2);
        b.Property(x => x.WaiveFromSubtotal).HasPrecision(18, 2);
        b.HasOne(x => x.Customer).WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class SalesOrderConfig : IEntityTypeConfiguration<SalesOrder>
{
    public void Configure(EntityTypeBuilder<SalesOrder> b)
    {
        b.Property(x => x.Code).HasMaxLength(20).IsRequired();
        foreach (var p in new[] { nameof(SalesOrder.Subtotal), nameof(SalesOrder.FeeAmount), nameof(SalesOrder.VatAmount), nameof(SalesOrder.TotalAmount),
                     nameof(SalesOrder.CostAmount), nameof(SalesOrder.PaidAmount) })
            b.Property(p).HasPrecision(18, 2);
        b.Property(x => x.Note).HasMaxLength(500);
        b.Property(x => x.ApprovalReason).HasMaxLength(1000);
        b.Property(x => x.RejectReason).HasMaxLength(500);
        b.Property(x => x.ConfirmedBy).HasMaxLength(50);
        b.Property(x => x.ApprovedBy).HasMaxLength(50);
        b.Property(x => x.DeliveredBy).HasMaxLength(50);
        b.Ignore(x => x.OpenAmount);
        b.Ignore(x => x.GrossProfit);
        b.HasIndex(x => x.Code).IsUnique();
        b.HasIndex(x => x.Status);
        b.HasIndex(x => new { x.CustomerId, x.Status });
        b.HasIndex(x => x.DeliveredAt);
        b.ToTable(t => t.HasCheckConstraint("CK_SalesOrders_Paid", "[PaidAmount] >= 0 AND [PaidAmount] <= [TotalAmount]"));
        b.HasOne(x => x.Customer).WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Warehouse).WithMany().HasForeignKey(x => x.WarehouseId).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(x => x.Lines).WithOne().HasForeignKey(l => l.SalesOrderId).OnDelete(DeleteBehavior.Cascade);
        b.HasMany(x => x.Fees).WithOne().HasForeignKey(l => l.SalesOrderId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class SalesOrderLineConfig : IEntityTypeConfiguration<SalesOrderLine>
{
    public void Configure(EntityTypeBuilder<SalesOrderLine> b)
    {
        b.Property(x => x.ListPrice).HasPrecision(18, 2);
        b.Property(x => x.PolicyPrice).HasPrecision(18, 2);
        b.Property(x => x.UnitPrice).HasPrecision(18, 2);
        b.Property(x => x.UnitCost).HasPrecision(18, 2);
        b.Property(x => x.PricingNote).HasMaxLength(500);
        b.Ignore(x => x.LineTotal);
        b.Ignore(x => x.VatAmount);
        b.Ignore(x => x.CostTotal);
        b.HasIndex(x => new { x.SalesOrderId, x.ProductId }).IsUnique();
        b.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class SalesOrderFeeConfig : IEntityTypeConfiguration<SalesOrderFee>
{
    public void Configure(EntityTypeBuilder<SalesOrderFee> b)
    {
        b.Property(x => x.Name).HasMaxLength(100).IsRequired();
        b.Property(x => x.Note).HasMaxLength(200);
        b.Property(x => x.Amount).HasPrecision(18, 2);
    }
}

public class CustomerReceiptConfig : IEntityTypeConfiguration<CustomerReceipt>
{
    public void Configure(EntityTypeBuilder<CustomerReceipt> b)
    {
        b.Property(x => x.Code).HasMaxLength(20).IsRequired();
        b.Property(x => x.Amount).HasPrecision(18, 2);
        b.Property(x => x.Method).HasMaxLength(30);
        b.Property(x => x.Note).HasMaxLength(500);
        b.HasIndex(x => x.Code).IsUnique();
        b.HasIndex(x => new { x.CustomerId, x.ReceivedAt });
        b.HasOne(x => x.Customer).WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(x => x.Allocations).WithOne().HasForeignKey(a => a.CustomerReceiptId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class ReceiptAllocationConfig : IEntityTypeConfiguration<ReceiptAllocation>
{
    public void Configure(EntityTypeBuilder<ReceiptAllocation> b)
    {
        b.Property(x => x.Amount).HasPrecision(18, 2);
        b.HasIndex(x => x.SalesOrderId);
        b.HasOne(x => x.SalesOrder).WithMany().HasForeignKey(x => x.SalesOrderId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class AccountConfig : IEntityTypeConfiguration<Account>
{
    public void Configure(EntityTypeBuilder<Account> b)
    {
        b.Property(x => x.Code).HasMaxLength(10).IsRequired();
        b.Property(x => x.Name).HasMaxLength(200).IsRequired();
        b.Property(x => x.ParentCode).HasMaxLength(10);
        b.HasIndex(x => x.Code).IsUnique();
        b.Ignore(x => x.IsDebitNormal);
    }
}

public class JournalEntryConfig : IEntityTypeConfiguration<JournalEntry>
{
    public void Configure(EntityTypeBuilder<JournalEntry> b)
    {
        b.Property(x => x.Code).HasMaxLength(20).IsRequired();
        b.Property(x => x.SourceCode).HasMaxLength(30);
        b.Property(x => x.Description).HasMaxLength(300).IsRequired();
        b.Property(x => x.TotalAmount).HasPrecision(18, 2);
        b.HasIndex(x => x.Code).IsUnique();
        b.HasIndex(x => x.Date);
        b.HasIndex(x => new { x.Source, x.SourceCode });
        b.HasMany(x => x.Lines).WithOne().HasForeignKey(l => l.JournalEntryId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class JournalLineConfig : IEntityTypeConfiguration<JournalLine>
{
    public void Configure(EntityTypeBuilder<JournalLine> b)
    {
        b.Property(x => x.AccountCode).HasMaxLength(10).IsRequired();
        b.Property(x => x.PartnerCode).HasMaxLength(20);
        b.Property(x => x.Debit).HasPrecision(18, 2);
        b.Property(x => x.Credit).HasPrecision(18, 2);
        b.HasIndex(x => x.AccountCode);
        b.HasIndex(x => new { x.AccountCode, x.PartnerCode });
        b.ToTable(t => t.HasCheckConstraint("CK_JournalLines_OneSide", "([Debit] >= 0 AND [Credit] >= 0) AND ([Debit] = 0 OR [Credit] = 0)"));
    }
}

public class AccountingPeriodConfig : IEntityTypeConfiguration<AccountingPeriod>
{
    public void Configure(EntityTypeBuilder<AccountingPeriod> b)
    {
        b.Property(x => x.ClosedBy).HasMaxLength(50);
        b.HasIndex(x => new { x.Year, x.Month }).IsUnique();
    }
}

public class AppUserConfig : IEntityTypeConfiguration<AppUser>
{
    public void Configure(EntityTypeBuilder<AppUser> b)
    {
        b.ToTable("Users");
        b.Property(x => x.Username).HasMaxLength(50).IsRequired();
        b.Property(x => x.PasswordHash).HasMaxLength(100).IsRequired();
        b.Property(x => x.FullName).HasMaxLength(100).IsRequired();
        b.Property(x => x.Email).HasMaxLength(100);
        b.HasIndex(x => x.Username).IsUnique();
    }
}

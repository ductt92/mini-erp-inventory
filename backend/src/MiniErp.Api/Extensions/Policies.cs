using Microsoft.AspNetCore.Authorization;
using MiniErp.Domain.Enums;

namespace MiniErp.Api.Extensions;

/// <summary>Phân quyền theo vai trò (role-based).</summary>
public static class Policies
{
    public const string MasterDataWrite = nameof(MasterDataWrite); // Admin, Manager, Staff
    public const string MasterDataDelete = nameof(MasterDataDelete); // Admin, Manager
    public const string Purchasing = nameof(Purchasing);           // Admin, Manager, Staff (tạo / sửa / gửi duyệt đơn)
    public const string Approver = nameof(Approver);               // Admin, Manager (duyệt / từ chối)
    public const string StockOperator = nameof(StockOperator);     // Admin, Warehouse (nhập / xuất / chuyển kho)
    public const string Finance = nameof(Finance);                 // Admin, Manager (thanh toán, báo cáo công nợ)
    public const string Sales = nameof(Sales);                     // Admin, Manager, Staff (lập / xác nhận đơn bán)
    public const string AdminOnly = nameof(AdminOnly);

    public static void Register(AuthorizationOptions o)
    {
        void Add(string name, params UserRole[] roles) => o.AddPolicy(name, p => p.RequireRole(roles.Select(r => r.ToString())));
        Add(MasterDataWrite, UserRole.Admin, UserRole.Manager, UserRole.Staff);
        Add(MasterDataDelete, UserRole.Admin, UserRole.Manager);
        Add(Purchasing, UserRole.Admin, UserRole.Manager, UserRole.Staff);
        Add(Approver, UserRole.Admin, UserRole.Manager);
        Add(StockOperator, UserRole.Admin, UserRole.Warehouse);
        Add(Finance, UserRole.Admin, UserRole.Manager);
        Add(Sales, UserRole.Admin, UserRole.Manager, UserRole.Staff);
        Add(AdminOnly, UserRole.Admin);
    }
}

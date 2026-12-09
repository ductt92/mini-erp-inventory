using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace MiniErp.Infrastructure.Persistence;

/// <summary>Cho lệnh `dotnet ef migrations add` (không cần chạy API).</summary>
public class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer("Server=localhost,1433;Database=MiniErp;User Id=sa;Password=Your_strong_password1;TrustServerCertificate=True")
            .Options;
        return new AppDbContext(options);
    }
}

using Microsoft.EntityFrameworkCore.Migrations;
using MiniErp.Infrastructure.Persistence;

#nullable disable

namespace MiniErp.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddReportingObjects : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            foreach (var batch in ReportingSql.Batches(ReportingSql.Up))
                migrationBuilder.Sql(batch);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            foreach (var batch in ReportingSql.Batches(ReportingSql.Down))
                migrationBuilder.Sql(batch);
        }
    }
}

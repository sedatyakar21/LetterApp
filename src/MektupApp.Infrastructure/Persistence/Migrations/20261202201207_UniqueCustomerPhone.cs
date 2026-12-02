using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MektupApp.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class UniqueCustomerPhone : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Migration'lar uygulama açılırken çalışır: mevcut veride aynı numaralı birden fazla üye varsa
            // index oluşturulmaz (site açılmaya devam eder; yeni çiftler uygulama kontrolüyle engellenir).
            // Çiftler giderildikten sonra index elle oluşturulabilir.
            migrationBuilder.Sql("""
                IF NOT EXISTS (SELECT 1 FROM [Customers] WHERE [DeletedAt] IS NULL GROUP BY [Phone] HAVING COUNT(*) > 1)
                    CREATE UNIQUE INDEX [IX_Customers_Phone] ON [Customers] ([Phone]) WHERE [DeletedAt] IS NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Customers_Phone' AND object_id = OBJECT_ID('[Customers]'))
                    DROP INDEX [IX_Customers_Phone] ON [Customers];
                """);
        }
    }
}

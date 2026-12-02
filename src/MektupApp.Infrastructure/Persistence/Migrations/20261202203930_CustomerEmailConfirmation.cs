using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MektupApp.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Üyelikte e-posta onayı: kayıt formunu doldurup onay kodu ekranına gelen kişi onaysız üye olarak kaydedilir
    /// (EmailConfirmedAt boş). Mevcut üyelerin tamamı onaylı sayılır (kayıt tarihleriyle doldurulur).
    /// Telefon benzersizliği yalnızca onaylı üyeleri kapsar. Önceki migration'daki gibi, mevcut veride çift numara
    /// varsa index oluşturulmaz (site açılışı çökmesin; yeni çiftleri uygulama kontrolü engeller).
    /// </summary>
    public partial class CustomerEmailConfirmation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Customers_Phone' AND object_id = OBJECT_ID('[Customers]'))
                    DROP INDEX [IX_Customers_Phone] ON [Customers];
                """);

            migrationBuilder.AddColumn<DateTime>(
                name: "EmailConfirmedAt",
                table: "Customers",
                type: "datetime2",
                nullable: true);

            migrationBuilder.Sql("UPDATE [Customers] SET [EmailConfirmedAt] = [CreatedAt] WHERE [EmailConfirmedAt] IS NULL;");

            migrationBuilder.CreateIndex(
                name: "IX_Customers_EmailConfirmedAt",
                table: "Customers",
                column: "EmailConfirmedAt");

            migrationBuilder.Sql("""
                IF NOT EXISTS (SELECT 1 FROM [Customers] WHERE [DeletedAt] IS NULL AND [EmailConfirmedAt] IS NOT NULL
                               GROUP BY [Phone] HAVING COUNT(*) > 1)
                    CREATE UNIQUE INDEX [IX_Customers_Phone] ON [Customers] ([Phone])
                        WHERE [DeletedAt] IS NULL AND [EmailConfirmedAt] IS NOT NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Customers_Phone' AND object_id = OBJECT_ID('[Customers]'))
                    DROP INDEX [IX_Customers_Phone] ON [Customers];
                """);

            migrationBuilder.DropIndex(
                name: "IX_Customers_EmailConfirmedAt",
                table: "Customers");

            migrationBuilder.DropColumn(
                name: "EmailConfirmedAt",
                table: "Customers");

            migrationBuilder.Sql("""
                IF NOT EXISTS (SELECT 1 FROM [Customers] WHERE [DeletedAt] IS NULL GROUP BY [Phone] HAVING COUNT(*) > 1)
                    CREATE UNIQUE INDEX [IX_Customers_Phone] ON [Customers] ([Phone]) WHERE [DeletedAt] IS NULL;
                """);
        }
    }
}

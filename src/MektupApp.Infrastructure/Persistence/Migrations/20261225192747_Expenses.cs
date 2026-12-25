using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace MektupApp.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Expenses : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ExpenseCategories",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ExpenseCategories", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Expenses",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    CategoryId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Description = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    VatRate = table.Column<decimal>(type: "decimal(5,4)", precision: 5, scale: 4, nullable: false),
                    VatAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Supplier = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    DocumentNo = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    PaymentMethod = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    Note = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    AttachmentKey = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    AttachmentName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedBy = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UpdatedBy = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Expenses", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Expenses_ExpenseCategories_CategoryId",
                        column: x => x.CategoryId,
                        principalTable: "ExpenseCategories",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                table: "ExpenseCategories",
                columns: new[] { "Id", "CreatedAt", "IsActive", "Name" },
                values: new object[,]
                {
                    { new Guid("e8e05e00-0000-0000-0000-000000000001"), new DateTime(2026, 12, 25, 0, 0, 0, 0, DateTimeKind.Utc), true, "Kâğıt ve baskı malzemesi" },
                    { new Guid("e8e05e00-0000-0000-0000-000000000002"), new DateTime(2026, 12, 25, 0, 0, 0, 0, DateTimeKind.Utc), true, "Zarf" },
                    { new Guid("e8e05e00-0000-0000-0000-000000000003"), new DateTime(2026, 12, 25, 0, 0, 0, 0, DateTimeKind.Utc), true, "Fotoğraf baskısı" },
                    { new Guid("e8e05e00-0000-0000-0000-000000000004"), new DateTime(2026, 12, 25, 0, 0, 0, 0, DateTimeKind.Utc), true, "Koku" },
                    { new Guid("e8e05e00-0000-0000-0000-000000000005"), new DateTime(2026, 12, 25, 0, 0, 0, 0, DateTimeKind.Utc), true, "PTT / kargo ücreti" },
                    { new Guid("e8e05e00-0000-0000-0000-000000000006"), new DateTime(2026, 12, 25, 0, 0, 0, 0, DateTimeKind.Utc), true, "Kira" },
                    { new Guid("e8e05e00-0000-0000-0000-000000000007"), new DateTime(2026, 12, 25, 0, 0, 0, 0, DateTimeKind.Utc), true, "Elektrik / su / internet" },
                    { new Guid("e8e05e00-0000-0000-0000-000000000008"), new DateTime(2026, 12, 25, 0, 0, 0, 0, DateTimeKind.Utc), true, "Personel" },
                    { new Guid("e8e05e00-0000-0000-0000-000000000009"), new DateTime(2026, 12, 25, 0, 0, 0, 0, DateTimeKind.Utc), true, "Reklam / pazarlama" },
                    { new Guid("e8e05e00-0000-0000-0000-000000000010"), new DateTime(2026, 12, 25, 0, 0, 0, 0, DateTimeKind.Utc), true, "Yazılım / sunucu / SMS" },
                    { new Guid("e8e05e00-0000-0000-0000-000000000011"), new DateTime(2026, 12, 25, 0, 0, 0, 0, DateTimeKind.Utc), true, "Ödeme komisyonu" },
                    { new Guid("e8e05e00-0000-0000-0000-000000000012"), new DateTime(2026, 12, 25, 0, 0, 0, 0, DateTimeKind.Utc), true, "Muhasebe / vergi" },
                    { new Guid("e8e05e00-0000-0000-0000-000000000013"), new DateTime(2026, 12, 25, 0, 0, 0, 0, DateTimeKind.Utc), true, "Diğer" }
                });

            migrationBuilder.CreateIndex(
                name: "IX_ExpenseCategories_Name",
                table: "ExpenseCategories",
                column: "Name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Expenses_CategoryId",
                table: "Expenses",
                column: "CategoryId");

            migrationBuilder.CreateIndex(
                name: "IX_Expenses_Date",
                table: "Expenses",
                column: "Date");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Expenses");

            migrationBuilder.DropTable(
                name: "ExpenseCategories");
        }
    }
}

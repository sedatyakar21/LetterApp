using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace MektupApp.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class LetterColors : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "LetterColors",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Kind = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Code = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Hex = table.Column<string>(type: "nvarchar(7)", maxLength: 7, nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LetterColors", x => x.Id);
                });

            migrationBuilder.InsertData(
                table: "LetterColors",
                columns: new[] { "Id", "Code", "CreatedAt", "Hex", "IsDeleted", "Kind", "Name", "SortOrder", "UpdatedAt" },
                values: new object[,]
                {
                    { new Guid("c0104000-0000-0000-0000-000000000001"), "White", new DateTime(2026, 12, 5, 0, 0, 0, 0, DateTimeKind.Utc), "#ffffff", false, "Paper", "Beyaz", 1, new DateTime(2026, 12, 5, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { new Guid("c0104000-0000-0000-0000-000000000002"), "Cream", new DateTime(2026, 12, 5, 0, 0, 0, 0, DateTimeKind.Utc), "#fbf3df", false, "Paper", "Krem", 2, new DateTime(2026, 12, 5, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { new Guid("c0104000-0000-0000-0000-000000000003"), "Pink", new DateTime(2026, 12, 5, 0, 0, 0, 0, DateTimeKind.Utc), "#fde4ea", false, "Paper", "Pembe", 3, new DateTime(2026, 12, 5, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { new Guid("c0104000-0000-0000-0000-000000000004"), "Blue", new DateTime(2026, 12, 5, 0, 0, 0, 0, DateTimeKind.Utc), "#e3eefb", false, "Paper", "Mavi", 4, new DateTime(2026, 12, 5, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { new Guid("c0104000-0000-0000-0000-000000000005"), "Green", new DateTime(2026, 12, 5, 0, 0, 0, 0, DateTimeKind.Utc), "#e5f4e3", false, "Paper", "Yeşil", 5, new DateTime(2026, 12, 5, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { new Guid("c0104000-0000-0000-0000-000000000011"), "White", new DateTime(2026, 12, 5, 0, 0, 0, 0, DateTimeKind.Utc), "#ffffff", false, "Envelope", "Beyaz", 1, new DateTime(2026, 12, 5, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { new Guid("c0104000-0000-0000-0000-000000000012"), "Kraft", new DateTime(2026, 12, 5, 0, 0, 0, 0, DateTimeKind.Utc), "#d2b48c", false, "Envelope", "Kraft", 2, new DateTime(2026, 12, 5, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { new Guid("c0104000-0000-0000-0000-000000000013"), "Red", new DateTime(2026, 12, 5, 0, 0, 0, 0, DateTimeKind.Utc), "#b8323f", false, "Envelope", "Kırmızı", 3, new DateTime(2026, 12, 5, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { new Guid("c0104000-0000-0000-0000-000000000014"), "Navy", new DateTime(2026, 12, 5, 0, 0, 0, 0, DateTimeKind.Utc), "#1f2f55", false, "Envelope", "Lacivert", 4, new DateTime(2026, 12, 5, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { new Guid("c0104000-0000-0000-0000-000000000015"), "Pink", new DateTime(2026, 12, 5, 0, 0, 0, 0, DateTimeKind.Utc), "#f4b6c6", false, "Envelope", "Pembe", 5, new DateTime(2026, 12, 5, 0, 0, 0, 0, DateTimeKind.Utc) }
                });

            migrationBuilder.CreateIndex(
                name: "IX_LetterColors_Kind_Code",
                table: "LetterColors",
                columns: new[] { "Kind", "Code" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "LetterColors");
        }
    }
}

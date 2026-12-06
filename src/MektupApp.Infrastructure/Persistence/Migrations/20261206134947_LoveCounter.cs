using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MektupApp.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class LoveCounter : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "LoveCounters",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CustomerId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Date = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Mode = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    TopText = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true),
                    BottomText = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true),
                    TopEmoji = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: true),
                    BottomEmoji = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: true),
                    ImageKey = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LoveCounters", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_LoveCounters_CustomerId",
                table: "LoveCounters",
                column: "CustomerId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "LoveCounters");
        }
    }
}

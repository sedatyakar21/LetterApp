using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MektupApp.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class LetterInvoices : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "LetterInvoices",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    LetterId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StorageKey = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    OriginalFileName = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: false),
                    AddedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LetterInvoices", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LetterInvoices_Letters_LetterId",
                        column: x => x.LetterId,
                        principalTable: "Letters",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_LetterInvoices_LetterId",
                table: "LetterInvoices",
                column: "LetterId");

            // "Fatura eklendi" anlık bildirimi mevcut ayarlarda da açık başlasın (NotificationType.InvoiceAdded = 2048).
            migrationBuilder.Sql("UPDATE [NotificationSettings] SET [PushTypes] = [PushTypes] | 2048");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("UPDATE [NotificationSettings] SET [PushTypes] = [PushTypes] & ~2048");

            migrationBuilder.DropTable(
                name: "LetterInvoices");
        }
    }
}

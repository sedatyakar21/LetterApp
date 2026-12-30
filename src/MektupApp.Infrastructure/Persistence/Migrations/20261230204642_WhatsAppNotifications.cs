using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MektupApp.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class WhatsAppNotifications : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "WhatsAppTypes",
                table: "NotificationSettings",
                type: "int",
                nullable: false,
                defaultValue: 0);

            // Var olan ayar kaydında teslim bildirimi (LetterDelivered = 8) "önce anlık, yoksa WhatsApp" ile başlar.
            migrationBuilder.Sql("UPDATE NotificationSettings SET WhatsAppTypes = 8");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "WhatsAppTypes",
                table: "NotificationSettings");
        }
    }
}

using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MektupApp.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AdminNotifications : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "AdminEmails",
                table: "NotificationSettings",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "AdminTypes",
                table: "NotificationSettings",
                type: "int",
                nullable: false,
                defaultValue: 0);

            // Var olan ayar kaydında yönetici bildirimleri açık başlar: yeni üyelik (128) + yeni sipariş (256), info@ adresine.
            migrationBuilder.Sql("UPDATE NotificationSettings SET AdminTypes = 384, AdminEmails = N'info@bimektubum.com'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AdminEmails",
                table: "NotificationSettings");

            migrationBuilder.DropColumn(
                name: "AdminTypes",
                table: "NotificationSettings");
        }
    }
}

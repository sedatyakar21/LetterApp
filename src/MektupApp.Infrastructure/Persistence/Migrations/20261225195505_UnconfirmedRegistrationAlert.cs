using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MektupApp.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class UnconfirmedRegistrationAlert : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Günlük onaysız üyelik raporu (512) kaldırıldı; yerine kişi başına 2 dakika sonra giden uyarı (8192) açılır.
            migrationBuilder.Sql("UPDATE NotificationSettings SET AdminTypes = (AdminTypes & ~512) | 8192;");
            // Kaldırılan şablonun yönetimde düzenlenmiş hâli (anahtar metin olarak saklanır; artık enum'da yok).
            migrationBuilder.Sql("DELETE FROM EmailTemplates WHERE [Key] = 'AdminUnconfirmedDaily';");

            migrationBuilder.DropColumn(
                name: "UnconfirmedReportHour",
                table: "NotificationSettings");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "UnconfirmedReportHour",
                table: "NotificationSettings",
                type: "int",
                nullable: false,
                defaultValue: 9);

            migrationBuilder.Sql("UPDATE NotificationSettings SET AdminTypes = (AdminTypes & ~8192) | 512;");
        }
    }
}

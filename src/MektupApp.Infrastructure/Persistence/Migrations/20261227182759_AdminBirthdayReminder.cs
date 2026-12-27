using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MektupApp.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AdminBirthdayReminder : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "BirthdayReminderHour",
                table: "NotificationSettings",
                type: "int",
                nullable: false,
                defaultValue: 9);

            // Doğum günü hatırlatması var olan ayarda da açık başlar.
            migrationBuilder.Sql("UPDATE NotificationSettings SET AdminTypes = AdminTypes | 16384;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("UPDATE NotificationSettings SET AdminTypes = AdminTypes & ~16384;");

            migrationBuilder.DropColumn(
                name: "BirthdayReminderHour",
                table: "NotificationSettings");
        }
    }
}

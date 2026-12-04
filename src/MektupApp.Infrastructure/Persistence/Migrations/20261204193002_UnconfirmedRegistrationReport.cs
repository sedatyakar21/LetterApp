using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MektupApp.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class UnconfirmedRegistrationReport : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "UnconfirmedReportHour",
                table: "NotificationSettings",
                type: "int",
                nullable: false,
                defaultValue: 9);

            // Var olan ayarda günlük onaysız üyelik raporu (AdminUnconfirmedDaily = 512) açık başlar.
            migrationBuilder.Sql("UPDATE [NotificationSettings] SET [AdminTypes] = [AdminTypes] | 512");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "UnconfirmedReportHour",
                table: "NotificationSettings");
        }
    }
}

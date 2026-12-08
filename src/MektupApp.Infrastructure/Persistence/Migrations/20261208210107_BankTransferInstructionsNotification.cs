using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MektupApp.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Müşteriye "Havale bilgileri" bildirimi (NotificationType.BankTransferInstructions = 4096): mevcut ayarlarda
    /// e-posta ve anlık bildirim açılır (SMS kanalı bu türde yoktur).
    /// </summary>
    public partial class BankTransferInstructionsNotification : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("UPDATE [NotificationSettings] SET [EmailTypes] = [EmailTypes] | 4096, [PushTypes] = [PushTypes] | 4096");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("UPDATE [NotificationSettings] SET [EmailTypes] = [EmailTypes] & ~4096, [PushTypes] = [PushTypes] & ~4096, [SmsTypes] = [SmsTypes] & ~4096");
        }
    }
}

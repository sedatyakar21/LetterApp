using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MektupApp.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class OrderConfirmations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "AcceptedConfirmations",
                table: "Letters",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ConfirmationsAcceptedAt",
                table: "Letters",
                type: "datetime2",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "OrderConfirmations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Text = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    Audience = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OrderConfirmations", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_OrderConfirmations_IsActive_SortOrder",
                table: "OrderConfirmations",
                columns: new[] { "IsActive", "SortOrder" });

            // Başlangıç maddeleri (Yönetim → Sipariş Onayları'ndan düzenlenir / silinir).
            var now = new DateTime(2026, 12, 10, 0, 0, 0, DateTimeKind.Utc);
            object[,] seed =
            {
                { "0c0f1a00-0000-0000-0000-000000000001", "Alıcının adını, soyadını ve adresini eksiksiz ve doğru yazdığımı onaylıyorum.", null, 10 },
                { "0c0f1a00-0000-0000-0000-000000000002", "Mektubumu ve siparişimin tüm ayrıntılarını kontrol ettim; ödemeden sonra değişiklik yapılamayacağını biliyorum.", null, 20 },
                { "0c0f1a00-0000-0000-0000-000000000003", "Mektubum bana özel hazırlandığı için basıma alındıktan sonra iptal ve iade yapılamayacağını biliyorum.", null, 30 },
                { "0c0f1a00-0000-0000-0000-000000000004", "Mektubumun PTT tarafından teslim edileceğini ve teslim süresinin PTT'ye bağlı olduğunu biliyorum.", null, 40 },
                { "0c0f1a00-0000-0000-0000-000000000005", "Askerin birlik bilgilerini (tugay, tabur, bölük vb.) eksiksiz yazdığımı onaylıyorum.", "Soldier", 10 },
                { "0c0f1a00-0000-0000-0000-000000000006", "Bazı birliklerin mektup kabul etmeyebileceğini; bu durumda mektubun yazdığım iade adresine geri gönderilebileceğini biliyorum.", "Soldier", 20 },
                { "0c0f1a00-0000-0000-0000-000000000007", "Cezaevinin adını ve alıcının adını, soyadını resmi kayıtlardaki gibi yazdığımı onaylıyorum.", "Inmate", 10 },
                { "0c0f1a00-0000-0000-0000-000000000008", "Mektubun ve eklerinin cezaevi idaresince incelenebileceğini; kurum kurallarına uymayan içerik veya eklerin alıcıya verilmeyebileceğini biliyorum.", "Inmate", 20 },
            };
            for (var i = 0; i < seed.GetLength(0); i++)
                migrationBuilder.InsertData(
                    table: "OrderConfirmations",
                    columns: new[] { "Id", "Text", "Audience", "IsActive", "SortOrder", "CreatedAt", "UpdatedAt" },
                    values: new object[] { new Guid((string)seed[i, 0]), seed[i, 1], seed[i, 2], true, seed[i, 3], now, now });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "OrderConfirmations");

            migrationBuilder.DropColumn(
                name: "AcceptedConfirmations",
                table: "Letters");

            migrationBuilder.DropColumn(
                name: "ConfirmationsAcceptedAt",
                table: "Letters");
        }
    }
}

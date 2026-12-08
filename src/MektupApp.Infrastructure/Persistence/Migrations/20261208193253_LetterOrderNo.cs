using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MektupApp.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class LetterOrderNo : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "OrderNo",
                table: "Letters",
                type: "varchar(8)",
                unicode: false,
                maxLength: 8,
                nullable: false,
                defaultValue: "");

            // Eski siparişler bugüne kadar ekranda gösterilen numarayı korur: kimliğin ilk 8 karakteri, büyük harf (ör. 04F731B2).
            migrationBuilder.Sql("UPDATE [Letters] SET [OrderNo] = UPPER(LEFT(CONVERT(varchar(36), [Id]), 8)) WHERE [OrderNo] = ''");

            migrationBuilder.CreateIndex(
                name: "IX_Letters_OrderNo",
                table: "Letters",
                column: "OrderNo",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Letters_OrderNo",
                table: "Letters");

            migrationBuilder.DropColumn(
                name: "OrderNo",
                table: "Letters");
        }
    }
}

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MektupApp.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DeletedAccountFingerprints : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "PreviousCustomerId",
                table: "Customers",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "PreviousMemberSince",
                table: "Customers",
                type: "date",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "DeletedAccountFingerprints",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Kind = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    Hash = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    DeletedCustomerId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ExpiresAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DeletedAccountFingerprints", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Customers_PreviousCustomerId",
                table: "Customers",
                column: "PreviousCustomerId");

            migrationBuilder.CreateIndex(
                name: "IX_DeletedAccountFingerprints_DeletedCustomerId",
                table: "DeletedAccountFingerprints",
                column: "DeletedCustomerId");

            migrationBuilder.CreateIndex(
                name: "IX_DeletedAccountFingerprints_ExpiresAt",
                table: "DeletedAccountFingerprints",
                column: "ExpiresAt");

            migrationBuilder.CreateIndex(
                name: "IX_DeletedAccountFingerprints_Hash",
                table: "DeletedAccountFingerprints",
                column: "Hash");

            migrationBuilder.AddForeignKey(
                name: "FK_Customers_Customers_PreviousCustomerId",
                table: "Customers",
                column: "PreviousCustomerId",
                principalTable: "Customers",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Customers_Customers_PreviousCustomerId",
                table: "Customers");

            migrationBuilder.DropTable(
                name: "DeletedAccountFingerprints");

            migrationBuilder.DropIndex(
                name: "IX_Customers_PreviousCustomerId",
                table: "Customers");

            migrationBuilder.DropColumn(
                name: "PreviousCustomerId",
                table: "Customers");

            migrationBuilder.DropColumn(
                name: "PreviousMemberSince",
                table: "Customers");
        }
    }
}

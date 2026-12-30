using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MektupApp.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SongRequests : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "SongRequest",
                table: "PricingSettings",
                type: "decimal(10,2)",
                precision: 10,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<bool>(
                name: "SongRequestEnabled",
                table: "PricingSettings",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "SongAirAt",
                table: "Letters",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SongArtist",
                table: "Letters",
                type: "nvarchar(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "SongForwardAt",
                table: "Letters",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SongMessage",
                table: "Letters",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SongProgramName",
                table: "Letters",
                type: "nvarchar(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SongRadioId",
                table: "Letters",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SongRadioName",
                table: "Letters",
                type: "nvarchar(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SongRequestNote",
                table: "Letters",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "SongRequestProcessedAt",
                table: "Letters",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SongRequestStatus",
                table: "Letters",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "None");

            migrationBuilder.AddColumn<string>(
                name: "SongTitle",
                table: "Letters",
                type: "nvarchar(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "RadioStations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    WhatsAppPhone = table.Column<string>(type: "varchar(10)", unicode: false, maxLength: 10, nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    ForwardLeadMinutes = table.Column<int>(type: "int", nullable: false),
                    Schedule = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RadioStations", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Letters_SongRequestStatus",
                table: "Letters",
                column: "SongRequestStatus");

            migrationBuilder.CreateIndex(
                name: "IX_RadioStations_IsActive_SortOrder",
                table: "RadioStations",
                columns: new[] { "IsActive", "SortOrder" });

            migrationBuilder.CreateIndex(
                name: "IX_RadioStations_Name",
                table: "RadioStations",
                column: "Name",
                unique: true);

            // Var olan yönetici bildirim ayarlarında "Radyo istek parça" e-postası açık başlar.
            migrationBuilder.Sql("UPDATE NotificationSettings SET AdminTypes = AdminTypes | 32768");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "RadioStations");

            migrationBuilder.DropIndex(
                name: "IX_Letters_SongRequestStatus",
                table: "Letters");

            migrationBuilder.DropColumn(
                name: "SongRequest",
                table: "PricingSettings");

            migrationBuilder.DropColumn(
                name: "SongRequestEnabled",
                table: "PricingSettings");

            migrationBuilder.DropColumn(
                name: "SongAirAt",
                table: "Letters");

            migrationBuilder.DropColumn(
                name: "SongArtist",
                table: "Letters");

            migrationBuilder.DropColumn(
                name: "SongForwardAt",
                table: "Letters");

            migrationBuilder.DropColumn(
                name: "SongMessage",
                table: "Letters");

            migrationBuilder.DropColumn(
                name: "SongProgramName",
                table: "Letters");

            migrationBuilder.DropColumn(
                name: "SongRadioId",
                table: "Letters");

            migrationBuilder.DropColumn(
                name: "SongRadioName",
                table: "Letters");

            migrationBuilder.DropColumn(
                name: "SongRequestNote",
                table: "Letters");

            migrationBuilder.DropColumn(
                name: "SongRequestProcessedAt",
                table: "Letters");

            migrationBuilder.DropColumn(
                name: "SongRequestStatus",
                table: "Letters");

            migrationBuilder.DropColumn(
                name: "SongTitle",
                table: "Letters");
        }
    }
}

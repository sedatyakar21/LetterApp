using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MektupApp.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AppUpdateSettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "AndroidLatestVersion",
                table: "SeoSettings",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AndroidMinVersion",
                table: "SeoSettings",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AppUpdateMessage",
                table: "SeoSettings",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "IosLatestVersion",
                table: "SeoSettings",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "IosMinVersion",
                table: "SeoSettings",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AndroidLatestVersion",
                table: "SeoSettings");

            migrationBuilder.DropColumn(
                name: "AndroidMinVersion",
                table: "SeoSettings");

            migrationBuilder.DropColumn(
                name: "AppUpdateMessage",
                table: "SeoSettings");

            migrationBuilder.DropColumn(
                name: "IosLatestVersion",
                table: "SeoSettings");

            migrationBuilder.DropColumn(
                name: "IosMinVersion",
                table: "SeoSettings");
        }
    }
}

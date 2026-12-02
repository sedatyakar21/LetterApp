using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MektupApp.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SeoSettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "SeoDescription",
                table: "BlogPosts",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SeoTitle",
                table: "BlogPosts",
                type: "nvarchar(70)",
                maxLength: 70,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "SeoSettings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SiteName = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    DefaultDescription = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    Keywords = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    ShareImageKey = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    GoogleVerification = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    BingVerification = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    YandexVerification = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    AllowIndexing = table.Column<bool>(type: "bit", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedBy = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    Facebook = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    Instagram = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    LinkedIn = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    TikTok = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    X = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    YouTube = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    Pages = table.Column<string>(type: "nvarchar(max)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SeoSettings", x => x.Id);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SeoSettings");

            migrationBuilder.DropColumn(
                name: "SeoDescription",
                table: "BlogPosts");

            migrationBuilder.DropColumn(
                name: "SeoTitle",
                table: "BlogPosts");
        }
    }
}

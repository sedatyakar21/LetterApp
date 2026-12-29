using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MektupApp.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AcquisitionChannelOptions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AcquisitionChannels",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Key = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AcquisitionChannels", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AcquisitionChannels_Key",
                table: "AcquisitionChannels",
                column: "Key",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AcquisitionChannels_Name",
                table: "AcquisitionChannels",
                column: "Name",
                unique: true);

            // Önceki sabit liste: kodlar üyelerde saklanan değerlerle aynı, böylece mevcut üyeler değişmeden eşleşir.
            migrationBuilder.Sql("""
                INSERT INTO AcquisitionChannels (Id, [Key], Name, IsActive, SortOrder, CreatedAt, UpdatedAt) VALUES
                ('ac900000-0000-0000-0000-000000000001', 'SocialMedia', N'Sosyal medya', 1, 10, SYSUTCDATETIME(), SYSUTCDATETIME()),
                ('ac900000-0000-0000-0000-000000000002', 'Radio',       N'Radyo',        1, 20, SYSUTCDATETIME(), SYSUTCDATETIME()),
                ('ac900000-0000-0000-0000-000000000003', 'Friend',      N'Arkadaş',      1, 30, SYSUTCDATETIME(), SYSUTCDATETIME()),
                ('ac900000-0000-0000-0000-000000000004', 'Other',       N'Diğer',        1, 40, SYSUTCDATETIME(), SYSUTCDATETIME());
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AcquisitionChannels");
        }
    }
}

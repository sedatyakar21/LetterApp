using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MektupApp.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CalendarOffer : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "Calendar",
                table: "PricingSettings",
                type: "decimal(10,2)",
                precision: 10,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "CalendarDescription",
                table: "PricingSettings",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "CalendarEnabled",
                table: "PricingSettings",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "CalendarFreeMinExtras",
                table: "PricingSettings",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "CalendarPreviewKey",
                table: "PricingSettings",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CalendarPrintFileName",
                table: "PricingSettings",
                type: "nvarchar(260)",
                maxLength: 260,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CalendarPrintKey",
                table: "PricingSettings",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CalendarTitle",
                table: "PricingSettings",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "CalendarUpdatedAt",
                table: "PricingSettings",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "WithCalendar",
                table: "Letters",
                type: "bit",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Calendar",
                table: "PricingSettings");

            migrationBuilder.DropColumn(
                name: "CalendarDescription",
                table: "PricingSettings");

            migrationBuilder.DropColumn(
                name: "CalendarEnabled",
                table: "PricingSettings");

            migrationBuilder.DropColumn(
                name: "CalendarFreeMinExtras",
                table: "PricingSettings");

            migrationBuilder.DropColumn(
                name: "CalendarPreviewKey",
                table: "PricingSettings");

            migrationBuilder.DropColumn(
                name: "CalendarPrintFileName",
                table: "PricingSettings");

            migrationBuilder.DropColumn(
                name: "CalendarPrintKey",
                table: "PricingSettings");

            migrationBuilder.DropColumn(
                name: "CalendarTitle",
                table: "PricingSettings");

            migrationBuilder.DropColumn(
                name: "CalendarUpdatedAt",
                table: "PricingSettings");

            migrationBuilder.DropColumn(
                name: "WithCalendar",
                table: "Letters");
        }
    }
}

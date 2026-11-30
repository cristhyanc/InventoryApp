using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventory.Infrastructure.Migrations
{
    /// <summary>
    /// The Dashboard sales history reminder's two set-once facts (issue #1354): six nullable columns
    /// on <c>Businesses</c> - when the first Nayax sales file import fully succeeded and who ran it,
    /// and when the reminder was dismissed and by whom. Additive only, with no data change and no
    /// backfill: every existing business reads both facts as not recorded, so it sees the reminder
    /// once and can dismiss it (decided on the issue, 17 November 2026).
    ///
    /// <para>It also adds <c>NayaxSalesHistoryImportJobs.CreditsFirstSalesImport</c>, <c>false</c> on
    /// every existing job: a background history import that finished before this release is never
    /// credited as the first import later. Only a completion recorded from now on sets it.</para>
    /// </summary>
    public partial class AddSalesHistoryReminderFacts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Every job that exists before this migration finished before the first-import fact did,
            // so it is never credited (no backfill); a completion recorded from now on sets it.
            migrationBuilder.AddColumn<bool>(
                name: "CreditsFirstSalesImport",
                table: "NayaxSalesHistoryImportJobs",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "FirstSalesImportAtUtc",
                table: "Businesses",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FirstSalesImportByDirectoryTenantId",
                table: "Businesses",
                type: "TEXT",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FirstSalesImportByObjectId",
                table: "Businesses",
                type: "TEXT",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "SalesImportReminderDismissedAtUtc",
                table: "Businesses",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SalesImportReminderDismissedByDirectoryTenantId",
                table: "Businesses",
                type: "TEXT",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SalesImportReminderDismissedByObjectId",
                table: "Businesses",
                type: "TEXT",
                maxLength: 100,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // EF's SQLite provider refuses DropColumn; SQLite 3.35+ drops a plain nullable column
            // itself, the same way the other additive migrations here are reversed.
            migrationBuilder.Sql("ALTER TABLE \"NayaxSalesHistoryImportJobs\" DROP COLUMN \"CreditsFirstSalesImport\";");
            migrationBuilder.Sql("ALTER TABLE \"Businesses\" DROP COLUMN \"FirstSalesImportAtUtc\";");
            migrationBuilder.Sql("ALTER TABLE \"Businesses\" DROP COLUMN \"FirstSalesImportByDirectoryTenantId\";");
            migrationBuilder.Sql("ALTER TABLE \"Businesses\" DROP COLUMN \"FirstSalesImportByObjectId\";");
            migrationBuilder.Sql("ALTER TABLE \"Businesses\" DROP COLUMN \"SalesImportReminderDismissedAtUtc\";");
            migrationBuilder.Sql("ALTER TABLE \"Businesses\" DROP COLUMN \"SalesImportReminderDismissedByDirectoryTenantId\";");
            migrationBuilder.Sql("ALTER TABLE \"Businesses\" DROP COLUMN \"SalesImportReminderDismissedByObjectId\";");
        }
    }
}

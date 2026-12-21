using System;
using Inventory.Infrastructure.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventory.Infrastructure.Migrations
{
    /// <inheritdoc />
    /// <remarks>
    /// <para><strong>Why this migration carries its attributes here rather than in a
    /// <c>.Designer.cs</c> beside it.</strong> The agent invocation that wrote it could not run
    /// <c>dotnet ef migrations add</c> - its permitted command set holds no .NET SDK at all - and
    /// could not copy the 4,589-line generated model snapshot of the previous migration into a new
    /// designer file either, so the <c>[DbContext]</c>/<c>[Migration]</c> pair EF Core discovers a
    /// migration by is declared on the class and no target model is built.</para>
    ///
    /// <para>That is safe for <em>these</em> operations and is verified by
    /// <c>AddFeedbackInboxMigrationTests</c>, which migrates a real database up, through from empty,
    /// and back down again: <c>Up</c> is additive DDL (two column additions with constant defaults,
    /// one new table, three indexes) that the SQLite generator resolves from the operations' own
    /// declared types, and EF generates a <c>Down</c> from the <em>previous</em> migration's
    /// recorded model, which is complete. A later migration regenerated with the SDK gets its
    /// designer in the usual way; see the pull request for the suggested follow-up of regenerating
    /// this one.</para>
    /// </remarks>
    [DbContext(typeof(AppDbContext))]
    [Migration("20261221041500_AddFeedbackInbox")]
    public partial class AddFeedbackInbox : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Additive (issue #1413): two columns on the existing feedback and one new table beside
            // it. Every submission the anonymous routes have already stored is preserved; none is
            // rewritten beyond the two new columns' backfill below.

            // The revision the operator inbox's writes present and compare. Every existing
            // submission starts at 1 - the value the column default backfills them with, and the
            // value CustomerFeedbackItem.Revision gives a new row - so the first write of an
            // existing item presents 1 like every other.
            migrationBuilder.AddColumn<int>(
                name: "Revision",
                table: "CustomerFeedback",
                type: "INTEGER",
                nullable: false,
                defaultValue: 1);

            // Null for every existing row, which is exactly right: no operator has moved any of them
            // on, because nothing could until this change.
            migrationBuilder.AddColumn<DateTime>(
                name: "StatusChangedAtUtc",
                table: "CustomerFeedback",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "CustomerFeedbackNotes",
                columns: table => new
                {
                    Id = table.Column<long>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    BusinessId = table.Column<int>(type: "INTEGER", nullable: false),
                    FeedbackId = table.Column<long>(type: "INTEGER", nullable: false),
                    Note = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: false),
                    AuthorDirectoryTenantId = table.Column<string>(type: "TEXT", nullable: false),
                    AuthorObjectId = table.Column<string>(type: "TEXT", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CustomerFeedbackNotes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CustomerFeedbackNotes_CustomerFeedback_FeedbackId",
                        column: x => x.FeedbackId,
                        principalTable: "CustomerFeedback",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CustomerFeedbackNotes_BusinessId",
                table: "CustomerFeedbackNotes",
                column: "BusinessId");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerFeedbackNotes_BusinessId_FeedbackId_CreatedAtUtc",
                table: "CustomerFeedbackNotes",
                columns: new[] { "BusinessId", "FeedbackId", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_CustomerFeedbackNotes_FeedbackId",
                table: "CustomerFeedbackNotes",
                column: "FeedbackId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Rolling back drops the operator's private notes and forgets the status instants, and
            // leaves every customer submission exactly as it was.
            migrationBuilder.DropTable(
                name: "CustomerFeedbackNotes");

            migrationBuilder.DropColumn(
                name: "Revision",
                table: "CustomerFeedback");

            migrationBuilder.DropColumn(
                name: "StatusChangedAtUtc",
                table: "CustomerFeedback");
        }
    }
}

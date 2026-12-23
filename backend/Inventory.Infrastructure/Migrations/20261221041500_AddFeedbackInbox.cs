using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventory.Infrastructure.Migrations
{
    /// <inheritdoc />
    /// <remarks>
    /// <para>This migration was first written without a <c>.Designer.cs</c>: the agent invocation
    /// that wrote it had no .NET SDK, so it declared its <c>[DbContext]</c>/<c>[Migration]</c>
    /// attributes inline and built no target model. The attributes and target model now live in
    /// <c>20261221041500_AddFeedbackInbox.Designer.cs</c>, taken from the model snapshot this
    /// migration's own commit recorded. Rolling back needs a model: SQLite cannot drop a column in
    /// place, so EF Core rebuilds <c>CustomerFeedback</c> from the previous migration's target
    /// model, which <c>20261218090000_AddSiteCommissionAgreementPaidTo.Designer.cs</c> now supplies.
    /// <c>AddFeedbackInboxMigrationTests</c> migrates a real database up, through from empty, and
    /// back down again.</para>
    /// </remarks>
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

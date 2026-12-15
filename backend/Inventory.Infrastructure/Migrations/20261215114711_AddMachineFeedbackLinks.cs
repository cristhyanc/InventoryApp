using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventory.Infrastructure.Migrations
{
    /// <summary>
    /// The customer feedback links of issue #1411: one additive table, <c>MachineFeedbackLinks</c>,
    /// with its central business index, a unique token digest per business, at most one current
    /// (not retired) link per machine, and the composite <c>(BusinessId, MachineId)</c> key against
    /// <c>Machines</c>, cascading on delete. No existing row is read or changed and nothing is
    /// backfilled: every machine starts with no link, which is "off". Each row keeps its lifecycle
    /// instants in UTC (created, rotated, last disabled, retired, last changed). Rolling back drops
    /// the table, which loses only links (and so stops every printed sticker working).
    /// </summary>
    public partial class AddMachineFeedbackLinks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "MachineFeedbackLinks",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    BusinessId = table.Column<int>(type: "INTEGER", nullable: false),
                    MachineId = table.Column<long>(type: "INTEGER", nullable: false),
                    Token = table.Column<string>(type: "TEXT", maxLength: 43, nullable: true),
                    TokenHash = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    PublicLabel = table.Column<string>(type: "TEXT", maxLength: 80, nullable: false),
                    IsEnabled = table.Column<bool>(type: "INTEGER", nullable: false),
                    Revision = table.Column<int>(type: "INTEGER", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    RotatedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: true),
                    DisabledAtUtc = table.Column<DateTime>(type: "TEXT", nullable: true),
                    ChangedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    RetiredAtUtc = table.Column<DateTime>(type: "TEXT", nullable: true),
                    ChangedByDirectoryTenantId = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    ChangedByObjectId = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MachineFeedbackLinks", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MachineFeedbackLinks_Machines_BusinessId_MachineId",
                        columns: x => new { x.BusinessId, x.MachineId },
                        principalTable: "Machines",
                        principalColumns: new[] { "BusinessId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MachineFeedbackLinks_BusinessId",
                table: "MachineFeedbackLinks",
                column: "BusinessId");

            migrationBuilder.CreateIndex(
                name: "IX_MachineFeedbackLinks_BusinessId_MachineId",
                table: "MachineFeedbackLinks",
                columns: new[] { "BusinessId", "MachineId" },
                unique: true,
                filter: "\"RetiredAtUtc\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_MachineFeedbackLinks_BusinessId_TokenHash",
                table: "MachineFeedbackLinks",
                columns: new[] { "BusinessId", "TokenHash" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MachineFeedbackLinks");
        }
    }
}

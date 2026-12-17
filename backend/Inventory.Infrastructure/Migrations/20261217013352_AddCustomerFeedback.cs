using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventory.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddCustomerFeedback : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CustomerFeedback",
                columns: table => new
                {
                    Id = table.Column<long>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    BusinessId = table.Column<int>(type: "INTEGER", nullable: false),
                    MachineId = table.Column<long>(type: "INTEGER", nullable: false),
                    LinkId = table.Column<int>(type: "INTEGER", nullable: false),
                    ClientRequestId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Category = table.Column<int>(type: "INTEGER", nullable: false),
                    Message = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: false),
                    Rating = table.Column<int>(type: "INTEGER", nullable: true),
                    SelectionCode = table.Column<string>(type: "TEXT", maxLength: 20, nullable: true),
                    ProductName = table.Column<string>(type: "TEXT", maxLength: 120, nullable: true),
                    ReplyEmail = table.Column<string>(type: "TEXT", maxLength: 254, nullable: true),
                    ReceivedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    Status = table.Column<int>(type: "INTEGER", nullable: false),
                    ResolvedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CustomerFeedback", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CustomerFeedback_MachineFeedbackLinks_LinkId",
                        column: x => x.LinkId,
                        principalTable: "MachineFeedbackLinks",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CustomerFeedback_Machines_BusinessId_MachineId",
                        columns: x => new { x.BusinessId, x.MachineId },
                        principalTable: "Machines",
                        principalColumns: new[] { "BusinessId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CustomerFeedback_BusinessId",
                table: "CustomerFeedback",
                column: "BusinessId");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerFeedback_BusinessId_LinkId_ClientRequestId",
                table: "CustomerFeedback",
                columns: new[] { "BusinessId", "LinkId", "ClientRequestId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CustomerFeedback_BusinessId_MachineId_ReceivedAtUtc",
                table: "CustomerFeedback",
                columns: new[] { "BusinessId", "MachineId", "ReceivedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_CustomerFeedback_BusinessId_Status_ReceivedAtUtc",
                table: "CustomerFeedback",
                columns: new[] { "BusinessId", "Status", "ReceivedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_CustomerFeedback_LinkId",
                table: "CustomerFeedback",
                column: "LinkId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CustomerFeedback");
        }
    }
}

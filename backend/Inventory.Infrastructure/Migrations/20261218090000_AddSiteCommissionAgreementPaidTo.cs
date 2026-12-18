using Inventory.Infrastructure.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventory.Infrastructure.Migrations
{
    /// <summary>
    /// Adds the party a site commission agreement is paid to (issue #1421).
    ///
    /// <para>Every agreement that exists keeps every value it had and gains <c>PaidTo = ''</c>, which
    /// is the site itself - so it reads as "Site" and charges exactly what it charged before. There
    /// is no other backfill and no configuration change.</para>
    ///
    /// <para>The site's unique key gains the party: a site may start one agreement for itself and one
    /// for a named party on the same date, and only two agreements for the <em>same</em> party on one
    /// start date are the duplicate the index refuses. The party is stored <c>NOT NULL</c> with an
    /// empty default precisely so that key keeps working - a nullable column would make SQLite treat
    /// every site-party row as distinct and stop refusing that duplicate.</para>
    /// </summary>
    [DbContext(typeof(AppDbContext))]
    [Migration("20261218090000_AddSiteCommissionAgreementPaidTo")]
    public partial class AddSiteCommissionAgreementPaidTo : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_SiteCommissionAgreements_BusinessId_SiteId_EffectiveFrom",
                table: "SiteCommissionAgreements");

            migrationBuilder.AddColumn<string>(
                name: "PaidTo",
                table: "SiteCommissionAgreements",
                type: "TEXT",
                maxLength: 100,
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateIndex(
                name: "IX_SiteCommissionAgreements_BusinessId_SiteId_PaidTo_EffectiveFrom",
                table: "SiteCommissionAgreements",
                columns: new[] { "BusinessId", "SiteId", "PaidTo", "EffectiveFrom" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_SiteCommissionAgreements_BusinessId_SiteId_PaidTo_EffectiveFrom",
                table: "SiteCommissionAgreements");

            migrationBuilder.DropColumn(
                name: "PaidTo",
                table: "SiteCommissionAgreements");

            migrationBuilder.CreateIndex(
                name: "IX_SiteCommissionAgreements_BusinessId_SiteId_EffectiveFrom",
                table: "SiteCommissionAgreements",
                columns: new[] { "BusinessId", "SiteId", "EffectiveFrom" },
                unique: true);
        }
    }
}

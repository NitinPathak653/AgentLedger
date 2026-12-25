using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AgentLedger.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddAgentPolicies : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AgentPolicies",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestedBy = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Currency = table.Column<string>(type: "character(3)", fixedLength: true, maxLength: 3, nullable: false),
                    HumanReviewThreshold = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    MaxSinglePayment = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    DailyBudget = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    IsEnabled = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AgentPolicies", x => x.Id);
                    table.CheckConstraint("CK_AgentPolicies_Limits_Positive", "\"HumanReviewThreshold\" > 0 AND \"MaxSinglePayment\" > 0 AND \"DailyBudget\" > 0");
                    table.CheckConstraint("CK_AgentPolicies_Threshold_NotAboveCap", "\"HumanReviewThreshold\" <= \"MaxSinglePayment\"");
                });

            migrationBuilder.CreateIndex(
                name: "IX_AgentPolicies_RequestedBy_Currency",
                table: "AgentPolicies",
                columns: new[] { "RequestedBy", "Currency" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AgentPolicies");
        }
    }
}

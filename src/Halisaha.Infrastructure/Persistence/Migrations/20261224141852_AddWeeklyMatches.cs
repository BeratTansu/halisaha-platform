using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Halisaha.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddWeeklyMatches : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "NextOpenedAt",
                table: "Matches",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "PreviousMatchId",
                table: "Matches",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ReminderSentAt",
                table: "Matches",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "RepeatsWeekly",
                table: "Matches",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateIndex(
                name: "IX_Matches_PreviousMatchId",
                table: "Matches",
                column: "PreviousMatchId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Matches_StartsAt_RepeatsWeekly",
                table: "Matches",
                column: "StartsAt",
                filter: "\"RepeatsWeekly\"");

            migrationBuilder.AddForeignKey(
                name: "FK_Matches_Matches_PreviousMatchId",
                table: "Matches",
                column: "PreviousMatchId",
                principalTable: "Matches",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Matches_Matches_PreviousMatchId",
                table: "Matches");

            migrationBuilder.DropIndex(
                name: "IX_Matches_PreviousMatchId",
                table: "Matches");

            migrationBuilder.DropIndex(
                name: "IX_Matches_StartsAt_RepeatsWeekly",
                table: "Matches");

            migrationBuilder.DropColumn(
                name: "NextOpenedAt",
                table: "Matches");

            migrationBuilder.DropColumn(
                name: "PreviousMatchId",
                table: "Matches");

            migrationBuilder.DropColumn(
                name: "ReminderSentAt",
                table: "Matches");

            migrationBuilder.DropColumn(
                name: "RepeatsWeekly",
                table: "Matches");
        }
    }
}

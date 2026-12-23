using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Halisaha.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddMatchStats : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ApprovedAssists",
                table: "MatchParticipations",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ApprovedGoals",
                table: "MatchParticipations",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "DeclaredAssists",
                table: "MatchParticipations",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "DeclaredGoals",
                table: "MatchParticipations",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "StatsRequestedAt",
                table: "MatchParticipations",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Assists",
                table: "MatchGuests",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Goals",
                table: "MatchGuests",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ScoreA",
                table: "Matches",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ScoreB",
                table: "Matches",
                type: "integer",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_MatchParticipations_Approved",
                table: "MatchParticipations",
                sql: "(\"ApprovedGoals\" IS NULL) = (\"ApprovedAssists\" IS NULL) AND (\"ApprovedGoals\" IS NULL OR \"DeclaredGoals\" IS NOT NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_MatchParticipations_Declared",
                table: "MatchParticipations",
                sql: "(\"DeclaredGoals\" IS NULL) = (\"DeclaredAssists\" IS NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_MatchGuests_Stats",
                table: "MatchGuests",
                sql: "(\"Goals\" IS NULL) = (\"Assists\" IS NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Matches_Score",
                table: "Matches",
                sql: "(\"ScoreA\" IS NULL) = (\"ScoreB\" IS NULL)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_MatchParticipations_Approved",
                table: "MatchParticipations");

            migrationBuilder.DropCheckConstraint(
                name: "CK_MatchParticipations_Declared",
                table: "MatchParticipations");

            migrationBuilder.DropCheckConstraint(
                name: "CK_MatchGuests_Stats",
                table: "MatchGuests");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Matches_Score",
                table: "Matches");

            migrationBuilder.DropColumn(
                name: "ApprovedAssists",
                table: "MatchParticipations");

            migrationBuilder.DropColumn(
                name: "ApprovedGoals",
                table: "MatchParticipations");

            migrationBuilder.DropColumn(
                name: "DeclaredAssists",
                table: "MatchParticipations");

            migrationBuilder.DropColumn(
                name: "DeclaredGoals",
                table: "MatchParticipations");

            migrationBuilder.DropColumn(
                name: "StatsRequestedAt",
                table: "MatchParticipations");

            migrationBuilder.DropColumn(
                name: "Assists",
                table: "MatchGuests");

            migrationBuilder.DropColumn(
                name: "Goals",
                table: "MatchGuests");

            migrationBuilder.DropColumn(
                name: "ScoreA",
                table: "Matches");

            migrationBuilder.DropColumn(
                name: "ScoreB",
                table: "Matches");
        }
    }
}

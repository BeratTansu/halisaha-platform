using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Halisaha.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPlayedLineup : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "PlayedLine",
                table: "MatchParticipations",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PlayedOrder",
                table: "MatchParticipations",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PlayedTeam",
                table: "MatchParticipations",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PlayedLine",
                table: "MatchGuests",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PlayedOrder",
                table: "MatchGuests",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PlayedTeam",
                table: "MatchGuests",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PlayedFormationA",
                table: "Matches",
                type: "character varying(8)",
                maxLength: 8,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PlayedFormationB",
                table: "Matches",
                type: "character varying(8)",
                maxLength: 8,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PlayedLineupSource",
                table: "Matches",
                type: "integer",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PlayedLine",
                table: "MatchParticipations");

            migrationBuilder.DropColumn(
                name: "PlayedOrder",
                table: "MatchParticipations");

            migrationBuilder.DropColumn(
                name: "PlayedTeam",
                table: "MatchParticipations");

            migrationBuilder.DropColumn(
                name: "PlayedLine",
                table: "MatchGuests");

            migrationBuilder.DropColumn(
                name: "PlayedOrder",
                table: "MatchGuests");

            migrationBuilder.DropColumn(
                name: "PlayedTeam",
                table: "MatchGuests");

            migrationBuilder.DropColumn(
                name: "PlayedFormationA",
                table: "Matches");

            migrationBuilder.DropColumn(
                name: "PlayedFormationB",
                table: "Matches");

            migrationBuilder.DropColumn(
                name: "PlayedLineupSource",
                table: "Matches");
        }
    }
}

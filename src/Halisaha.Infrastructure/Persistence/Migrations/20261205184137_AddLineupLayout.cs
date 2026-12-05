using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Halisaha.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddLineupLayout : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "Line",
                table: "MatchParticipations",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SlotOrder",
                table: "MatchParticipations",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FormationA",
                table: "Matches",
                type: "character varying(8)",
                maxLength: 8,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FormationB",
                table: "Matches",
                type: "character varying(8)",
                maxLength: 8,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Line",
                table: "MatchParticipations");

            migrationBuilder.DropColumn(
                name: "SlotOrder",
                table: "MatchParticipations");

            migrationBuilder.DropColumn(
                name: "FormationA",
                table: "Matches");

            migrationBuilder.DropColumn(
                name: "FormationB",
                table: "Matches");
        }
    }
}

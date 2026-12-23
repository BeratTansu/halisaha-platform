using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Halisaha.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddJersey : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "JerseyColor",
                table: "PlayerProfiles",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "JerseyNumber",
                table: "PlayerProfiles",
                type: "integer",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_PlayerProfiles_Jersey",
                table: "PlayerProfiles",
                sql: "(\"JerseyColor\" IS NULL) = (\"JerseyNumber\" IS NULL)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_PlayerProfiles_Jersey",
                table: "PlayerProfiles");

            migrationBuilder.DropColumn(
                name: "JerseyColor",
                table: "PlayerProfiles");

            migrationBuilder.DropColumn(
                name: "JerseyNumber",
                table: "PlayerProfiles");
        }
    }
}

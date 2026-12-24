using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Halisaha.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPositionChosen : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Elle true: eski hesapların hepsi pozisyonunu kayıtta seçti. Bir önceki sürüm bu sütunu yazmaz, onun açtığı kayıtlar da true olur.
            migrationBuilder.AddColumn<bool>(
                name: "PositionChosen",
                table: "PlayerProfiles",
                type: "boolean",
                nullable: false,
                defaultValue: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PositionChosen",
                table: "PlayerProfiles");
        }
    }
}

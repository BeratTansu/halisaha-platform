using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Halisaha.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddProfileVisibility : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Dilim 26 (A6): varsayılan açık; mevcut profiller de açık başlar (yalnızca arkadaşlara, arkadaşlık karşılıklı onay).
            migrationBuilder.AddColumn<bool>(
                name: "ShowProfileToFriends",
                table: "PlayerProfiles",
                type: "boolean",
                nullable: false,
                defaultValue: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ShowProfileToFriends",
                table: "PlayerProfiles");
        }
    }
}

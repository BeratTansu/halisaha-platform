using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Halisaha.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddMessageDeletionAndReadReceipts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Dilim 33: varsayılan açık. Varsayılan kolonda kalır: şema güncellenirken çalışan eski sürümün açtığı profil de açık başlar.
            migrationBuilder.AddColumn<bool>(
                name: "ReadReceipts",
                table: "PlayerProfiles",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ReadReceiptsSince",
                table: "PlayerProfiles",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "DeletedAt",
                table: "ChatMessages",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_ChatMessages_DeletedHasNoText",
                table: "ChatMessages",
                sql: "\"DeletedAt\" IS NULL OR \"Text\" = ''");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_ChatMessages_DeletedHasNoText",
                table: "ChatMessages");

            migrationBuilder.DropColumn(
                name: "ReadReceipts",
                table: "PlayerProfiles");

            migrationBuilder.DropColumn(
                name: "ReadReceiptsSince",
                table: "PlayerProfiles");

            migrationBuilder.DropColumn(
                name: "DeletedAt",
                table: "ChatMessages");
        }
    }
}

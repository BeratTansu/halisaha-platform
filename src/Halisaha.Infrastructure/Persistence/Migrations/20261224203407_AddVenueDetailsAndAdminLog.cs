using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Halisaha.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddVenueDetailsAndAdminLog : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "Cover",
                table: "Venues",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "HasParking",
                table: "Venues",
                type: "boolean",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "HasShower",
                table: "Venues",
                type: "boolean",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Phone",
                table: "Venues",
                type: "character varying(11)",
                maxLength: 11,
                nullable: true);

            migrationBuilder.AddColumn<int[]>(
                name: "TeamSizes",
                table: "Venues",
                type: "integer[]",
                nullable: false,
                defaultValueSql: "'{}'::integer[]");

            migrationBuilder.CreateTable(
                name: "AdminActions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AdminId = table.Column<Guid>(type: "uuid", nullable: false),
                    Type = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    VenueId = table.Column<int>(type: "integer", nullable: true),
                    UserId = table.Column<Guid>(type: "uuid", nullable: true),
                    Detail = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AdminActions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AdminActions_AspNetUsers_AdminId",
                        column: x => x.AdminId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AdminActions_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AdminActions_Venues_VenueId",
                        column: x => x.VenueId,
                        principalTable: "Venues",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "VenueSuggestions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SuggestedById = table.Column<Guid>(type: "uuid", nullable: true),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    DistrictId = table.Column<int>(type: "integer", nullable: false),
                    Note = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    DecidedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    VenueId = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VenueSuggestions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_VenueSuggestions_AspNetUsers_SuggestedById",
                        column: x => x.SuggestedById,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_VenueSuggestions_Districts_DistrictId",
                        column: x => x.DistrictId,
                        principalTable: "Districts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_VenueSuggestions_Venues_VenueId",
                        column: x => x.VenueId,
                        principalTable: "Venues",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AdminActions_AdminId",
                table: "AdminActions",
                column: "AdminId");

            migrationBuilder.CreateIndex(
                name: "IX_AdminActions_CreatedAt",
                table: "AdminActions",
                column: "CreatedAt");

            migrationBuilder.CreateIndex(
                name: "IX_AdminActions_UserId",
                table: "AdminActions",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_AdminActions_VenueId",
                table: "AdminActions",
                column: "VenueId");

            migrationBuilder.CreateIndex(
                name: "IX_VenueSuggestions_DistrictId",
                table: "VenueSuggestions",
                column: "DistrictId");

            migrationBuilder.CreateIndex(
                name: "IX_VenueSuggestions_Status_CreatedAt",
                table: "VenueSuggestions",
                columns: new[] { "Status", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_VenueSuggestions_SuggestedById",
                table: "VenueSuggestions",
                column: "SuggestedById");

            migrationBuilder.CreateIndex(
                name: "IX_VenueSuggestions_VenueId",
                table: "VenueSuggestions",
                column: "VenueId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AdminActions");

            migrationBuilder.DropTable(
                name: "VenueSuggestions");

            migrationBuilder.DropColumn(
                name: "Cover",
                table: "Venues");

            migrationBuilder.DropColumn(
                name: "HasParking",
                table: "Venues");

            migrationBuilder.DropColumn(
                name: "HasShower",
                table: "Venues");

            migrationBuilder.DropColumn(
                name: "Phone",
                table: "Venues");

            migrationBuilder.DropColumn(
                name: "TeamSizes",
                table: "Venues");
        }
    }
}

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Halisaha.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSuspensions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "SuspendedAt",
                table: "PlayerProfiles",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Suspensions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    SuspendedById = table.Column<Guid>(type: "uuid", nullable: true),
                    SuspendedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Note = table.Column<string>(type: "character varying(280)", maxLength: 280, nullable: false),
                    ReportIds = table.Column<Guid[]>(type: "uuid[]", nullable: false),
                    LiftedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    LiftedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Suspensions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Suspensions_AspNetUsers_LiftedById",
                        column: x => x.LiftedById,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_Suspensions_AspNetUsers_SuspendedById",
                        column: x => x.SuspendedById,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_Suspensions_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Suspensions_LiftedAt",
                table: "Suspensions",
                column: "LiftedAt");

            migrationBuilder.CreateIndex(
                name: "IX_Suspensions_LiftedById",
                table: "Suspensions",
                column: "LiftedById");

            migrationBuilder.CreateIndex(
                name: "IX_Suspensions_SuspendedAt",
                table: "Suspensions",
                column: "SuspendedAt");

            migrationBuilder.CreateIndex(
                name: "IX_Suspensions_SuspendedById",
                table: "Suspensions",
                column: "SuspendedById");

            migrationBuilder.CreateIndex(
                name: "IX_Suspensions_UserId_Active",
                table: "Suspensions",
                column: "UserId",
                unique: true,
                filter: "\"LiftedAt\" IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Suspensions");

            migrationBuilder.DropColumn(
                name: "SuspendedAt",
                table: "PlayerProfiles");
        }
    }
}

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Halisaha.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddMatchGuests : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "MatchGuests",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    MatchId = table.Column<Guid>(type: "uuid", nullable: false),
                    Ordinal = table.Column<int>(type: "integer", nullable: false),
                    DisplayName = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    Position = table.Column<int>(type: "integer", nullable: true),
                    Team = table.Column<int>(type: "integer", nullable: true),
                    Line = table.Column<int>(type: "integer", nullable: true),
                    SlotOrder = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MatchGuests", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MatchGuests_Matches_MatchId",
                        column: x => x.MatchId,
                        principalTable: "Matches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MatchGuests_MatchId_Ordinal",
                table: "MatchGuests",
                columns: new[] { "MatchId", "Ordinal" },
                unique: true);

            // Veri (Dilim 17, G1): her maçın eski sayısı kadar adsız, pozisyonsuz +1 satırı; sonra sayı kolonu gider. Sayı artık
            // satırlardan hesaplanıyor; iki yerde tutulmuyor.
            migrationBuilder.Sql("""
                INSERT INTO "MatchGuests" ("Id", "MatchId", "Ordinal")
                SELECT gen_random_uuid(), m."Id", n
                FROM "Matches" AS m
                CROSS JOIN LATERAL generate_series(1, m."ExternalPlayerCount") AS n
                WHERE m."ExternalPlayerCount" > 0;
                """);

            migrationBuilder.DropColumn(
                name: "ExternalPlayerCount",
                table: "Matches");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ExternalPlayerCount",
                table: "Matches",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            // Geri dönüşte sayı satırlardan yeniden kurulur; adlar ve pozisyonlar kaybolur.
            migrationBuilder.Sql("""
                UPDATE "Matches" AS m
                SET "ExternalPlayerCount" = (SELECT count(*) FROM "MatchGuests" AS g WHERE g."MatchId" = m."Id");
                """);

            migrationBuilder.DropTable(
                name: "MatchGuests");
        }
    }
}

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Halisaha.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddOpponents : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "OfferCode",
                table: "Squads",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "PairingId",
                table: "Matches",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PairingSide",
                table: "Matches",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "SeeksOpponentSince",
                table: "Matches",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "MatchPairings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    BookedBy = table.Column<int>(type: "integer", nullable: false),
                    VenueBookedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    BookingReminderSentAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ChangeBy = table.Column<int>(type: "integer", nullable: true),
                    ChangeVenueId = table.Column<int>(type: "integer", nullable: true),
                    ChangeStartsAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ChangeProposedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ScoreBy = table.Column<int>(type: "integer", nullable: true),
                    ScoreA = table.Column<int>(type: "integer", nullable: true),
                    ScoreB = table.Column<int>(type: "integer", nullable: true),
                    ScoreProposedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ScoreAgreedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MatchPairings", x => x.Id);
                    table.CheckConstraint("CK_MatchPairings_Change", "(\"ChangeBy\" IS NULL) = (\"ChangeStartsAt\" IS NULL) AND (\"ChangeBy\" IS NULL) = (\"ChangeVenueId\" IS NULL)");
                    table.CheckConstraint("CK_MatchPairings_Score", "(\"ScoreA\" IS NULL) = (\"ScoreB\" IS NULL) AND (\"ScoreA\" IS NULL) = (\"ScoreBy\" IS NULL)");
                    table.ForeignKey(
                        name: "FK_MatchPairings_Venues_ChangeVenueId",
                        column: x => x.ChangeVenueId,
                        principalTable: "Venues",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SquadAds",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SquadId = table.Column<Guid>(type: "uuid", nullable: false),
                    DistrictId = table.Column<int>(type: "integer", nullable: false),
                    Day = table.Column<DateOnly>(type: "date", nullable: false),
                    Slot = table.Column<int>(type: "integer", nullable: false),
                    TeamSize = table.Column<int>(type: "integer", nullable: false),
                    Tempo = table.Column<int>(type: "integer", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ClosedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SquadAds", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SquadAds_Districts_DistrictId",
                        column: x => x.DistrictId,
                        principalTable: "Districts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SquadAds_Squads_SquadId",
                        column: x => x.SquadId,
                        principalTable: "Squads",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SquadOffers",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    FromSquadId = table.Column<Guid>(type: "uuid", nullable: false),
                    ToSquadId = table.Column<Guid>(type: "uuid", nullable: false),
                    SentById = table.Column<Guid>(type: "uuid", nullable: false),
                    AdId = table.Column<Guid>(type: "uuid", nullable: true),
                    MatchId = table.Column<Guid>(type: "uuid", nullable: true),
                    VenueId = table.Column<int>(type: "integer", nullable: false),
                    StartsAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    TeamSize = table.Column<int>(type: "integer", nullable: false),
                    PricePerPlayer = table.Column<int>(type: "integer", nullable: true),
                    Tempo = table.Column<int>(type: "integer", nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RespondedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SquadOffers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SquadOffers_Matches_MatchId",
                        column: x => x.MatchId,
                        principalTable: "Matches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SquadOffers_PlayerProfiles_SentById",
                        column: x => x.SentById,
                        principalTable: "PlayerProfiles",
                        principalColumn: "UserId",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SquadOffers_SquadAds_AdId",
                        column: x => x.AdId,
                        principalTable: "SquadAds",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_SquadOffers_Squads_FromSquadId",
                        column: x => x.FromSquadId,
                        principalTable: "Squads",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_SquadOffers_Squads_ToSquadId",
                        column: x => x.ToSquadId,
                        principalTable: "Squads",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_SquadOffers_Venues_VenueId",
                        column: x => x.VenueId,
                        principalTable: "Venues",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Squads_OfferCode",
                table: "Squads",
                column: "OfferCode",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Matches_PairingId_PairingSide",
                table: "Matches",
                columns: new[] { "PairingId", "PairingSide" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Matches_StartsAt_SeeksOpponent",
                table: "Matches",
                column: "StartsAt",
                filter: "\"SeeksOpponentSince\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_MatchPairings_ChangeVenueId",
                table: "MatchPairings",
                column: "ChangeVenueId");

            migrationBuilder.CreateIndex(
                name: "IX_MatchPairings_ScoreProposedAt_Pending",
                table: "MatchPairings",
                column: "ScoreProposedAt",
                filter: "\"ScoreBy\" IS NOT NULL AND \"ScoreAgreedAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_SquadAds_DistrictId",
                table: "SquadAds",
                column: "DistrictId");

            migrationBuilder.CreateIndex(
                name: "IX_SquadAds_ExpiresAt_Open",
                table: "SquadAds",
                column: "ExpiresAt",
                filter: "\"ClosedAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_SquadAds_SquadId",
                table: "SquadAds",
                column: "SquadId");

            migrationBuilder.CreateIndex(
                name: "IX_SquadOffers_AdId",
                table: "SquadOffers",
                column: "AdId");

            migrationBuilder.CreateIndex(
                name: "IX_SquadOffers_CreatedAt",
                table: "SquadOffers",
                column: "CreatedAt");

            migrationBuilder.CreateIndex(
                name: "IX_SquadOffers_FromSquadId_ToSquadId_Pending",
                table: "SquadOffers",
                columns: new[] { "FromSquadId", "ToSquadId" },
                unique: true,
                filter: "\"Status\" = 1");

            migrationBuilder.CreateIndex(
                name: "IX_SquadOffers_MatchId",
                table: "SquadOffers",
                column: "MatchId");

            migrationBuilder.CreateIndex(
                name: "IX_SquadOffers_SentById",
                table: "SquadOffers",
                column: "SentById");

            migrationBuilder.CreateIndex(
                name: "IX_SquadOffers_ToSquadId",
                table: "SquadOffers",
                column: "ToSquadId");

            migrationBuilder.CreateIndex(
                name: "IX_SquadOffers_VenueId",
                table: "SquadOffers",
                column: "VenueId");

            migrationBuilder.AddForeignKey(
                name: "FK_Matches_MatchPairings_PairingId",
                table: "Matches",
                column: "PairingId",
                principalTable: "MatchPairings",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Matches_MatchPairings_PairingId",
                table: "Matches");

            migrationBuilder.DropTable(
                name: "MatchPairings");

            migrationBuilder.DropTable(
                name: "SquadOffers");

            migrationBuilder.DropTable(
                name: "SquadAds");

            migrationBuilder.DropIndex(
                name: "IX_Squads_OfferCode",
                table: "Squads");

            migrationBuilder.DropIndex(
                name: "IX_Matches_PairingId_PairingSide",
                table: "Matches");

            migrationBuilder.DropIndex(
                name: "IX_Matches_StartsAt_SeeksOpponent",
                table: "Matches");

            migrationBuilder.DropColumn(
                name: "OfferCode",
                table: "Squads");

            migrationBuilder.DropColumn(
                name: "PairingId",
                table: "Matches");

            migrationBuilder.DropColumn(
                name: "PairingSide",
                table: "Matches");

            migrationBuilder.DropColumn(
                name: "SeeksOpponentSince",
                table: "Matches");
        }
    }
}

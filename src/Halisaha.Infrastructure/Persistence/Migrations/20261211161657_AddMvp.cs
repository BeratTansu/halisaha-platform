using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Halisaha.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddMvp : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "ShowMatchRecord",
                table: "PlayerProfiles",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AlterColumn<Guid>(
                name: "ActorUserId",
                table: "Notifications",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "MvpRevealedAt",
                table: "Matches",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "MatchMvps",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PlayerId = table.Column<Guid>(type: "uuid", nullable: true),
                    GuestId = table.Column<Guid>(type: "uuid", nullable: true),
                    MatchId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MatchMvps", x => x.Id);
                    table.CheckConstraint("CK_MatchMvps_OneWinner", "(\"PlayerId\" IS NULL) <> (\"GuestId\" IS NULL)");
                    table.ForeignKey(
                        name: "FK_MatchMvps_MatchGuests_GuestId",
                        column: x => x.GuestId,
                        principalTable: "MatchGuests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MatchMvps_Matches_MatchId",
                        column: x => x.MatchId,
                        principalTable: "Matches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_MatchMvps_PlayerProfiles_PlayerId",
                        column: x => x.PlayerId,
                        principalTable: "PlayerProfiles",
                        principalColumn: "UserId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "MvpVotes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    MatchId = table.Column<Guid>(type: "uuid", nullable: false),
                    VoterId = table.Column<Guid>(type: "uuid", nullable: false),
                    CandidatePlayerId = table.Column<Guid>(type: "uuid", nullable: true),
                    CandidateGuestId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MvpVotes", x => x.Id);
                    table.CheckConstraint("CK_MvpVotes_OneCandidate", "(\"CandidatePlayerId\" IS NULL) <> (\"CandidateGuestId\" IS NULL)");
                    table.ForeignKey(
                        name: "FK_MvpVotes_MatchGuests_CandidateGuestId",
                        column: x => x.CandidateGuestId,
                        principalTable: "MatchGuests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MvpVotes_Matches_MatchId",
                        column: x => x.MatchId,
                        principalTable: "Matches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MvpVotes_PlayerProfiles_CandidatePlayerId",
                        column: x => x.CandidatePlayerId,
                        principalTable: "PlayerProfiles",
                        principalColumn: "UserId",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MvpVotes_PlayerProfiles_VoterId",
                        column: x => x.VoterId,
                        principalTable: "PlayerProfiles",
                        principalColumn: "UserId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MatchMvps_GuestId",
                table: "MatchMvps",
                column: "GuestId");

            migrationBuilder.CreateIndex(
                name: "IX_MatchMvps_MatchId",
                table: "MatchMvps",
                column: "MatchId");

            migrationBuilder.CreateIndex(
                name: "IX_MatchMvps_PlayerId",
                table: "MatchMvps",
                column: "PlayerId");

            migrationBuilder.CreateIndex(
                name: "IX_MvpVotes_CandidateGuestId",
                table: "MvpVotes",
                column: "CandidateGuestId");

            migrationBuilder.CreateIndex(
                name: "IX_MvpVotes_CandidatePlayerId",
                table: "MvpVotes",
                column: "CandidatePlayerId");

            migrationBuilder.CreateIndex(
                name: "IX_MvpVotes_MatchId_VoterId",
                table: "MvpVotes",
                columns: new[] { "MatchId", "VoterId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MvpVotes_VoterId",
                table: "MvpVotes",
                column: "VoterId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MatchMvps");

            migrationBuilder.DropTable(
                name: "MvpVotes");

            migrationBuilder.DropColumn(
                name: "ShowMatchRecord",
                table: "PlayerProfiles");

            migrationBuilder.DropColumn(
                name: "MvpRevealedAt",
                table: "Matches");

            migrationBuilder.AlterColumn<Guid>(
                name: "ActorUserId",
                table: "Notifications",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);
        }
    }
}

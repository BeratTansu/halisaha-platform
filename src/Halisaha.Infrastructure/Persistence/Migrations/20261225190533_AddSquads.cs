using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Halisaha.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSquads : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "SquadId",
                table: "Notifications",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsListed",
                table: "Matches",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "RosterAnnouncedAt",
                table: "Matches",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "RosterReminderSentAt",
                table: "Matches",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SquadId",
                table: "Matches",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Tempo",
                table: "Matches",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "SquadAnswers",
                columns: table => new
                {
                    MatchId = table.Column<Guid>(type: "uuid", nullable: false),
                    PlayerId = table.Column<Guid>(type: "uuid", nullable: false),
                    IsComing = table.Column<bool>(type: "boolean", nullable: false),
                    AnsweredAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SquadAnswers", x => new { x.MatchId, x.PlayerId });
                    table.ForeignKey(
                        name: "FK_SquadAnswers_Matches_MatchId",
                        column: x => x.MatchId,
                        principalTable: "Matches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_SquadAnswers_PlayerProfiles_PlayerId",
                        column: x => x.PlayerId,
                        principalTable: "PlayerProfiles",
                        principalColumn: "UserId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Squads",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    DistrictId = table.Column<int>(type: "integer", nullable: false),
                    Color = table.Column<int>(type: "integer", nullable: false),
                    Tempo = table.Column<int>(type: "integer", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ClosedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Squads", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Squads_Districts_DistrictId",
                        column: x => x.DistrictId,
                        principalTable: "Districts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SquadInvitations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SquadId = table.Column<Guid>(type: "uuid", nullable: false),
                    PlayerId = table.Column<Guid>(type: "uuid", nullable: false),
                    InvitedById = table.Column<Guid>(type: "uuid", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RespondedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SquadInvitations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SquadInvitations_PlayerProfiles_InvitedById",
                        column: x => x.InvitedById,
                        principalTable: "PlayerProfiles",
                        principalColumn: "UserId",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_SquadInvitations_PlayerProfiles_PlayerId",
                        column: x => x.PlayerId,
                        principalTable: "PlayerProfiles",
                        principalColumn: "UserId",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_SquadInvitations_Squads_SquadId",
                        column: x => x.SquadId,
                        principalTable: "Squads",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SquadLinks",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SquadId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RevokedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    JoinedCount = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SquadLinks", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SquadLinks_Squads_SquadId",
                        column: x => x.SquadId,
                        principalTable: "Squads",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SquadMembers",
                columns: table => new
                {
                    SquadId = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    Role = table.Column<int>(type: "integer", nullable: false),
                    JoinedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SquadMembers", x => new { x.SquadId, x.UserId });
                    table.ForeignKey(
                        name: "FK_SquadMembers_PlayerProfiles_UserId",
                        column: x => x.UserId,
                        principalTable: "PlayerProfiles",
                        principalColumn: "UserId",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_SquadMembers_Squads_SquadId",
                        column: x => x.SquadId,
                        principalTable: "Squads",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SquadRemovals",
                columns: table => new
                {
                    SquadId = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    RemovedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SquadRemovals", x => new { x.SquadId, x.UserId });
                    table.ForeignKey(
                        name: "FK_SquadRemovals_PlayerProfiles_UserId",
                        column: x => x.UserId,
                        principalTable: "PlayerProfiles",
                        principalColumn: "UserId",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_SquadRemovals_Squads_SquadId",
                        column: x => x.SquadId,
                        principalTable: "Squads",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SquadReports",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SquadId = table.Column<Guid>(type: "uuid", nullable: false),
                    ReporterId = table.Column<Guid>(type: "uuid", nullable: true),
                    SquadName = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    Note = table.Column<string>(type: "character varying(280)", maxLength: 280, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ReviewedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SquadReports", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SquadReports_AspNetUsers_ReporterId",
                        column: x => x.ReporterId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_SquadReports_Squads_SquadId",
                        column: x => x.SquadId,
                        principalTable: "Squads",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Notifications_SquadId",
                table: "Notifications",
                column: "SquadId");

            migrationBuilder.CreateIndex(
                name: "IX_Matches_SquadId_StartsAt",
                table: "Matches",
                columns: new[] { "SquadId", "StartsAt" },
                filter: "\"SquadId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_SquadAnswers_PlayerId",
                table: "SquadAnswers",
                column: "PlayerId");

            migrationBuilder.CreateIndex(
                name: "IX_SquadInvitations_InvitedById",
                table: "SquadInvitations",
                column: "InvitedById");

            migrationBuilder.CreateIndex(
                name: "IX_SquadInvitations_PlayerId",
                table: "SquadInvitations",
                column: "PlayerId");

            migrationBuilder.CreateIndex(
                name: "IX_SquadInvitations_SquadId_PlayerId_Pending",
                table: "SquadInvitations",
                columns: new[] { "SquadId", "PlayerId" },
                unique: true,
                filter: "\"Status\" = 1");

            migrationBuilder.CreateIndex(
                name: "IX_SquadLinks_SquadId_Active",
                table: "SquadLinks",
                column: "SquadId",
                unique: true,
                filter: "\"RevokedAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_SquadMembers_UserId",
                table: "SquadMembers",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_SquadRemovals_UserId",
                table: "SquadRemovals",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_SquadReports_CreatedAt",
                table: "SquadReports",
                column: "CreatedAt");

            migrationBuilder.CreateIndex(
                name: "IX_SquadReports_ReporterId_SquadId_Open",
                table: "SquadReports",
                columns: new[] { "ReporterId", "SquadId" },
                unique: true,
                filter: "\"ReviewedAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_SquadReports_SquadId",
                table: "SquadReports",
                column: "SquadId");

            migrationBuilder.CreateIndex(
                name: "IX_Squads_DistrictId",
                table: "Squads",
                column: "DistrictId");

            migrationBuilder.AddForeignKey(
                name: "FK_Matches_Squads_SquadId",
                table: "Matches",
                column: "SquadId",
                principalTable: "Squads",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Notifications_Squads_SquadId",
                table: "Notifications",
                column: "SquadId",
                principalTable: "Squads",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Matches_Squads_SquadId",
                table: "Matches");

            migrationBuilder.DropForeignKey(
                name: "FK_Notifications_Squads_SquadId",
                table: "Notifications");

            migrationBuilder.DropTable(
                name: "SquadAnswers");

            migrationBuilder.DropTable(
                name: "SquadInvitations");

            migrationBuilder.DropTable(
                name: "SquadLinks");

            migrationBuilder.DropTable(
                name: "SquadMembers");

            migrationBuilder.DropTable(
                name: "SquadRemovals");

            migrationBuilder.DropTable(
                name: "SquadReports");

            migrationBuilder.DropTable(
                name: "Squads");

            migrationBuilder.DropIndex(
                name: "IX_Notifications_SquadId",
                table: "Notifications");

            migrationBuilder.DropIndex(
                name: "IX_Matches_SquadId_StartsAt",
                table: "Matches");

            migrationBuilder.DropColumn(
                name: "SquadId",
                table: "Notifications");

            migrationBuilder.DropColumn(
                name: "IsListed",
                table: "Matches");

            migrationBuilder.DropColumn(
                name: "RosterAnnouncedAt",
                table: "Matches");

            migrationBuilder.DropColumn(
                name: "RosterReminderSentAt",
                table: "Matches");

            migrationBuilder.DropColumn(
                name: "SquadId",
                table: "Matches");

            migrationBuilder.DropColumn(
                name: "Tempo",
                table: "Matches");
        }
    }
}

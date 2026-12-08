using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EduGame.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class FriendDuels : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "duel_id",
                table: "game_sessions",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "duels",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    creator_profile_id = table.Column<Guid>(type: "uuid", nullable: false),
                    subject_id = table.Column<int>(type: "integer", nullable: false),
                    skill_id = table.Column<int>(type: "integer", nullable: false),
                    problems = table.Column<string>(type: "jsonb", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_duels", x => x.id);
                    table.ForeignKey(
                        name: "fk_duels_player_profiles_creator_profile_id",
                        column: x => x.creator_profile_id,
                        principalTable: "player_profiles",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_duels_skills_skill_id",
                        column: x => x.skill_id,
                        principalTable: "skills",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_duels_subjects_subject_id",
                        column: x => x.subject_id,
                        principalTable: "subjects",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_game_sessions_duel_id_profile_id",
                table: "game_sessions",
                columns: new[] { "duel_id", "profile_id" },
                unique: true,
                filter: "duel_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_duels_code",
                table: "duels",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_duels_creator_profile_id",
                table: "duels",
                column: "creator_profile_id");

            migrationBuilder.CreateIndex(
                name: "ix_duels_skill_id",
                table: "duels",
                column: "skill_id");

            migrationBuilder.CreateIndex(
                name: "ix_duels_subject_id",
                table: "duels",
                column: "subject_id");

            migrationBuilder.AddForeignKey(
                name: "fk_game_sessions_duels_duel_id",
                table: "game_sessions",
                column: "duel_id",
                principalTable: "duels",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_game_sessions_duels_duel_id",
                table: "game_sessions");

            migrationBuilder.DropTable(
                name: "duels");

            migrationBuilder.DropIndex(
                name: "ix_game_sessions_duel_id_profile_id",
                table: "game_sessions");

            migrationBuilder.DropColumn(
                name: "duel_id",
                table: "game_sessions");
        }
    }
}

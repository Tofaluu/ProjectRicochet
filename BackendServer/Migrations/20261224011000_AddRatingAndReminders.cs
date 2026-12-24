using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace BackendServer.Migrations
{
    /// <inheritdoc />
    public partial class AddRatingAndReminders : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "rated_boards",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Board = table.Column<byte[]>(type: "bytea", nullable: false),
                    Shortest = table.Column<byte[]>(type: "bytea", nullable: false),
                    Length = table.Column<int>(type: "integer", nullable: false),
                    Robots = table.Column<int>(type: "integer", nullable: false),
                    Ways = table.Column<int>(type: "integer", nullable: false),
                    Rating = table.Column<double>(type: "double precision", nullable: false),
                    Deviation = table.Column<double>(type: "double precision", nullable: false),
                    Plays = table.Column<int>(type: "integer", nullable: false),
                    CreatedUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_rated_boards", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "rated_players",
                columns: table => new
                {
                    GuestId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Rating = table.Column<double>(type: "double precision", nullable: false),
                    Deviation = table.Column<double>(type: "double precision", nullable: false),
                    Best = table.Column<double>(type: "double precision", nullable: false),
                    Played = table.Column<int>(type: "integer", nullable: false),
                    LastPlayedUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    BoardId = table.Column<long>(type: "bigint", nullable: true),
                    PlayedSeconds = table.Column<double>(type: "double precision", nullable: false),
                    ClockSinceUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_rated_players", x => x.GuestId);
                });

            migrationBuilder.CreateTable(
                name: "rated_plays",
                columns: table => new
                {
                    GuestId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    BoardId = table.Column<long>(type: "bigint", nullable: false),
                    AtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Moves = table.Column<int>(type: "integer", nullable: false),
                    Solution = table.Column<byte[]>(type: "bytea", nullable: true),
                    Seconds = table.Column<double>(type: "double precision", nullable: false),
                    BoardRating = table.Column<double>(type: "double precision", nullable: false),
                    RatingBefore = table.Column<double>(type: "double precision", nullable: false),
                    RatingAfter = table.Column<double>(type: "double precision", nullable: false),
                    BestBefore = table.Column<double>(type: "double precision", nullable: false),
                    SpeedPoints = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_rated_plays", x => new { x.GuestId, x.BoardId });
                });

            migrationBuilder.CreateTable(
                name: "reminder_devices",
                columns: table => new
                {
                    Endpoint = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    GuestId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    P256dh = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Auth = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    CreatedUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_reminder_devices", x => x.Endpoint);
                });

            migrationBuilder.CreateTable(
                name: "reminders",
                columns: table => new
                {
                    GuestId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    On = table.Column<bool>(type: "boolean", nullable: false),
                    Hour = table.Column<int>(type: "integer", nullable: false),
                    TimeZone = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ByEmail = table.Column<bool>(type: "boolean", nullable: false),
                    LastDay = table.Column<DateOnly>(type: "date", nullable: true),
                    LastSentUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Ignored = table.Column<int>(type: "integer", nullable: false),
                    StopToken = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_reminders", x => x.GuestId);
                });

            migrationBuilder.CreateIndex(
                name: "IX_rated_boards_Rating",
                table: "rated_boards",
                column: "Rating");

            migrationBuilder.CreateIndex(
                name: "IX_rated_plays_GuestId_AtUtc",
                table: "rated_plays",
                columns: new[] { "GuestId", "AtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_reminder_devices_GuestId",
                table: "reminder_devices",
                column: "GuestId");

            migrationBuilder.CreateIndex(
                name: "IX_reminders_On",
                table: "reminders",
                column: "On");

            migrationBuilder.CreateIndex(
                name: "IX_reminders_StopToken",
                table: "reminders",
                column: "StopToken",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "rated_boards");

            migrationBuilder.DropTable(
                name: "rated_players");

            migrationBuilder.DropTable(
                name: "rated_plays");

            migrationBuilder.DropTable(
                name: "reminder_devices");

            migrationBuilder.DropTable(
                name: "reminders");
        }
    }
}

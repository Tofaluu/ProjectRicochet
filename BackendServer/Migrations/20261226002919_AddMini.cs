using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BackendServer.Migrations
{
    /// <inheritdoc />
    public partial class AddMini : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "mini_entries",
                columns: table => new
                {
                    Number = table.Column<int>(type: "integer", nullable: false),
                    GuestId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    OpenedUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    PlayedSeconds = table.Column<double>(type: "double precision", nullable: false),
                    ClockSinceUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    BestMoves = table.Column<int>(type: "integer", nullable: false),
                    BestSeconds = table.Column<double>(type: "double precision", nullable: false),
                    BestSolution = table.Column<byte[]>(type: "bytea", nullable: true),
                    SolvedUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_mini_entries", x => new { x.Number, x.GuestId });
                });

            migrationBuilder.CreateTable(
                name: "mini_puzzles",
                columns: table => new
                {
                    Number = table.Column<int>(type: "integer", nullable: false),
                    Board = table.Column<byte[]>(type: "bytea", nullable: false),
                    Shortest = table.Column<byte[]>(type: "bytea", nullable: false),
                    CreatedUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_mini_puzzles", x => x.Number);
                });

            migrationBuilder.CreateIndex(
                name: "IX_mini_entries_GuestId",
                table: "mini_entries",
                column: "GuestId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "mini_entries");

            migrationBuilder.DropTable(
                name: "mini_puzzles");
        }
    }
}

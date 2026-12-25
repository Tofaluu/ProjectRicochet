using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BackendServer.Migrations
{
    /// <inheritdoc />
    public partial class RaiseLongBoards : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Longer boards are worth more since the six ranks (RatingRules.Estimate): the stock moves up by as much as a new
            // board of its length does, keeping what its plays have taught it.
            migrationBuilder.Sql("""
                UPDATE rated_boards SET "Rating" = "Rating" + (CASE "Length" WHEN 9 THEN 30 WHEN 10 THEN 60 WHEN 11 THEN 110
                    WHEN 12 THEN 170 WHEN 13 THEN 230 WHEN 14 THEN 290 ELSE 360 END) WHERE "Length" >= 9;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                UPDATE rated_boards SET "Rating" = "Rating" - (CASE "Length" WHEN 9 THEN 30 WHEN 10 THEN 60 WHEN 11 THEN 110
                    WHEN 12 THEN 170 WHEN 13 THEN 230 WHEN 14 THEN 290 ELSE 360 END) WHERE "Length" >= 9;
                """);
        }
    }
}

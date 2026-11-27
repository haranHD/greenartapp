using System;
using Microsoft.EntityFrameworkCore.Migrations;
using NetTopologySuite.Geometries;

#nullable disable

namespace Greenart.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddAreaMarketValuation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "area_market_locations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Latitude = table.Column<double>(type: "double precision", nullable: false),
                    Longitude = table.Column<double>(type: "double precision", nullable: false),
                    Locality = table.Column<string>(type: "character varying(180)", maxLength: 180, nullable: false),
                    Taluk = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    District = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    State = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    FirstSearchedUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LastSearchedUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    SearchCount = table.Column<long>(type: "bigint", nullable: false),
                    CategoryHits = table.Column<long>(type: "bigint", nullable: false),
                    CategoryMisses = table.Column<long>(type: "bigint", nullable: false),
                    Location = table.Column<Point>(type: "geography(Point,4326)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_area_market_locations", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "area_market_research",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    LocationId = table.Column<Guid>(type: "uuid", nullable: false),
                    Category = table.Column<int>(type: "integer", nullable: false),
                    RequestedUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    DueUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    StartedUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LeaseExpiresUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CompletedUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ExpiresUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    InvalidatedUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Status = table.Column<string>(type: "text", nullable: false),
                    Failure = table.Column<string>(type: "text", nullable: true),
                    RequestedBy = table.Column<string>(type: "text", nullable: true),
                    Retry = table.Column<int>(type: "integer", nullable: false),
                    RadiusMeters = table.Column<int>(type: "integer", nullable: false),
                    ReservedCalls = table.Column<int>(type: "integer", nullable: false),
                    ProviderCalls = table.Column<int>(type: "integer", nullable: false),
                    Tokens = table.Column<int>(type: "integer", nullable: false),
                    Model = table.Column<string>(type: "text", nullable: false),
                    ModelVersion = table.Column<string>(type: "text", nullable: false),
                    PromptVersion = table.Column<string>(type: "text", nullable: false),
                    MethodologyVersion = table.Column<string>(type: "text", nullable: false),
                    ResearchedUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CentralPerCent = table.Column<decimal>(type: "numeric(20,2)", precision: 20, scale: 2, nullable: true),
                    LowPerCent = table.Column<decimal>(type: "numeric(20,2)", precision: 20, scale: 2, nullable: true),
                    HighPerCent = table.Column<decimal>(type: "numeric(20,2)", precision: 20, scale: 2, nullable: true),
                    EvidenceJson = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_area_market_research", x => x.Id);
                    table.ForeignKey(
                        name: "FK_area_market_research_area_market_locations_LocationId",
                        column: x => x.LocationId,
                        principalTable: "area_market_locations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_area_market_locations_Latitude_Longitude_Locality_Taluk_Dis~",
                table: "area_market_locations",
                columns: new[] { "Latitude", "Longitude", "Locality", "Taluk", "District", "State" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_area_market_locations_Location",
                table: "area_market_locations",
                column: "Location")
                .Annotation("Npgsql:IndexMethod", "gist");

            migrationBuilder.CreateIndex(
                name: "IX_area_market_research_LocationId_Category",
                table: "area_market_research",
                columns: new[] { "LocationId", "Category" },
                unique: true,
                filter: "\"Status\" IN ('Queued', 'Running')");

            migrationBuilder.CreateIndex(
                name: "IX_area_market_research_LocationId_Category_CompletedUtc",
                table: "area_market_research",
                columns: new[] { "LocationId", "Category", "CompletedUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_area_market_research_StartedUtc",
                table: "area_market_research",
                column: "StartedUtc");

            migrationBuilder.CreateIndex(
                name: "IX_area_market_research_Status_DueUtc",
                table: "area_market_research",
                columns: new[] { "Status", "DueUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "area_market_research");

            migrationBuilder.DropTable(
                name: "area_market_locations");
        }
    }
}

using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Staffing.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class CreateImportIssueTable : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "import_issue",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ImportId = table.Column<long>(type: "bigint", nullable: false),
                    Severity = table.Column<int>(type: "integer", nullable: false),
                    IssueCode = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    Message = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    SheetName = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    Row = table.Column<int>(type: "integer", nullable: true),
                    Col = table.Column<int>(type: "integer", nullable: true),
                    HeaderPath = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    HeaderPathNormalized = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    MetricKey = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    RawValue = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_import_issue", x => x.Id);
                    table.ForeignKey(
                        name: "FK_import_issue_report_import_ImportId",
                        column: x => x.ImportId,
                        principalTable: "report_import",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_import_issue_ImportId",
                table: "import_issue",
                column: "ImportId");

            migrationBuilder.CreateIndex(
                name: "IX_import_issue_ImportId_Severity",
                table: "import_issue",
                columns: new[] { "ImportId", "Severity" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "import_issue");
        }
    }
}

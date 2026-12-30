using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Promuse.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ContentReleases : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "content_releases",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    platform = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    manifest_sha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    manifest = table.Column<string>(type: "jsonb", nullable: false),
                    code_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    sealed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_content_releases", x => x.id);
                    table.ForeignKey(
                        name: "fk_content_releases_accounts_created_by",
                        column: x => x.created_by,
                        principalTable: "accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "content_activations",
                columns: table => new
                {
                    version = table.Column<int>(type: "integer", nullable: false),
                    release_id = table.Column<Guid>(type: "uuid", nullable: false),
                    platform = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    code_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    activated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    activated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    note = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_content_activations", x => x.version);
                    table.CheckConstraint("ck_content_activations_positive", "version > 0");
                    table.ForeignKey(
                        name: "fk_content_activations_accounts_activated_by",
                        column: x => x.activated_by,
                        principalTable: "accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_content_activations_content_releases_release_id",
                        column: x => x.release_id,
                        principalTable: "content_releases",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_content_activations_activated_by",
                table: "content_activations",
                column: "activated_by");

            migrationBuilder.CreateIndex(
                name: "ix_content_activations_platform_code_hash_version",
                table: "content_activations",
                columns: new[] { "platform", "code_hash", "version" },
                descending: new[] { false, false, true });

            migrationBuilder.CreateIndex(
                name: "ix_content_activations_release_id",
                table: "content_activations",
                column: "release_id");

            migrationBuilder.CreateIndex(
                name: "ix_content_releases_created_at",
                table: "content_releases",
                column: "created_at");

            migrationBuilder.CreateIndex(
                name: "ix_content_releases_created_by",
                table: "content_releases",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "ix_content_releases_platform_manifest_sha256",
                table: "content_releases",
                columns: new[] { "platform", "manifest_sha256" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "content_activations");

            migrationBuilder.DropTable(
                name: "content_releases");
        }
    }
}

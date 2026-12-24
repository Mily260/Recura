using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Recura.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class AddOidcAndAdmin : Migration
{
    private static readonly string[] ExternalLoginProviderSubjectColumns = ["provider_id", "subject"];

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterColumn<string>(
            name: "password_hash",
            table: "users",
            type: "text",
            nullable: true,
            oldClrType: typeof(string),
            oldType: "text");

        migrationBuilder.AddColumn<bool>(
            name: "is_admin",
            table: "users",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.CreateTable(
            name: "oidc_providers",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                slug = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                display_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                issuer = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                client_id = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                client_secret_encrypted = table.Column<string>(type: "text", nullable: true),
                scopes = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false, defaultValue: "openid profile email"),
                is_enabled = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                auto_register = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_oidc_providers", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "user_external_logins",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                provider_id = table.Column<Guid>(type: "uuid", nullable: false),
                subject = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                email = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_user_external_logins", x => x.id);
                table.ForeignKey(
                    name: "FK_user_external_logins_oidc_providers_provider_id",
                    column: x => x.provider_id,
                    principalTable: "oidc_providers",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_user_external_logins_users_user_id",
                    column: x => x.user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_oidc_providers_slug",
            table: "oidc_providers",
            column: "slug",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_user_external_logins_provider_subject",
            table: "user_external_logins",
            columns: ExternalLoginProviderSubjectColumns,
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_user_external_logins_user_id",
            table: "user_external_logins",
            column: "user_id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "user_external_logins");

        migrationBuilder.DropTable(
            name: "oidc_providers");

        migrationBuilder.DropColumn(
            name: "is_admin",
            table: "users");

        migrationBuilder.AlterColumn<string>(
            name: "password_hash",
            table: "users",
            type: "text",
            nullable: false,
            defaultValue: "",
            oldClrType: typeof(string),
            oldType: "text",
            oldNullable: true);
    }
}

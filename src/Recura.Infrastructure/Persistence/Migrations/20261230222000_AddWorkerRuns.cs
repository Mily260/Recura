using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Recura.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class AddWorkerRuns : Migration
{
    private static readonly string[] NotificationLogStatusSentAtColumns = ["status", "sent_at"];
    private static readonly string[] WorkerRunNameStartedAtColumns = ["worker_name", "started_at"];
    private static readonly bool[] WorkerRunNameStartedAtDescending = [false, true];

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "worker_runs",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                worker_name = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                trigger_source = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                duration_ms = table.Column<long>(type: "bigint", nullable: true),
                summary_json = table.Column<string>(type: "jsonb", nullable: true),
                error_message = table.Column<string>(type: "text", nullable: true),
                triggered_by_user_id = table.Column<Guid>(type: "uuid", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_worker_runs", x => x.id);
                table.ForeignKey(
                    name: "FK_worker_runs_users_triggered_by_user_id",
                    column: x => x.triggered_by_user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
            });

        migrationBuilder.CreateIndex(
            name: "ix_notification_logs_status_sent_at",
            table: "notification_logs",
            columns: NotificationLogStatusSentAtColumns);

        migrationBuilder.CreateIndex(
            name: "ix_worker_runs_name_started_at",
            table: "worker_runs",
            columns: WorkerRunNameStartedAtColumns,
            descending: WorkerRunNameStartedAtDescending);

        migrationBuilder.CreateIndex(
            name: "IX_worker_runs_triggered_by_user_id",
            table: "worker_runs",
            column: "triggered_by_user_id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "worker_runs");

        migrationBuilder.DropIndex(
            name: "ix_notification_logs_status_sent_at",
            table: "notification_logs");
    }
}

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Grant.Audit.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261210091342_InitialAudit : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema(
            name: "audit");

        migrationBuilder.CreateTable(
            name: "anchor",
            schema: "audit",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false),
                Sequence = table.Column<long>(type: "bigint", nullable: false),
                Hash = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false),
                PurgedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_anchor", x => x.Id);
                table.CheckConstraint("CK_anchor_Singleton", "\"Id\" = 1");
            });

        migrationBuilder.CreateTable(
            name: "records",
            schema: "audit",
            columns: table => new
            {
                Sequence = table.Column<long>(type: "bigint", nullable: false),
                EventId = table.Column<Guid>(type: "uuid", nullable: false),
                OccurredAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                Actor = table.Column<string>(type: "character varying(255)", unicode: false, maxLength: 255, nullable: false),
                Action = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                Category = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                Outcome = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                Targets = table.Column<string>(type: "jsonb", nullable: false),
                Reason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                Details = table.Column<string>(type: "jsonb", nullable: true),
                ClientAddress = table.Column<string>(type: "character varying(45)", maxLength: 45, nullable: true),
                UserAgent = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                TraceId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                PreviousHash = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false),
                Hash = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_records", x => x.Sequence);
            });

        migrationBuilder.CreateIndex(
            name: "IX_records_Action",
            schema: "audit",
            table: "records",
            column: "Action");

        migrationBuilder.CreateIndex(
            name: "IX_records_Actor",
            schema: "audit",
            table: "records",
            column: "Actor");

        migrationBuilder.CreateIndex(
            name: "IX_records_EventId",
            schema: "audit",
            table: "records",
            column: "EventId",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_records_OccurredAt",
            schema: "audit",
            table: "records",
            column: "OccurredAt");

        // Where the chain starts: the genesis, until a purge moves it.
        migrationBuilder.Sql("""
            INSERT INTO audit.anchor ("Id", "Sequence", "Hash", "PurgedAt")
            VALUES (1, 0, '0000000000000000000000000000000000000000000000000000000000000000', NULL);
            """);

        // Append-only: no update, no truncate, and no delete but the retention purge's, which
        // raises the transaction-local flag only inside audit.purge_before.
        migrationBuilder.Sql("""
            CREATE FUNCTION audit.refuse_change() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                IF TG_OP IN ('DELETE', 'UPDATE') AND current_setting('grant.audit_purge', true) = 'on' THEN
                    RETURN CASE TG_OP WHEN 'DELETE' THEN OLD ELSE NEW END;
                END IF;
                RAISE EXCEPTION 'The audit trail is append-only: % on %.% is refused.', TG_OP, TG_TABLE_SCHEMA, TG_TABLE_NAME
                    USING ERRCODE = 'insufficient_privilege';
            END
            $$;

            CREATE TRIGGER records_append_only BEFORE UPDATE OR DELETE ON audit.records
                FOR EACH ROW EXECUTE FUNCTION audit.refuse_change();
            CREATE TRIGGER records_no_truncate BEFORE TRUNCATE ON audit.records
                FOR EACH STATEMENT EXECUTE FUNCTION audit.refuse_change();
            CREATE TRIGGER anchor_purge_only BEFORE INSERT OR UPDATE OR DELETE ON audit.anchor
                FOR EACH ROW EXECUTE FUNCTION audit.refuse_change();
            CREATE TRIGGER anchor_no_truncate BEFORE TRUNCATE ON audit.anchor
                FOR EACH STATEMENT EXECUTE FUNCTION audit.refuse_change();
            """);

        // The retention purge: under the chain's lock (5139241929459979588, AuditChainLock.Key), deletes the
        // oldest records up to the newest one recorded before the cutoff, and makes it the anchor.
        // SECURITY DEFINER: a host role granted only INSERT and SELECT on the records may run it.
        migrationBuilder.Sql("""
            CREATE FUNCTION audit.purge_before(cutoff timestamp with time zone) RETURNS bigint
            LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, audit AS $$
            DECLARE
                last_sequence bigint;
                last_hash character(64);
                purged bigint;
            BEGIN
                PERFORM pg_advisory_xact_lock(5139241929459979588);
                SELECT "Sequence", "Hash" INTO last_sequence, last_hash
                    FROM audit.records WHERE "RecordedAt" < cutoff ORDER BY "Sequence" DESC LIMIT 1;
                IF last_sequence IS NULL THEN
                    RETURN 0;
                END IF;
                PERFORM set_config('grant.audit_purge', 'on', true);
                DELETE FROM audit.records WHERE "Sequence" <= last_sequence;
                GET DIAGNOSTICS purged = ROW_COUNT;
                UPDATE audit.anchor SET "Sequence" = last_sequence, "Hash" = last_hash, "PurgedAt" = now();
                PERFORM set_config('grant.audit_purge', 'off', true);
                RETURN purged;
            END
            $$;
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("DROP FUNCTION audit.purge_before(timestamp with time zone);");

        migrationBuilder.DropTable(
            name: "anchor",
            schema: "audit");

        migrationBuilder.DropTable(
            name: "records",
            schema: "audit");

        migrationBuilder.Sql("DROP FUNCTION audit.refuse_change();");
    }
}

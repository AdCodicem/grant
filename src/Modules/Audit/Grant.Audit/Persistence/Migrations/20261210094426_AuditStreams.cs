using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Grant.Audit.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261210094426_AuditStreams : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "stream_cursors",
            schema: "audit",
            columns: table => new
            {
                Stream = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                Sequence = table.Column<long>(type: "bigint", nullable: false),
                SentAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_stream_cursors", x => x.Stream);
            });

        // The retention purge now goes no further than through_sequence, the slowest enabled
        // stream's cursor, so it never deletes a record not yet sent to every stream. Otherwise as
        // before: under the chain's lock (5139241929459979588, AuditChainLock.Key), SECURITY DEFINER.
        migrationBuilder.Sql("""
            DROP FUNCTION audit.purge_before(timestamp with time zone);

            CREATE FUNCTION audit.purge_before(cutoff timestamp with time zone, through_sequence bigint) RETURNS bigint
            LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, audit AS $$
            DECLARE
                last_sequence bigint;
                last_hash character(64);
                purged bigint;
            BEGIN
                PERFORM pg_advisory_xact_lock(5139241929459979588);
                SELECT "Sequence", "Hash" INTO last_sequence, last_hash
                    FROM audit.records WHERE "RecordedAt" < cutoff AND "Sequence" <= through_sequence
                    ORDER BY "Sequence" DESC LIMIT 1;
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
        migrationBuilder.Sql("""
            DROP FUNCTION audit.purge_before(timestamp with time zone, bigint);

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

        migrationBuilder.DropTable(
            name: "stream_cursors",
            schema: "audit");
    }
}

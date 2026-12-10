using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Grant.Audit.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261210104002_PurgeBounds : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            -- The purge's flag lets through deleting records and moving the anchor, nothing else.
            CREATE OR REPLACE FUNCTION audit.refuse_change() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                IF current_setting('grant.audit_purge', true) = 'on'
                    AND ((TG_OP = 'DELETE' AND TG_TABLE_NAME = 'records') OR (TG_OP = 'UPDATE' AND TG_TABLE_NAME = 'anchor')) THEN
                    RETURN CASE TG_OP WHEN 'DELETE' THEN OLD ELSE NEW END;
                END IF;
                RAISE EXCEPTION 'The audit trail is append-only: % on %.% is refused.', TG_OP, TG_TABLE_SCHEMA, TG_TABLE_NAME
                    USING ERRCODE = 'insufficient_privilege';
            END
            $$;

            -- Every purge, whoever ran it: insert-only, kept forever.
            CREATE TABLE audit.purges (
                "Id" bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
                "PurgedAt" timestamp with time zone NOT NULL,
                "Cutoff" timestamp with time zone NOT NULL,
                "ThroughSequence" bigint NOT NULL,
                "Purged" bigint NOT NULL,
                "AnchorHash" character(64) NOT NULL,
                "PurgedBy" name NOT NULL);
            CREATE TRIGGER purges_append_only BEFORE UPDATE OR DELETE ON audit.purges
                FOR EACH ROW EXECUTE FUNCTION audit.refuse_change();
            CREATE TRIGGER purges_no_truncate BEFORE TRUNCATE ON audit.purges
                FOR EACH STATEMENT EXECUTE FUNCTION audit.refuse_change();

            CREATE OR REPLACE FUNCTION audit.purge_before(cutoff timestamp with time zone, through_sequence bigint) RETURNS bigint
            LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, audit AS $$
            DECLARE
                newest timestamp with time zone;
                last_sequence bigint;
                last_hash character(64);
                purged bigint;
            BEGIN
                PERFORM pg_advisory_xact_lock(5139241929459979588);
                -- Whoever calls it, the purge keeps the 90 days before the newest record, the shortest
                -- retention allowed: the host's role cannot erase the recent trail, and every purge is
                -- logged in audit.purges, which nothing can change.
                SELECT max("RecordedAt") INTO newest FROM audit.records;
                IF newest IS NULL THEN
                    RETURN 0;
                END IF;
                IF cutoff > newest - interval '90 days' THEN
                    RAISE EXCEPTION 'The audit trail keeps at least 90 days: a purge before % is refused.', cutoff
                        USING ERRCODE = 'insufficient_privilege';
                END IF;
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
                INSERT INTO audit.purges ("PurgedAt", "Cutoff", "ThroughSequence", "Purged", "AnchorHash", "PurgedBy")
                    VALUES (now(), cutoff, last_sequence, purged, last_hash, session_user);
                RETURN purged;
            END
            $$;
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE OR REPLACE FUNCTION audit.purge_before(cutoff timestamp with time zone, through_sequence bigint) RETURNS bigint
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

            DROP TABLE audit.purges;

            CREATE OR REPLACE FUNCTION audit.refuse_change() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                IF current_setting('grant.audit_purge', true) = 'on'
                    AND (TG_OP = 'DELETE' OR (TG_OP = 'UPDATE' AND TG_TABLE_NAME = 'anchor')) THEN
                    RETURN CASE TG_OP WHEN 'DELETE' THEN OLD ELSE NEW END;
                END IF;
                RAISE EXCEPTION 'The audit trail is append-only: % on %.% is refused.', TG_OP, TG_TABLE_SCHEMA, TG_TABLE_NAME
                    USING ERRCODE = 'insufficient_privilege';
            END
            $$;

            """);
    }
}

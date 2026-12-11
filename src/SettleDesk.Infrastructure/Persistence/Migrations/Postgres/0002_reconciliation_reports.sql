-- Reconciliation reports (Phase 6). The leftovers of a report are one JSON text column.

CREATE TABLE IF NOT EXISTS reconciliation_reports (
    "Id" uuid NOT NULL PRIMARY KEY,
    "RunId" varchar(80) NOT NULL,
    "Status" varchar(32) NOT NULL,
    "StartedAt" timestamptz NOT NULL,
    "ComparedAt" timestamptz NULL,
    "CompletedAt" timestamptz NULL,
    "InvoicesChecked" integer NOT NULL,
    "DeliveriesChecked" integer NOT NULL,
    "SettlementLinesChecked" integer NOT NULL,
    "DocumentsChecked" integer NOT NULL,
    "LeftoverCount" integer NOT NULL,
    "Leftovers" text NOT NULL,
    "FailureReason" varchar(1000) NULL
);

CREATE UNIQUE INDEX {{ASYNC}} IF NOT EXISTS "IX_reconciliation_reports_RunId" ON reconciliation_reports ("RunId");
CREATE INDEX {{ASYNC}} IF NOT EXISTS "IX_reconciliation_reports_StartedAt" ON reconciliation_reports ("StartedAt");

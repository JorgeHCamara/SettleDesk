-- SettleDesk schema for PostgreSQL and Aurora DSQL, written by hand (docs/DECISIONS.md, ADR-0009 and ADR-0048).
-- Rules that keep it valid on Aurora DSQL:
--   * no foreign keys, sequences, triggers or JSON column types;
--   * every statement runs in its own transaction (the migrator does that);
--   * {{ASYNC}} becomes ASYNC on Aurora DSQL and nothing on PostgreSQL;
--   * every statement can run twice (IF NOT EXISTS), because a run can stop half way.
-- The same tables, columns and indexes as the SQL Server migrations, without the foreign keys.
-- The application checks references instead (ReferenceGuardInterceptor).

CREATE TABLE IF NOT EXISTS counterparties (
    "Id" uuid NOT NULL PRIMARY KEY,
    "Country" varchar(2) NOT NULL,
    "Name" varchar(200) NOT NULL,
    "Type" varchar(32) NOT NULL
);

CREATE TABLE IF NOT EXISTS contracts (
    "Id" uuid NOT NULL PRIMARY KEY,
    "BuyerId" uuid NOT NULL,
    "Commodity" varchar(100) NOT NULL,
    "ContractDate" date NOT NULL,
    "Currency" varchar(3) NOT NULL,
    "Incoterm" varchar(3) NOT NULL,
    "Quantity" numeric(18,4) NOT NULL,
    "Reference" varchar(32) NOT NULL,
    "SellerId" uuid NOT NULL,
    "Unit" varchar(16) NOT NULL,
    "UnitPrice" numeric(18,4) NOT NULL
);

CREATE TABLE IF NOT EXISTS deliveries (
    "Id" uuid NOT NULL PRIMARY KEY,
    "ContractId" uuid NOT NULL,
    "DestinationPort" varchar(100) NOT NULL,
    "OriginPort" varchar(100) NOT NULL,
    "PlannedArrival" date NOT NULL,
    "PlannedQuantity" numeric(18,4) NOT NULL,
    "RealizedOn" date NULL,
    "RealizedQuantity" numeric(18,4) NULL,
    "Status" varchar(32) NOT NULL
);

CREATE TABLE IF NOT EXISTS users (
    "Id" uuid NOT NULL PRIMARY KEY,
    "CounterpartyId" uuid NULL,
    "DisplayName" varchar(100) NOT NULL,
    "Email" varchar(254) NOT NULL,
    "IsActive" boolean NOT NULL,
    "PasswordHash" varchar(256) NOT NULL,
    "Role" varchar(32) NOT NULL
);

CREATE TABLE IF NOT EXISTS submissions (
    "Id" uuid NOT NULL PRIMARY KEY,
    "ContractReference" varchar(32) NULL,
    "SubmittedAt" timestamptz NOT NULL,
    "SubmittedByUserId" uuid NOT NULL
);

CREATE TABLE IF NOT EXISTS documents (
    "Id" uuid NOT NULL PRIMARY KEY,
    "ContentType" varchar(100) NOT NULL,
    "FileName" varchar(255) NOT NULL,
    "SizeBytes" bigint NOT NULL,
    "StorageKey" varchar(512) NOT NULL,
    "SubmissionId" uuid NOT NULL,
    "Type" varchar(32) NOT NULL,
    "UploadedAt" timestamptz NOT NULL,
    "UploadedByUserId" uuid NOT NULL
);

CREATE TABLE IF NOT EXISTS invoices (
    "Id" uuid NOT NULL PRIMARY KEY,
    "Amount" numeric(18,2) NOT NULL,
    "ContractId" uuid NULL,
    "CreatedAt" timestamptz NOT NULL,
    "Currency" varchar(3) NOT NULL,
    "DeliveryId" uuid NULL,
    "DocumentId" uuid NOT NULL,
    "IssuerCounterpartyId" uuid NULL,
    "IssuerKey" varchar(100) NOT NULL,
    "IssuerName" varchar(200) NOT NULL,
    "Quantity" numeric(18,4) NOT NULL,
    "QuantityUnit" varchar(16) NOT NULL,
    "Reference" varchar(64) NOT NULL,
    "ReleasedAt" timestamptz NULL,
    "ReleasedBy" varchar(200) NULL,
    "Status" varchar(32) NOT NULL,
    "SubmissionId" uuid NOT NULL
);

CREATE TABLE IF NOT EXISTS discrepancies (
    "Id" uuid NOT NULL PRIMARY KEY,
    "Actual" varchar(100) NOT NULL,
    "Detail" varchar(500) NOT NULL,
    "Expected" varchar(100) NOT NULL,
    "InvoiceId" uuid NOT NULL,
    "RaisedAt" timestamptz NOT NULL,
    "ResolutionNote" varchar(1000) NULL,
    "ResolvedAt" timestamptz NULL,
    "ResolvedBy" varchar(200) NULL,
    "Status" varchar(32) NOT NULL,
    "Type" varchar(32) NOT NULL
);

CREATE TABLE IF NOT EXISTS settlement_lines (
    "Id" uuid NOT NULL PRIMARY KEY,
    "Amount" numeric(18,2) NOT NULL,
    "ContractId" uuid NULL,
    "CreatedAt" timestamptz NOT NULL,
    "Currency" varchar(3) NOT NULL,
    "DeliveryId" uuid NULL,
    "InvoiceId" uuid NOT NULL,
    "Quantity" numeric(18,4) NOT NULL
);

CREATE TABLE IF NOT EXISTS audit_entries (
    "Id" uuid NOT NULL PRIMARY KEY,
    "Action" varchar(64) NOT NULL,
    "Actor" varchar(200) NOT NULL,
    "At" timestamptz NOT NULL,
    "Detail" varchar(1000) NOT NULL,
    "EntityId" uuid NOT NULL,
    "EntityType" varchar(32) NOT NULL
);

CREATE UNIQUE INDEX {{ASYNC}} IF NOT EXISTS "IX_counterparties_Name" ON counterparties ("Name");
CREATE INDEX {{ASYNC}} IF NOT EXISTS "IX_contracts_BuyerId" ON contracts ("BuyerId");
CREATE UNIQUE INDEX {{ASYNC}} IF NOT EXISTS "IX_contracts_Reference" ON contracts ("Reference");
CREATE INDEX {{ASYNC}} IF NOT EXISTS "IX_contracts_SellerId" ON contracts ("SellerId");
CREATE INDEX {{ASYNC}} IF NOT EXISTS "IX_deliveries_ContractId" ON deliveries ("ContractId");
CREATE INDEX {{ASYNC}} IF NOT EXISTS "IX_users_CounterpartyId" ON users ("CounterpartyId");
CREATE UNIQUE INDEX {{ASYNC}} IF NOT EXISTS "IX_users_Email" ON users ("Email");
CREATE INDEX {{ASYNC}} IF NOT EXISTS "IX_submissions_SubmittedByUserId" ON submissions ("SubmittedByUserId");
CREATE UNIQUE INDEX {{ASYNC}} IF NOT EXISTS "IX_documents_StorageKey" ON documents ("StorageKey");
CREATE INDEX {{ASYNC}} IF NOT EXISTS "IX_documents_SubmissionId" ON documents ("SubmissionId");
CREATE INDEX {{ASYNC}} IF NOT EXISTS "IX_documents_UploadedByUserId" ON documents ("UploadedByUserId");
CREATE INDEX {{ASYNC}} IF NOT EXISTS "IX_invoices_ContractId" ON invoices ("ContractId");
CREATE INDEX {{ASYNC}} IF NOT EXISTS "IX_invoices_DeliveryId" ON invoices ("DeliveryId");
CREATE INDEX {{ASYNC}} IF NOT EXISTS "IX_invoices_DocumentId" ON invoices ("DocumentId");
CREATE INDEX {{ASYNC}} IF NOT EXISTS "IX_invoices_Status" ON invoices ("Status");
CREATE UNIQUE INDEX {{ASYNC}} IF NOT EXISTS "IX_invoices_Reference_IssuerKey" ON invoices ("Reference", "IssuerKey");
CREATE INDEX {{ASYNC}} IF NOT EXISTS "IX_discrepancies_InvoiceId" ON discrepancies ("InvoiceId");
CREATE UNIQUE INDEX {{ASYNC}} IF NOT EXISTS "IX_settlement_lines_InvoiceId" ON settlement_lines ("InvoiceId");
CREATE INDEX {{ASYNC}} IF NOT EXISTS "IX_audit_entries_At" ON audit_entries ("At");
CREATE INDEX {{ASYNC}} IF NOT EXISTS "IX_audit_entries_EntityId" ON audit_entries ("EntityId");

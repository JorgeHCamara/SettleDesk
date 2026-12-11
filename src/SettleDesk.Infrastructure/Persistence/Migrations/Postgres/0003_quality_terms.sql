-- Quality terms (Phase 7): the contract's grade and dockage allowance, what the unload
-- found, and the price adjustment a quality discrepancy carries. All nullable, no defaults,
-- so the statements are also valid on Aurora DSQL.

ALTER TABLE contracts ADD COLUMN IF NOT EXISTS "Grade" varchar(50) NULL;
ALTER TABLE contracts ADD COLUMN IF NOT EXISTS "DockageAllowancePercent" numeric(5,2) NULL;

ALTER TABLE deliveries ADD COLUMN IF NOT EXISTS "RealizedGrade" varchar(50) NULL;
ALTER TABLE deliveries ADD COLUMN IF NOT EXISTS "RealizedDockagePercent" numeric(5,2) NULL;

ALTER TABLE discrepancies ADD COLUMN IF NOT EXISTS "PriceAdjustmentPerUnit" numeric(18,4) NULL;

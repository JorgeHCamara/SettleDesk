export type UserRole = 'Forwarder' | 'Broker' | 'Shipper' | 'Analyst' | 'Operator';

export interface User {
  id: string;
  email: string;
  displayName: string;
  role: UserRole;
}

export interface LoginResponse {
  accessToken: string;
  expiresAtUtc: string;
  user: User;
}

export interface Contract {
  id: string;
  reference: string;
  commodity: string;
  quantity: number;
  unit: string;
  unitPrice: number;
  currency: string;
  totalValue: number;
  incoterm: string;
  seller: string;
  buyer: string;
  contractDate: string;
  grade: string | null;
  dockageAllowancePercent: number | null;
}

export type DocumentStatus =
  | 'RECEIVED'
  | 'EXTRACTING'
  | 'EXTRACTED'
  | 'MATCHING'
  | 'COMPLETED'
  | 'NEEDS_ATTENTION'
  | 'QUARANTINED';

export interface DocumentAttempt {
  at: string;
  stage: 'Upload' | 'Extract' | 'Match';
  outcome: 'Succeeded' | 'Failed';
  receiveCount: number | null;
  error: string | null;
}

export interface ExtractedParties {
  seller: string | null;
  buyer: string | null;
  broker: string | null;
  carrier: string | null;
}

/** The structured fields read from one trade document. Fields a document type does not carry are null. */
export interface ExtractedDocument {
  documentType: 'BillOfLading' | 'CommercialInvoice' | 'PackingList';
  documentReference: string;
  contractReference: string | null;
  parties: ExtractedParties;
  commodity: string | null;
  quantity: number | null;
  quantityUnit: string | null;
  grossWeightKg: number | null;
  netWeightKg: number | null;
  currency: string | null;
  unitPrice: number | null;
  totalAmount: number | null;
  documentDate: string | null;
  portOfLoading: string | null;
  portOfDischarge: string | null;
}

export interface TrackedDocument {
  documentId: string;
  submissionId: string;
  fileName: string;
  sizeBytes: number;
  status: DocumentStatus;
  uploadedAt: string;
  updatedAt: string;
  attempts: DocumentAttempt[];
  extraction: ExtractedDocument | null;
}

export interface Submission {
  submissionId: string;
  contractReference: string | null;
  submittedAt: string;
  documents: TrackedDocument[];
}

/** RFC 7807 problem details, as the API returns them. */
export interface ProblemDetails {
  title?: string;
  detail?: string;
  status?: number;
  errors?: Record<string, string[]>;
}

export interface Delivery {
  id: string;
  contractId: string;
  contractReference: string;
  plannedQuantity: number;
  realizedQuantity: number | null;
  unit: string;
  status: 'Pending' | 'Realized';
  originPort: string;
  destinationPort: string;
  plannedArrival: string;
  realizedOn: string | null;
  contractGrade: string | null;
  dockageAllowancePercent: number | null;
  realizedGrade: string | null;
  realizedDockagePercent: number | null;
}

export type DiscrepancyType = 'QuantityMismatch' | 'AmountMismatch' | 'MissingContract' | 'QualityAdjustment';

export interface Discrepancy {
  id: string;
  type: DiscrepancyType;
  expected: string;
  actual: string;
  detail: string;
  status: 'Open' | 'Resolved';
  raisedAt: string;
  resolutionNote: string | null;
  resolvedBy: string | null;
  resolvedAt: string | null;
  /** For a quality adjustment: the change to the contract price per unit. Negative is a reduction. */
  priceAdjustmentPerUnit: number | null;
}

export type InvoiceStatus = 'Draft' | 'Matched' | 'Held' | 'Released';

export interface Invoice {
  id: string;
  reference: string;
  issuerName: string;
  contractId: string | null;
  contractReference: string | null;
  deliveryId: string | null;
  documentId: string;
  amount: number;
  currency: string;
  quantity: number;
  quantityUnit: string;
  status: InvoiceStatus;
  createdAt: string;
  releasedBy: string | null;
  releasedAt: string | null;
  discrepancies: Discrepancy[];
}

/** The analyst's desk: invoices held by a discrepancy, and matched invoices waiting for release. */
export interface SettlementQueue {
  held: Invoice[];
  proposed: Invoice[];
}

export interface QueueDepth {
  queue: string;
  isDeadLetter: boolean;
  visible: number;
  inFlight: number;
}

export type PipelineQueue = 'ingest' | 'match';

/** One message in a dead-letter queue, with what the ledger knows about its document. */
export interface DeadLetter {
  messageId: string;
  queue: string;
  documentId: string | null;
  submissionId: string | null;
  storageKey: string | null;
  sentAt: string | null;
  ledgerStatus: string | null;
  lastError: string | null;
}

export interface RedriveResult {
  runId: string;
  queue: string;
  moved: number;
  alreadyRun: boolean;
}

/** The answer to a rerun. alreadyRun: this key was used before for the document, nothing was sent again. */
export interface RerunResult {
  runId: string;
  documentId: string;
  queue: string | null;
  alreadyRun: boolean;
  detail: string;
}

export interface LedgerAttempt {
  at: string;
  stage: string;
  outcome: string;
  receiveCount: number | null;
  error: string | null;
  note: string | null;
}

export interface LedgerDocument {
  documentId: string;
  submissionId: string;
  status: string;
  storageKey: string;
  updatedAt: string;
  attempts: LedgerAttempt[];
}

export interface LabState {
  flags: { extractDelaySeconds: number; slowSqlMilliseconds: number; apiFault: boolean };
  consumers: { queue: string; enabled: boolean; state: string }[];
  consumerError: string | null;
  trafficRunning: boolean;
  trafficRequests: number;
  trafficError: string | null;
  anyFailureOn: boolean;
}

export interface LabAction {
  failure: string;
  detail: string;
  documentIds: string[];
}

export type LabFailure = 'poison' | 'timeout' | 'slow-sql' | 'backlog' | 'duplicate' | 'bad-deploy';

export type ReconciliationStatus = 'Running' | 'Completed' | 'Failed';

/** One reconciliation run: what it checked and how many items it could not account for. */
export interface ReconciliationReport {
  id: string;
  runId: string;
  status: ReconciliationStatus;
  startedAt: string;
  completedAt: string | null;
  invoicesChecked: number;
  deliveriesChecked: number;
  settlementLinesChecked: number;
  documentsChecked: number;
  leftoverCount: number;
  failureReason: string | null;
}

export type LeftoverKind =
  | 'HeldInvoice'
  | 'UnreleasedInvoice'
  | 'ReleasedWithoutSettlementLine'
  | 'SettlementLineMismatch'
  | 'OrphanSettlementLine'
  | 'DeliveredNotInvoiced'
  | 'DeliveryOverdue'
  | 'StuckDocument';

/** One item a reconciliation run could not account for. kind is a LeftoverKind; a newer API may send others. */
export interface ReconciliationLeftover {
  kind: string;
  entityType: string;
  entityId: string;
  reference: string;
  detail: string;
}

export interface ReconciliationReportDetail extends ReconciliationReport {
  leftovers: ReconciliationLeftover[];
}

/** The answer to "run reconciliation now". alreadyRun: this key had started a run before, nothing new was started. */
export interface ReconciliationRunResult {
  runId: string;
  executionArn: string | null;
  alreadyRun: boolean;
}

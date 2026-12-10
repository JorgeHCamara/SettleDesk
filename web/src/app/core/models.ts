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

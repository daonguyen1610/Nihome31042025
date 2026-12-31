import type { RecordArchiveFields } from "../recordArchiveApi";

export type CustomerType = "Individual" | "Company";

export type CustomerRelationshipStatus = "Prospect" | "InProgress" | "Signed" | "Suspended";

export type CustomerGroup =
  "NoOpportunity" | "Opportunity" | "Quoted" | "Signed" | "ProjectCompleted";

export type CustomerActivityType =
  | "Call"
  | "Email"
  | "Meeting"
  | "Note"
  | "LegalRepresentativeAssigned"
  | "LegalRepresentativeCleared";

export interface CustomerContactResponse {
  id: number;
  fullName: string;
  position?: string;
  phone?: string;
  email?: string;
  isPrimary: boolean;
  isLegalRepresentative: boolean;
  legalRepresentativeSince?: string | null;
  createdAt: string;
  updatedAt: string;
}

export interface CustomerActivityResponse {
  id: number;
  type: CustomerActivityType;
  occurredAt: string;
  /** Set for an entry recorded for a day without a time: show this date. */
  occurredOn?: string | null;
  content: string;
  createdByUserId: number;
  createdByName?: string;
  createdAt: string;
  /** Date (yyyy-MM-dd) to call back or visit. */
  followUpDate?: string | null;
}

export type ContractCareActivityType = Extract<
  CustomerActivityType,
  "Call" | "Email" | "Meeting" | "Note"
>;

export interface ContractCareActivityResponse extends CustomerActivityResponse {
  contractId: number;
}

export interface ContractCareActivityListResponse {
  total: number;
  page: number;
  pageSize: number;
  items: ContractCareActivityResponse[];
}

export interface CustomerDocumentResponse {
  id: number;
  customerId: number;
  filePath: string;
  originalFileName: string;
  fileSize: number;
  contentType: string;
  label?: string;
  createdAt: string;
  uploadedByUserId?: number;
  uploadedByName?: string;
}

export interface CustomerResponse extends RecordArchiveFields {
  id: number;
  type: CustomerType;
  name: string;
  taxId?: string;
  address?: string;
  representativeName?: string;
  representativeBirthYear?: number | null;
  representativeAddress?: string | null;
  englishName?: string | null;
  legalRepresentativeContactId?: number | null;
  sourceCode: string;
  businessSectorCode?: string | null;
  businessDetail?: string | null;
  relationshipStatus: CustomerRelationshipStatus;
  group?: CustomerGroup;
  ownerUserId?: number;
  ownerName?: string;
  note?: string;
  createdAt: string;
  updatedAt: string;
  rowVersion: string;
  contacts: CustomerContactResponse[];
  activities: CustomerActivityResponse[];
}

export interface CustomerListResponse {
  statusCounts?: Record<string, number>;
  groupCounts: Record<CustomerGroup, number>;
  total: number;
  page: number;
  pageSize: number;
  items: CustomerResponse[];
}

export interface UpsertCustomerContactRequest {
  id?: number;
  fullName: string;
  position?: string;
  phone?: string;
  email?: string;
  isPrimary?: boolean;
  isLegalRepresentative?: boolean;
  duplicateOverrideReason?: string;
}

export interface CreateCustomerRequest {
  type: CustomerType;
  name: string;
  taxId?: string;
  address?: string;
  representativeName?: string;
  representativeBirthYear?: number | null;
  representativeAddress?: string | null;
  englishName?: string | null;
  sourceCode: string;
  businessSectorCode?: string | null;
  businessDetail?: string | null;
  ownerUserId?: number | null;
  note?: string;
  primaryContact: UpsertCustomerContactRequest;
  duplicateOverrideReason?: string;
}

export interface UpdateCustomerRequest {
  rowVersion?: string;
  type: CustomerType;
  name: string;
  taxId?: string;
  address?: string;
  representativeName?: string;
  representativeBirthYear?: number | null;
  representativeAddress?: string | null;
  englishName?: string | null;
  sourceCode: string;
  businessSectorCode?: string | null;
  businessDetail?: string | null;
  relationshipStatus: CustomerRelationshipStatus;
  ownerUserId?: number | null;
  note?: string;
  duplicateOverrideReason?: string;
}

export interface CreateCustomerActivityRequest {
  type: CustomerActivityType;
  content: string;
  occurredAt?: string;
  /** A care date with no time, today or earlier. */
  occurredOn?: string;
  followUpDate?: string;
}

export interface CustomerDuplicateDetail {
  field: "TaxId" | "Phone";
  value: string;
  existingCustomerId: number | null;
  existingCustomerName: string | null;
  existingCustomerArchived?: boolean;
  existingCustomerPurgeBlocking?: boolean;
  message: string;
}

export interface CustomerListParams {
  archived?: boolean;
  includeArchived?: boolean;
  type?: CustomerType;
  status?: CustomerRelationshipStatus;
  group?: CustomerGroup;
  ownerUserId?: number;
  sourceCode?: string;
  businessSectorCode?: string;
  search?: string;
  createdFrom?: string;
  createdTo?: string;
  page?: number;
  pageSize?: number;
}

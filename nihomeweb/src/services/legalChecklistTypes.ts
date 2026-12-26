export interface SaveLegalChecklistTemplate {
  code: string;
  nameVi: string;
  scopeVi: string;
  projectTypeCode?: string | null;
  scaleBandCode?: string | null;
  priority: number;
  items: { permitTypeCode: string; isRequired: boolean }[];
  rowVersion?: string;
}

export interface LegalChecklistOption {
  code: string;
  name: string;
}

export interface LegalPermitCatalogueUpdate {
  editVersion: string;
  requiredDocuments: string | null;
  processingDays: number | null;
}

export interface LegalPermitCatalogueItem extends LegalChecklistOption, LegalPermitCatalogueUpdate {
  requiredDocumentsEn: string | null;
  requiredDocumentsZh: string | null;
  requiredDocumentsJa: string | null;
}

export interface LegalChecklistOptions {
  projectTypes: LegalChecklistOption[];
  scaleBands: LegalChecklistOption[];
  permitTypes: LegalPermitCatalogueItem[];
}

export interface LegalChecklistTemplate extends SaveLegalChecklistTemplate {
  id: number;
  version: number;
  name: string;
  nameZh: string;
  nameJa: string;
  scope: string;
  scopeZh: string;
  scopeJa: string;
  status: "Draft" | "Published" | "Retired";
  createdByUserId: number;
  updatedByUserId: number;
  publishedByUserId?: number;
  createdByName?: string;
  updatedByName?: string;
  publishedByName?: string;
  publishedAt?: string;
  approvalReference?: string;
  rowVersion: string;
}

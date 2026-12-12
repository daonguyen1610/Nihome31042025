export interface SaveLegalChecklistTemplate {
  code: string;
  nameVi: string;
  scopeVi: string;
  items: { permitTypeCode: string; isRequired: boolean }[];
  rowVersion?: string;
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

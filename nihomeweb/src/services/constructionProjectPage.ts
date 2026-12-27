export interface ConstructionProjectPageParams {
  page: number;
  archived?: boolean;
  recordId?: number;
  contractId?: number;
  predecessorDirection?: "Upstream" | "Downstream";
  search?: string;
  status?: string;
  resourceType?: string;
}

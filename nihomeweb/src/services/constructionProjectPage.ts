export interface ConstructionProjectPageParams {
  page: number;
  recordId?: number;
  contractId?: number;
  predecessorDirection?: "Upstream" | "Downstream";
  search?: string;
}

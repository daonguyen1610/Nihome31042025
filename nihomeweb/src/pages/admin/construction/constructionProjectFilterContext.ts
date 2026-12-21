import { type ComponentProps, createContext } from "react";
import type { ProjectBar } from "@/components/admin/ProjectBar";

export const ConstructionProjectFilterContext = createContext<{
  projectId: number | null;
  projects: ComponentProps<typeof ProjectBar>["projects"];
  search: string;
  setSearch: (value: string) => void;
  select: (value: string) => void;
  loading: boolean;
  testId: string;
} | null>(null);

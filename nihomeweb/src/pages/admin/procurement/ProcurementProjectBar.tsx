import { useState, type ComponentProps } from "react";
import { useQuery } from "@tanstack/react-query";
import { ProjectBar } from "@/components/admin/ProjectBar";
import { useDebouncedValue } from "@/hooks/useDebouncedValue";
import { adminApi } from "@/services/adminApi";
import { useAppSelector } from "@/store";

export function ProcurementProjectBar({ projects, ...props }: ComponentProps<typeof ProjectBar>) {
  const [value, onChange] = useState("");
  const search = useDebouncedValue(value.trim());
  const userId = useAppSelector((state) => state.auth.user?.userId);
  const lookup = useQuery({
    queryKey: ["procurement-project-options", userId, search],
    queryFn: async () =>
      (await adminApi.listOperationalProjects({ page: 1, pageSize: 20, search })).data.items,
  });
  const options = (lookup.data ?? []).filter((item) => item.id !== props.selectedProjectId);
  return (
    <ProjectBar
      {...props}
      projects={[...projects, ...options]}
      search={{ value, onChange, loading: lookup.isFetching }}
    />
  );
}

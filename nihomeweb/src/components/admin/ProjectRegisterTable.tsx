import type { ReactNode } from "react";
import { PageEmpty } from "@/components/PageState";
import { formatDate } from "@/lib/displaySettings";
import { useI18n } from "@/lib/i18n";

interface ProjectRow {
  id: number;
  kind?: string;
  projectCode: string;
  projectName: string;
  updatedAt?: string;
}

interface Props<T extends ProjectRow> {
  rows: T[];
  register: string;
  testId?: string;
  emptyMessage: string;
  record: (row: T) => ReactNode;
  status: (row: T) => ReactNode;
}

export function ProjectRegisterTable<T extends ProjectRow>({
  rows,
  register,
  testId,
  emptyMessage,
  record,
  status,
}: Props<T>) {
  const { t, lang } = useI18n();
  const projects = register === "projects";
  const labels = [
    t(projects ? "operationalProjects.field.name" : `register.column.${register}`),
    t(projects ? "operationalProjects.field.code" : "register.column.project"),
    t("common.status"),
    t(register === "ifc" ? "ifcRelease.field.releaseDate" : "operationalProjects.field.updatedAt"),
  ];
  return (
    <table
      role="table"
      aria-label={labels[0]}
      data-testid={testId}
      className="block w-full text-left text-sm md:table md:table-fixed"
    >
      <thead className="hidden border-b bg-workspace text-xs font-medium text-muted-foreground md:table-header-group">
        <tr>
          <th scope="col" className="px-4 py-3 font-medium">
            {labels[0]}
          </th>
          <th scope="col" className="w-1/3 px-4 py-3 font-medium">
            {labels[1]}
          </th>
          <th scope="col" className="w-1/5 px-4 py-3 font-medium">
            {labels[2]}
          </th>
          <th scope="col" className="w-36 px-4 py-3 text-right font-medium">
            {labels[3]}
          </th>
        </tr>
      </thead>
      <tbody role="rowgroup" className="block divide-y divide-border md:table-row-group">
        {!rows.length && (
          <tr className="block md:table-row">
            <td colSpan={4} className="block md:table-cell">
              <PageEmpty message={emptyMessage} />
            </td>
          </tr>
        )}
        {rows.map((row) => (
          <tr
            role="row"
            key={`${row.kind ?? register}-${row.id}`}
            className="relative grid grid-cols-[minmax(0,1fr)_auto] gap-3 px-4 py-4 hover:bg-workspace focus-within:bg-info-soft md:table-row"
          >
            <td role="cell" className="col-span-2 min-w-0 [overflow-wrap:anywhere] md:px-4 md:py-3">
              <span className="mb-1 block text-xs text-muted-foreground md:hidden">
                {labels[0]}
              </span>
              {record(row)}
            </td>
            <td
              role="cell"
              className="col-span-2 min-w-0 [overflow-wrap:anywhere] text-muted-foreground md:px-4 md:py-3"
            >
              <span className="mb-1 block text-xs md:hidden">{labels[1]}</span>
              <span className="block font-mono text-xs font-medium text-muted-foreground">
                {row.projectCode}
              </span>
              {!projects && <span className="mt-1 block text-foreground">{row.projectName}</span>}
            </td>
            <td role="cell" className="min-w-0 [overflow-wrap:anywhere] md:px-4 md:py-3">
              <span className="mb-1 block text-xs text-muted-foreground md:hidden">
                {labels[2]}
              </span>
              {status(row)}
            </td>
            <td
              role="cell"
              className="text-right text-sm tabular-nums text-muted-foreground md:px-4 md:py-3"
            >
              <span className="mb-1 block md:hidden">{labels[3]}</span>
              {row.updatedAt && (
                <time dateTime={row.updatedAt}>{formatDate(row.updatedAt, lang)}</time>
              )}
            </td>
          </tr>
        ))}
      </tbody>
    </table>
  );
}

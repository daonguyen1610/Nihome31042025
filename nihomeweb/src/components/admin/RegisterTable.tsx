import type { ReactNode } from "react";
import type { LucideIcon } from "lucide-react";
import { ListPanelFrame } from "@/components/admin/ListLayout";
import { PageEmpty } from "@/components/PageState";
import { Button, type ButtonProps } from "@/components/ui/button";
import { todayIsoDate } from "@/lib/displaySettings";
import { useI18n } from "@/lib/i18n";
import { cn, rowAction } from "@/lib/utils";

export interface RegisterColumn<T> {
  header: string;
  /** Replaces the printed heading, such as with a select-all box; `header` still names the column. */
  headerContent?: ReactNode;
  cell: (row: T) => ReactNode;
  className?: string;
  cellClassName?: string;
}

/** One surface for a register: what it is for and its actions on top, the records below. */
export function RegisterPanel({
  note,
  actions,
  footer,
  children,
}: {
  note?: ReactNode;
  actions?: ReactNode;
  footer?: ReactNode;
  children: ReactNode;
}) {
  return (
    <ListPanelFrame
      toolbar={
        <>
          <div className="min-w-0 flex-1 basis-64 space-y-1.5 text-sm text-muted-foreground">
            {note}
          </div>
          {actions && <div className="flex flex-wrap gap-2">{actions}</div>}
        </>
      }
      footer={footer}
    >
      {children}
    </ListPanelFrame>
  );
}

/**
 * The records of one project register. The first column names the record; on a phone each row
 * becomes a block with that name on top, so nothing scrolls sideways.
 */
export function RegisterTable<T extends { id: number }>({
  label,
  rows,
  columns,
  emptyMessage,
  onOpen,
  selectedId,
  rowTestId,
  scrollClassName,
  rowClassName,
}: {
  label: string;
  rows: T[];
  columns: RegisterColumn<T>[];
  emptyMessage: string;
  onOpen?: (row: T) => void;
  selectedId?: number | null;
  rowTestId?: (row: T) => string;
  /** A height limit for a long list; the column headings stay in view while it scrolls. */
  scrollClassName?: string;
  /** Changes the phone block of a row, for example its number of columns. */
  rowClassName?: string;
}) {
  if (!rows.length) {
    return (
      <div className="p-3">
        <PageEmpty message={emptyMessage} />
      </div>
    );
  }
  return (
    // The panel clips what it cannot fit, so a table that is still too wide scrolls instead.
    <div
      className={cn("overflow-x-auto", scrollClassName)}
      // A framed list has to scroll by keyboard too.
      {...(scrollClassName && { role: "region", "aria-label": label, tabIndex: 0 })}
    >
      <table role="table" aria-label={label} className="block w-full text-left text-sm md:table">
        <thead className="sticky top-0 z-10 hidden border-b bg-card text-xs text-muted-foreground md:table-header-group">
          <tr>
            {columns.map((column) => (
              <th
                key={column.header}
                scope="col"
                className={cn("px-4 py-3 font-medium", column.className)}
              >
                {column.headerContent ?? column.header}
              </th>
            ))}
          </tr>
        </thead>
        <tbody role="rowgroup" className="block divide-y divide-border/80 md:table-row-group">
          {rows.map((row) => (
            <tr
              role="row"
              key={row.id}
              data-testid={rowTestId?.(row)}
              className={cn(
                "grid grid-cols-2 gap-x-3 gap-y-2.5 px-4 py-3.5 align-top md:table-row md:p-0",
                onOpen &&
                  "cursor-pointer hover:bg-workspace focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-inset focus-visible:ring-ring",
                row.id === selectedId && "bg-info-soft",
                rowClassName,
              )}
              {...(onOpen ? rowAction(() => onOpen(row)) : {})}
            >
              {columns.map((column, index) => (
                <td
                  role="cell"
                  key={column.header}
                  className={cn(
                    "min-w-0 break-words md:px-4 md:py-3",
                    index === 0 && "col-span-2",
                    column.cellClassName,
                  )}
                >
                  {index > 0 && (
                    <span className="mb-1 block text-xs text-muted-foreground md:hidden">
                      {column.header}
                    </span>
                  )}
                  {column.cell(row)}
                </td>
              ))}
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}

/** A row action: an icon in the table, the icon and its word where rows stack on a phone. */
export function RowButton({
  icon: Icon,
  label,
  className,
  ...props
}: ButtonProps & { icon: LucideIcon; label: string }) {
  return (
    <Button
      type="button"
      variant="ghost"
      size="sm"
      title={label}
      aria-label={label}
      className={cn("md:h-9 md:w-9 md:px-0 md:pointer-coarse:min-w-11", className)}
      {...props}
    >
      <Icon className="h-4 w-4" />
      <span className="md:hidden">{label}</span>
    </Button>
  );
}

/** A record's name over its code and short facts. */
export function RecordName({
  title,
  code,
  meta = [],
}: {
  title: ReactNode;
  code?: string;
  meta?: (string | null | undefined)[];
}) {
  return (
    <>
      <span className="block break-words font-semibold text-foreground">{title}</span>
      <span className="mt-1 block text-xs text-muted-foreground [overflow-wrap:anywhere]">
        {code && <span className="whitespace-nowrap font-mono text-foreground/80">{code}</span>}
        {meta.filter(Boolean).map((value, index) => (
          <span key={index}>
            {(code || index > 0) && " · "}
            {value}
          </span>
        ))}
      </span>
    </>
  );
}

/** Two dated facts of one record, such as what was planned and what happened. */
export function DatePair({ rows }: { rows: [label: string, value: string][] }) {
  return (
    <dl className="grid grid-cols-[auto_1fr] gap-x-2 gap-y-1 text-xs">
      {rows.map(([label, value]) => (
        <div key={label} className="contents">
          <dt className="whitespace-nowrap text-muted-foreground">{label}</dt>
          <dd className="font-mono tabular-nums">{value}</dd>
        </div>
      ))}
    </dl>
  );
}

/** How close a deadline is, in words. Late work is the only one that turns red. */
export function Deadline({ date, days }: { date?: string | null; days?: number | null }) {
  const { t } = useI18n();
  if (days == null && !date) return null;
  const left =
    days ?? Math.round((Date.parse(date!.slice(0, 10)) - Date.parse(todayIsoDate())) / 86_400_000);
  const key = left < 0 ? "late" : left > 0 ? "dueIn" : "dueToday";
  return (
    <span className={left < 0 ? "font-semibold text-danger-strong" : "font-medium"}>
      {t(`common.deadline.${key}`, { days: Math.abs(left) })}
    </span>
  );
}

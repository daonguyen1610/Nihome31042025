import { Link } from "react-router-dom";
import { Briefcase, Users } from "lucide-react";
import { StatTile } from "@/components/admin/StatTile";
import { useJobPositions } from "@/hooks/useContentApi";
import { useI18n } from "@/lib/i18n";
import { groupNumber } from "@/lib/numberFormat";
import { WorkBlockCard, WorkTileError, WorkTileGrid } from "./WorkBlock";
import type { VisibleWorkBlock } from "./workTiles";

export function RecruitmentPanel({
  block,
}: {
  block: Extract<VisibleWorkBlock, { id: "recruitment" }>;
}) {
  const { t } = useI18n();
  const { data: jobPositions, loading, error, refetch } = useJobPositions();
  const openPositions = jobPositions?.filter((position) => position.isActive).length;
  const totalApplications = jobPositions?.reduce(
    (total, position) => total + (position.applicationCount ?? 0),
    0,
  );
  const applicationsPerPosition = (jobPositions ?? [])
    .filter((position) => (position.applicationCount ?? 0) > 0)
    .map((position) => ({
      id: position.id,
      title: position.title,
      applications: position.applicationCount ?? 0,
    }))
    .sort((a, b) => b.applications - a.applications)
    .slice(0, 8);
  const stats = {
    openPositions: { value: openPositions, icon: Briefcase, tone: "green" },
    totalApplications: { value: totalApplications, icon: Users, tone: "sky" },
  } as const;

  return (
    <WorkBlockCard title={t("nav.recruitment")}>
      <WorkTileGrid>
        {block.tiles.map(({ id, to }) => {
          const { value, icon, tone } = stats[id];
          const label = t(`dash.${id}`);
          return error ? (
            <WorkTileError key={id} label={label} busy={loading} retry={refetch} />
          ) : (
            <StatTile
              key={id}
              label={label}
              value={loading ? "—" : (value ?? "—")}
              icon={icon}
              tone={tone}
              to={to}
              variant="strip"
            />
          );
        })}
      </WorkTileGrid>
      {!error && !loading && applicationsPerPosition.length > 0 && (
        <>
          <div className="flex items-center justify-between gap-2 border-b border-border/80 bg-workspace/70 px-4 py-3">
            <h3 className="text-sm font-semibold tracking-tight">{t("dash.applicationsByPos")}</h3>
            <span className="font-mono text-xs font-medium tabular-nums text-muted-foreground">
              {groupNumber(totalApplications ?? 0)}
            </span>
          </div>
          <ol className="divide-y divide-border/75">
            {applicationsPerPosition.map((position) => (
              <li key={position.id}>
                <Link
                  to={block.to}
                  className="flex items-center justify-between gap-3 px-4 py-2.5 text-sm transition-colors hover:bg-workspace/90 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-inset focus-visible:ring-ring pointer-coarse:min-h-11"
                >
                  <span className="min-w-0 break-words font-medium">{position.title}</span>
                  <span className="font-mono text-xs font-semibold tabular-nums">
                    {groupNumber(position.applications)}
                  </span>
                </Link>
              </li>
            ))}
          </ol>
        </>
      )}
    </WorkBlockCard>
  );
}
